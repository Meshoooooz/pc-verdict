// Processor page: CPU details, live clock speed and per-core load, and a stress / throttling test.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PCVerdict
{
    class CpuPage : Page
    {
        readonly Grid infoHost;
        readonly TextBlock clockBig, clockSub, tempText;
        readonly WrapPanel cores;
        readonly List<ProgressBar> coreBars = new List<ProgressBar>();
        readonly Segmented duration;
        readonly Button cpuBtn;
        readonly Canvas graph;
        readonly TextBlock cpuStatus, cpuResult, graphHint;
        PerformanceCounter perf;
        List<PerformanceCounter> coreCounters;
        double baseMhz;
        bool loaded, sampling, countersReady;
        double lastClock;

        volatile bool cpuStop;
        long ops;
        bool cpuRunning;

        static readonly int[] Durations = { 30, 60, 300 };

        public CpuPage() : base("cpu", "Processor", "CPU details, live speed and a stress test that finds overheating (thermal throttling).")
        {
            var grid = new CardGrid { MinColumnWidth = 440, MaxColumns = 2 };
            Body.Children.Add(grid);

            infoHost = new Grid();
            grid.Children.Add(Ui.Card("Processor", infoHost, double.NaN, Icons.Cpu, T.Accent));

            var live = new StackPanel();
            clockBig = Ui.Big("…", 34);
            live.Children.Add(clockBig);
            clockSub = Ui.Muted("Reading the clock speed…");
            live.Children.Add(clockSub);
            tempText = Ui.Muted("");
            live.Children.Add(tempText);
            live.Children.Add(new TextBlock { Text = "LOAD PER THREAD", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = T.Faint, Margin = new Thickness(0, 12, 0, 6) });
            cores = new WrapPanel();
            live.Children.Add(cores);
            grid.Children.Add(Ui.Card("Live", live, double.NaN, Icons.Speed, T.Accent2));

            var s = new StackPanel();
            s.Children.Add(Ui.Muted("Runs every CPU thread at 100% and measures the speed every second. If the speed drops a lot while it runs, " +
                                    "the CPU is overheating: dust, dried thermal paste or a weak fan. Plug in the charger for this test."));
            duration = new Segmented("30 seconds", "1 minute", "5 minutes");
            duration.Selected = 0;
            s.Children.Add(duration);
            cpuBtn = Ui.Primary("▶  Start stress test");
            cpuBtn.HorizontalAlignment = HorizontalAlignment.Left;
            cpuBtn.Click += async (sender, e) =>
            {
                if (cpuRunning) { cpuStop = true; return; }
                await RunCpu(Durations[Math.Max(0, duration.Selected)], false);
            };
            s.Children.Add(cpuBtn);
            cpuStatus = Ui.Muted("");
            s.Children.Add(cpuStatus);
            graph = new Canvas { Height = 150, Background = T.Card2, ClipToBounds = true };
            var graphHost = new Grid { Margin = new Thickness(0, 6, 0, 10) };
            graphHost.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = graph });
            graphHint = new TextBlock { Text = "The speed graph appears here while the test runs", Foreground = T.Faint, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            graphHost.Children.Add(graphHint);
            s.Children.Add(graphHost);
            cpuResult = Ui.Text("", 15, T.Text, FontWeights.SemiBold);
            s.Children.Add(cpuResult);
            var card = Ui.Card("Stress test", s, double.NaN, Icons.Thermo, T.Warn);
            CardGrid.SetSpan(card, 2);
            grid.Children.Add(card);

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += async (sender, e) => await Sample();
            timer.Start();
        }

        public override void OnShown()
        {
            if (loaded) return;
            loaded = true;
            Load();
        }

        public override void OnClosing() { cpuStop = true; }

        async void Load()
        {
            var cpus = await Task.Run(() => SysInfo.Query("Win32_Processor"));
            var p = cpus.FirstOrDefault();
            var kv = new List<KeyValuePair<string, string>>();
            if (p != null)
            {
                baseMhz = SysInfo.N(p, "MaxClockSpeed");
                kv.Add(new KeyValuePair<string, string>("Name", Facts.Short(SysInfo.S(p, "Name"))));
                kv.Add(new KeyValuePair<string, string>("Cores", SysInfo.S(p, "NumberOfCores") + " cores, " + SysInfo.S(p, "NumberOfLogicalProcessors") + " threads"));
                if (baseMhz > 0) kv.Add(new KeyValuePair<string, string>("Base clock", (baseMhz / 1000).ToString("0.00") + " GHz"));
                double l2 = SysInfo.N(p, "L2CacheSize"), l3 = SysInfo.N(p, "L3CacheSize");
                if (l2 > 0 || l3 > 0) kv.Add(new KeyValuePair<string, string>("Cache", (l2 > 0 ? "L2 " + SysInfo.Size(l2 * 1024) : "") + (l3 > 0 ? "   L3 " + SysInfo.Size(l3 * 1024) : "")));
                kv.Add(new KeyValuePair<string, string>("Socket", SysInfo.S(p, "SocketDesignation")));
                var virt = SysInfo.S(p, "VirtualizationFirmwareEnabled");
                if (virt != "") kv.Add(new KeyValuePair<string, string>("Virtualization", virt == "True" ? "Enabled in BIOS" : "Disabled in BIOS"));
                kv.Add(new KeyValuePair<string, string>("Architecture", Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit"));
            }
            infoHost.Children.Add(Ui.KV(kv.Where(x => !string.IsNullOrWhiteSpace(x.Value)), 120));

            await Task.Run(() =>
            {
                try
                {
                    perf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total");
                    perf.NextValue();
                }
                catch { perf = null; }
                try
                {
                    var list = new List<PerformanceCounter>();
                    for (int i = 0; i < Environment.ProcessorCount; i++)
                    {
                        var c = new PerformanceCounter("Processor", "% Processor Time", i.ToString());
                        c.NextValue();
                        list.Add(c);
                    }
                    coreCounters = list;
                }
                catch { coreCounters = null; }
            });
            countersReady = true;
            for (int i = 0; i < Environment.ProcessorCount; i++)
            {
                var b = new ProgressBar { Maximum = 100, Width = 46, Height = 9, LayoutTransform = new RotateTransform(-90), Margin = new Thickness(0, 0, 6, 0) };
                b.ToolTip = "Thread " + i;
                coreBars.Add(b);
                cores.Children.Add(b);
            }
        }

        async Task Sample()
        {
            if (sampling || !countersReady || (!IsVisible && !cpuRunning)) return;
            sampling = true;
            float clock = -1;
            float[] loads = null;
            double temp = -1;
            bool readTemp = App.IsAdmin && IsVisible;
            try
            {
                await Task.Run(() =>
                {
                    try { if (perf != null) clock = perf.NextValue(); } catch { }
                    try { if (coreCounters != null) loads = coreCounters.Select(c => c.NextValue()).ToArray(); } catch { }
                    if (readTemp)
                    {
                        foreach (var z in SysInfo.Query("MSAcpi_ThermalZoneTemperature", @"root\WMI"))
                        {
                            double k = SysInfo.N(z, "CurrentTemperature");
                            if (k > 2732) temp = Math.Max(temp, k / 10 - 273.15);
                        }
                    }
                });
            }
            finally { sampling = false; }
            if (clock > 0 && baseMhz > 0)
            {
                lastClock = baseMhz * clock / 100 / 1000;
                clockBig.Text = lastClock.ToString("0.00") + " GHz";
                clockSub.Text = "Current clock speed (" + clock.ToString("0") + "% of the " + (baseMhz / 1000).ToString("0.0") + " GHz base clock)";
            }
            else if (clock < 0) clockSub.Text = "Clock speed isn't available on this PC.";
            if (temp > 0) tempText.Text = "Temperature (motherboard sensor): " + temp.ToString("0") + " °C";
            if (loads != null)
                for (int i = 0; i < loads.Length && i < coreBars.Count; i++) coreBars[i].Value = loads[i];
        }

        // Full Test: 20 seconds (Light) or 3 minutes (Heavy), long enough for a weak cooler to show.
        public async Task RunAuto(int seconds = 20)
        {
            App.Main.ShowPage("cpu");
            await RunCpu(seconds, true);
        }

        // The Full Test's Stop button.
        public void StopTest() { if (cpuRunning) cpuStop = true; }

        async Task RunCpu(int seconds, bool auto)
        {
            cpuRunning = true;
            cpuStop = false;
            cpuBtn.Content = "■  Stop";
            cpuResult.Text = "";
            graph.Children.Clear();
            graphHint.Visibility = Visibility.Collapsed;
            Results.Set("cpu", TestStatus.Running, "");
            int threads = Environment.ProcessorCount;
            Interlocked.Exchange(ref ops, 0);
            var workers = new List<Thread>();
            for (int i = 0; i < threads; i++)
            {
                var t = new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                workers.Add(t);
                t.Start();
            }
            var samples = new List<double>();
            var clocks = new List<double>();
            var sw = Stopwatch.StartNew();
            double lastT = 0;
            while (!cpuStop && sw.Elapsed.TotalSeconds < seconds)
            {
                await Task.Delay(1000);
                double t = sw.Elapsed.TotalSeconds;
                double rate = Interlocked.Exchange(ref ops, 0) / Math.Max(0.001, t - lastT) / 1e6;
                lastT = t;
                samples.Add(rate);
                if (lastClock > 0) clocks.Add(lastClock);
                cpuStatus.Text = "Running on " + threads + " threads…  " + (int)t + " / " + seconds + " s   ·   " + rate.ToString("N0") + " M ops/s" + (lastClock > 0 ? "   ·   " + lastClock.ToString("0.00") + " GHz" : "");
                DrawGraph(samples, seconds);
            }
            double ran = sw.Elapsed.TotalSeconds;
            bool stopped = cpuStop && ran < seconds - 1;
            cpuStop = true;
            foreach (var t in workers) t.Join(2000);
            cpuRunning = false;
            cpuBtn.Content = "▶  Start stress test";

            if (stopped || samples.Count < 6)
            {
                var msg = "Stopped after " + ran.ToString("0") + " s, before the end.";
                cpuStatus.Text = msg + " Run it again for a result.";
                Results.Set("cpu", auto ? TestStatus.Warn : TestStatus.NotRun, "Test stopped after " + ran.ToString("0") + " s; run it again");
                return;
            }
            double start = samples.Skip(1).Take(3).Average();
            double end = samples.Skip(samples.Count - 3).Average();
            double avg = samples.Skip(1).Average();
            double drop = start > 0 ? (start - end) / start * 100 : 0;
            string clockInfo = "";
            if (clocks.Count >= 6)
            {
                double c0 = clocks.Skip(1).Take(3).Average(), c1 = clocks.Skip(clocks.Count - 3).Average();
                clockInfo = "; clock " + c0.ToString("0.0") + " → " + c1.ToString("0.0") + " GHz";
            }
            cpuStatus.Text = "Finished: " + seconds + " s on " + threads + " threads.";
            cpuResult.Text = (drop > 25 ? "⚠ " : "✓ ") + "Score " + avg.ToString("N0") + "   ·   " + (drop > 3 ? "speed dropped " + drop.ToString("0") + "% under load" : "steady under full load");
            cpuResult.Foreground = drop > 25 ? T.Warn : T.Good;
            string detail = "Score " + avg.ToString("N0") + " (M ops/s, " + threads + " threads, " + seconds + " s); speed " +
                            (drop > 3 ? "dropped " + drop.ToString("0") + "%" : "steady") + " under full load" + clockInfo;
            Results.Set("cpu", drop > 25 ? TestStatus.Warn : TestStatus.Pass, detail + (drop > 25 ? " - likely overheating (thermal throttling)" : ""));
        }

        void Work()
        {
            double x = 1.0001;
            long n = 0;
            while (!cpuStop)
            {
                for (int i = 0; i < 200000; i++)
                {
                    x = x * 1.0000001 + 0.0000001;
                    if (x > 2) x = 1.0001;
                    n ^= (n << 1) + i;
                }
                Interlocked.Add(ref ops, 200000);
            }
            if (x == n) Console.Write(""); // keeps the loop from being optimized away
        }

        void DrawGraph(List<double> samples, int seconds)
        {
            graph.Children.Clear();
            double w = graph.ActualWidth > 0 ? graph.ActualWidth : 800, h = graph.Height;
            for (int i = 1; i < 4; i++)
                graph.Children.Add(new Line { X1 = 0, X2 = w, Y1 = h * i / 4, Y2 = h * i / 4, Stroke = T.Line, StrokeThickness = 1 });
            double max = samples.Max() * 1.15;
            if (max <= 0) return;
            var line = new Polyline { Stroke = T.Accent, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
            var fill = new Polygon { Fill = Ui.Alpha(T.Accent, 40) };
            fill.Points.Add(new Point(0, h));
            for (int i = 0; i < samples.Count; i++)
            {
                var pt = new Point(i * w / Math.Max(1, seconds - 1), h - samples[i] / max * (h - 8));
                line.Points.Add(pt);
                fill.Points.Add(pt);
            }
            fill.Points.Add(new Point((samples.Count - 1) * w / Math.Max(1, seconds - 1), h));
            graph.Children.Add(fill);
            graph.Children.Add(line);
        }
    }
}
