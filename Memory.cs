// Memory page: RAM details and a RAM test that writes test patterns into free memory and checks every word.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCVerdict
{
    static class RamTest
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAlloc(IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFree(IntPtr addr, UIntPtr size, uint type);

        public class Result
        {
            public long Bytes, Errors;
            public int Passes;
            public double WriteGBs, ReadGBs, Seconds;
            public string Error;
            public bool Cancelled;
            public List<string> Samples = new List<string>();
        }

        const long Chunk = 64L << 20;
        public static readonly string[] Patterns = { "address pattern", "checkerboard", "inverse checkerboard", "random data", "walking ones", "walking zeros" };

        public static Result Run(long bytes, int passes, Action<string, double> progress, Func<bool> cancel)
        {
            var res = new Result();
            var chunks = new List<IntPtr>();
            try
            {
                long got = 0;
                while (got + Chunk <= bytes)
                {
                    var p = VirtualAlloc(IntPtr.Zero, (UIntPtr)(ulong)Chunk, 0x3000, 0x04);
                    if (p == IntPtr.Zero) break;
                    chunks.Add(p);
                    got += Chunk;
                }
                if (chunks.Count == 0) { res.Error = "Couldn't reserve memory for the test."; return res; }
                res.Bytes = got;
                long words = Chunk / 8;
                int steps = passes * Patterns.Length * 2, step = 0;
                double wBytes = 0, wSec = 0, rBytes = 0, rSec = 0;
                long errors = 0;
                var samples = res.Samples;
                var total = Stopwatch.StartNew();
                var opts = new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount };
                string gb = (got / 1073741824.0).ToString("0.0") + " GB";
                for (int pass = 0; pass < passes && !res.Cancelled; pass++)
                {
                    for (int pat = 0; pat < Patterns.Length; pat++)
                    {
                        ulong seed = (ulong)(pass * 7919 + pat * 104729 + 1);
                        int pt = pat;
                        progress("Pass " + (pass + 1) + " of " + passes + "  ·  writing " + Patterns[pat] + " to " + gb, (double)step / steps);
                        var sw = Stopwatch.StartNew();
                        Parallel.For(0, chunks.Count, opts, (ci, state) =>
                        {
                            if (cancel()) { state.Stop(); return; }
                            Fill(chunks[ci], words, pt, seed, (ulong)ci * (ulong)words);
                        });
                        if (cancel()) { res.Cancelled = true; break; }
                        if (pass > 0 || pat > 0) { wBytes += got; wSec += sw.Elapsed.TotalSeconds; }
                        step++;

                        progress("Pass " + (pass + 1) + " of " + passes + "  ·  checking " + Patterns[pat], (double)step / steps);
                        sw.Restart();
                        Parallel.For(0, chunks.Count, opts, (ci, state) =>
                        {
                            if (cancel()) { state.Stop(); return; }
                            long e = Check(chunks[ci], words, pt, seed, (ulong)ci * (ulong)words, samples);
                            if (e > 0) Interlocked.Add(ref errors, e);
                        });
                        if (cancel()) { res.Cancelled = true; break; }
                        rBytes += got;
                        rSec += sw.Elapsed.TotalSeconds;
                        step++;
                    }
                    if (!res.Cancelled) res.Passes = pass + 1;
                }
                res.Errors = errors;
                res.Seconds = total.Elapsed.TotalSeconds;
                res.WriteGBs = wSec > 0 ? wBytes / wSec / 1e9 : 0;
                res.ReadGBs = rSec > 0 ? rBytes / rSec / 1e9 : 0;
            }
            catch (Exception ex) { res.Error = ex.Message; }
            finally
            {
                foreach (var p in chunks) VirtualFree(p, UIntPtr.Zero, 0x8000);
            }
            return res;
        }

        static unsafe void Fill(IntPtr ptr, long words, int pat, ulong seed, ulong b)
        {
            ulong* p = (ulong*)ptr;
            switch (pat)
            {
                case 0:
                    for (long i = 0; i < words; i++) p[i] = ((b + (ulong)i) * 0x9E3779B97F4A7C15UL) ^ seed;
                    break;
                case 1:
                    for (long i = 0; i < words; i += 2) { p[i] = 0x5555555555555555UL; p[i + 1] = 0xAAAAAAAAAAAAAAAAUL; }
                    break;
                case 2:
                    for (long i = 0; i < words; i += 2) { p[i] = 0xAAAAAAAAAAAAAAAAUL; p[i + 1] = 0x5555555555555555UL; }
                    break;
                case 3:
                    {
                        ulong x = (seed ^ (b * 0x2545F4914F6CDD1DUL)) | 1;
                        for (long i = 0; i < words; i++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; p[i] = x; }
                        break;
                    }
                case 4:
                    for (long i = 0; i < words; i++) p[i] = 1UL << (int)((b + (ulong)i) & 63);
                    break;
                default:
                    for (long i = 0; i < words; i++) p[i] = ~(1UL << (int)((b + (ulong)i) & 63));
                    break;
            }
        }

        static unsafe long Check(IntPtr ptr, long words, int pat, ulong seed, ulong b, List<string> samples)
        {
            ulong* p = (ulong*)ptr;
            long errors = 0;
            ulong x = (seed ^ (b * 0x2545F4914F6CDD1DUL)) | 1;
            for (long i = 0; i < words; i++)
            {
                ulong want;
                switch (pat)
                {
                    case 0: want = ((b + (ulong)i) * 0x9E3779B97F4A7C15UL) ^ seed; break;
                    case 1: want = (i & 1) == 0 ? 0x5555555555555555UL : 0xAAAAAAAAAAAAAAAAUL; break;
                    case 2: want = (i & 1) == 0 ? 0xAAAAAAAAAAAAAAAAUL : 0x5555555555555555UL; break;
                    case 3: x ^= x << 13; x ^= x >> 7; x ^= x << 17; want = x; break;
                    case 4: want = 1UL << (int)((b + (ulong)i) & 63); break;
                    default: want = ~(1UL << (int)((b + (ulong)i) & 63)); break;
                }
                ulong got = p[i];
                if (got != want)
                {
                    errors++;
                    lock (samples)
                    {
                        if (samples.Count < 8)
                            samples.Add("word " + (b + (ulong)i).ToString("N0") + ": expected " + want.ToString("X16") + ", read " + got.ToString("X16") +
                                        " (bits " + (want ^ got).ToString("X16") + ")");
                    }
                }
            }
            return errors;
        }
    }

    class MemoryPage : Page
    {
        readonly Border usageRing;
        readonly Grid summary;
        readonly StackPanel modulesHost, metrics;
        readonly Segmented passesSeg;
        readonly Button testBtn;
        readonly ProgressBar bar;
        readonly TextBlock amountText, status, result;
        volatile bool cancel;
        bool running, loaded;

        static readonly int[] PassChoices = { 1, 3, 10 };

        public MemoryPage() : base("memory", "Memory", "Installed RAM, and a test that checks the free memory for faulty cells.")
        {
            var grid = new CardGrid { MinColumnWidth = 440, MaxColumns = 2 };
            Body.Children.Add(grid);

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            usageRing = new Border { Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Top };
            g.Children.Add(usageRing);
            summary = new Grid();
            Grid.SetColumn(summary, 1);
            g.Children.Add(summary);
            grid.Children.Add(Ui.Card("Installed memory", g, double.NaN, Icons.Memory, T.Accent2));

            modulesHost = new StackPanel();
            grid.Children.Add(Ui.Card("Memory modules", modulesHost, double.NaN, Icons.Memory, T.Accent));

            var t = new StackPanel();
            t.Children.Add(Ui.Muted("Fills most of the free memory with test patterns (address, checkerboard, random and walking-bit patterns), " +
                                    "then reads every word back and compares it. Any difference means faulty RAM. Close other apps for the best coverage; " +
                                    "the PC may feel slow while it runs."));
            passesSeg = new Segmented("Quick · 1 pass", "Standard · 3 passes", "Long · 10 passes");
            passesSeg.Selected = 1;
            t.Children.Add(passesSeg);
            amountText = Ui.Muted("");
            t.Children.Add(amountText);
            var row = new WrapPanel();
            testBtn = Ui.Primary("▶  Start RAM test");
            testBtn.Click += async (s, e) =>
            {
                if (running) { cancel = true; return; }
                await RunTest(PassChoices[Math.Max(0, passesSeg.Selected)]);
            };
            row.Children.Add(testBtn);
            var mds = Ui.Btn("Windows Memory Diagnostic…");
            mds.ToolTip = "Windows' own deep RAM test. It runs when the PC restarts (about 10–20 minutes).";
            mds.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("mdsched.exe") { UseShellExecute = true }); }
                catch (Exception ex) { Ui.Message("Couldn't start it", ex.Message); }
            };
            row.Children.Add(mds);
            t.Children.Add(row);
            bar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 4, 0, 8), Visibility = Visibility.Collapsed };
            t.Children.Add(bar);
            status = Ui.Muted("");
            t.Children.Add(status);
            result = Ui.Text("", 15, T.Text, FontWeights.SemiBold);
            t.Children.Add(result);
            metrics = new StackPanel();
            t.Children.Add(metrics);
            t.Children.Add(Ui.Muted("This test can only check memory Windows isn't using. For a complete check of every cell, use Windows Memory Diagnostic (runs at restart)."));
            var testCard = Ui.Card("RAM test", t, double.NaN, Icons.Checklist, T.Good);
            CardGrid.SetSpan(testCard, 2);
            grid.Children.Add(testCard);
        }

        public override void OnShown()
        {
            if (!loaded) Load();
            UpdateAmount();
        }

        public override void OnClosing() { cancel = true; }

        async void Load()
        {
            loaded = true;
            var mods = await Task.Run(() => SysInfo.Query("Win32_PhysicalMemory"));
            var arrays = await Task.Run(() => SysInfo.Query("Win32_PhysicalMemoryArray"));
            var m = Native.Memory();
            double installed = mods.Sum(x => SysInfo.N(x, "Capacity"));
            double used = m.ullTotalPhys - m.ullAvailPhys;
            usageRing.Child = Ui.Ring(used / m.ullTotalPhys, T.Accent2, 120, m.dwMemoryLoad + "%", "in use");
            var kv = new List<KeyValuePair<string, string>>();
            if (installed > 0) kv.Add(new KeyValuePair<string, string>("Installed", SysInfo.Size(installed)));
            kv.Add(new KeyValuePair<string, string>("Usable by Windows", SysInfo.Size(m.ullTotalPhys)));
            kv.Add(new KeyValuePair<string, string>("In use now", SysInfo.Size(used)));
            kv.Add(new KeyValuePair<string, string>("Free now", SysInfo.Size(m.ullAvailPhys)));
            var first = mods.FirstOrDefault();
            if (first != null)
            {
                var type = SysInfo.MemType((int)SysInfo.N(first, "SMBIOSMemoryType"));
                double speed = SysInfo.N(first, "ConfiguredClockSpeed");
                if (speed <= 0) speed = SysInfo.N(first, "Speed");
                kv.Add(new KeyValuePair<string, string>("Type and speed", (type + " " + (speed > 0 ? speed + " MT/s" : "")).Trim()));
                int ff = (int)SysInfo.N(first, "FormFactor");
                if (ff == 8 || ff == 12) kv.Add(new KeyValuePair<string, string>("Module type", ff == 12 ? "SO-DIMM (laptop module, replaceable)" : "DIMM (desktop module)"));
            }
            int slots = arrays.Sum(a => (int)SysInfo.N(a, "MemoryDevices"));
            if (mods.Count > 0) kv.Add(new KeyValuePair<string, string>("Slots", mods.Count + " used" + (slots >= mods.Count ? " of " + slots : "")));
            if (mods.Count >= 2) kv.Add(new KeyValuePair<string, string>("Channels", "Probably dual channel (" + mods.Count + " modules)"));
            else if (mods.Count == 1) kv.Add(new KeyValuePair<string, string>("Channels", "Single module (single channel)"));
            double maxKb = arrays.Sum(a => SysInfo.N(a, "MaxCapacityEx"));
            if (maxKb <= 0) maxKb = arrays.Sum(a => SysInfo.N(a, "MaxCapacity"));
            if (maxKb > 0) kv.Add(new KeyValuePair<string, string>("Maximum supported", SysInfo.Size(maxKb * 1024)));
            summary.Children.Clear();
            summary.Children.Add(Ui.KV(kv, 140));

            modulesHost.Children.Clear();
            if (mods.Count == 0) modulesHost.Children.Add(Ui.Muted("Windows didn't list the memory modules."));
            foreach (var x in mods)
            {
                var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                var head = new DockPanel();
                var cap = new TextBlock { Text = SysInfo.Size(SysInfo.N(x, "Capacity")), FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = T.Text };
                DockPanel.SetDock(cap, Dock.Right);
                head.Children.Add(cap);
                var loc = SysInfo.S(x, "DeviceLocator");
                head.Children.Add(new TextBlock { Text = loc != "" ? loc : "Module", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = T.Text });
                sp.Children.Add(head);
                var parts = new List<string>();
                var type = SysInfo.MemType((int)SysInfo.N(x, "SMBIOSMemoryType"));
                if (type != "") parts.Add(type);
                double speed = SysInfo.N(x, "ConfiguredClockSpeed");
                if (speed <= 0) speed = SysInfo.N(x, "Speed");
                if (speed > 0) parts.Add(speed + " MT/s");
                var maker = SysInfo.RamMaker(SysInfo.S(x, "Manufacturer"), SysInfo.S(x, "PartNumber"));
                if (maker != "") parts.Add(maker);
                var part = SysInfo.S(x, "PartNumber");
                if (part != "") parts.Add(part);
                sp.Children.Add(new TextBlock { Text = string.Join("  ·  ", parts), FontSize = 12, Foreground = T.Muted, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
                modulesHost.Children.Add(sp);
            }
        }

        // Rough length of the RAM test: each pass writes and checks the test area 6 times. Measured on a
        // dual-channel DDR4-3200 laptop: 9.5 GB/s write, 24.7 GB/s read (a little less here, for older PCs).
        public static double EstimateSeconds(int passes)
        {
            double gb = TestBytes() / 1e9;
            return 3 + passes * RamTest.Patterns.Length * (gb / WriteGBs + gb / ReadGBs);
        }

        const double WriteGBs = 8, ReadGBs = 18;

        static long TestBytes()
        {
            var m = Native.Memory();
            double avail = m.ullAvailPhys, total = m.ullTotalPhys;
            double bytes = Math.Min(avail - 1.2 * 1073741824.0, total * 0.7);
            bytes = Math.Max(256.0 * 1048576, bytes);
            return (long)(bytes / (64 << 20)) * (64L << 20);
        }

        void UpdateAmount()
        {
            var m = Native.Memory();
            amountText.Text = "Will test about " + SysInfo.Size(TestBytes()) + " of the " + SysInfo.Size(m.ullAvailPhys) + " that is free right now (" + SysInfo.Size(m.ullTotalPhys) + " usable in total).";
        }

        // Full Test: 2 passes (Light) or 10 passes (Heavy).
        public async Task RunAuto(int passes = 2)
        {
            App.Main.ShowPage("memory");
            int i = Array.IndexOf(PassChoices, passes);
            if (i >= 0) passesSeg.Selected = i;
            await RunTest(passes);
        }

        // The Full Test's Stop button.
        public void StopTest() { if (running) cancel = true; }

        async Task RunTest(int passes)
        {
            running = true;
            cancel = false;
            testBtn.Content = "■  Stop";
            bar.Visibility = Visibility.Visible;
            bar.Value = 0;
            result.Text = "";
            metrics.Children.Clear();
            Results.Set("ram", TestStatus.Running, "");
            long bytes = TestBytes();
            var dispatcher = Dispatcher;
            RamTest.Result r;
            try
            {
                r = await Task.Run(() => RamTest.Run(bytes, passes,
                    (msg, frac) => dispatcher.BeginInvoke(new Action(() => { status.Text = msg; bar.Value = frac; })),
                    () => cancel));
            }
            finally
            {
                running = false;
                testBtn.Content = "▶  Start RAM test";
                bar.Visibility = Visibility.Collapsed;
            }
            UpdateAmount();
            if (r.Error != null)
            {
                status.Text = r.Error;
                Results.Set("ram", TestStatus.Warn, "RAM test couldn't run: " + r.Error);
                return;
            }
            string size = SysInfo.Size(r.Bytes);
            if (r.Cancelled && r.Errors == 0)
            {
                status.Text = "Stopped after " + r.Seconds.ToString("0") + " s.";
                Results.Set("ram", TestStatus.NotRun, "Test stopped before the end");
                return;
            }
            status.Text = "Tested " + size + " with " + RamTest.Patterns.Length + " patterns × " + r.Passes + (r.Passes == 1 ? " pass" : " passes") + " in " + r.Seconds.ToString("0") + " s.";
            metrics.Children.Add(Row("Write speed", r.WriteGBs > 0 ? r.WriteGBs.ToString("0.0") + " GB/s" : "—"));
            metrics.Children.Add(Row("Read speed", r.ReadGBs > 0 ? r.ReadGBs.ToString("0.0") + " GB/s" : "—"));
            metrics.Children.Add(Row("Memory tested", size));
            string detail = size + " tested, " + RamTest.Patterns.Length + " patterns × " + r.Passes + " passes: " + r.Errors.ToString("N0") + " errors · read " + r.ReadGBs.ToString("0.0") + " GB/s, write " + r.WriteGBs.ToString("0.0") + " GB/s";
            if (r.Errors > 0)
            {
                result.Text = "✗ " + r.Errors.ToString("N0") + " memory errors found. The RAM is likely faulty.";
                result.Foreground = T.Bad;
                foreach (var s in r.Samples) metrics.Children.Add(Ui.Muted(s));
                Results.Set("ram", TestStatus.Fail, detail + " - faulty RAM; confirm with Windows Memory Diagnostic");
            }
            else
            {
                result.Text = "✓ No errors. Every word read back correctly.";
                result.Foreground = T.Good;
                Results.Set("ram", TestStatus.Pass, detail);
            }
        }

        static UIElement Row(string k, string v)
        {
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var vt = new TextBlock { Text = v, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = T.Text };
            DockPanel.SetDock(vt, Dock.Right);
            d.Children.Add(vt);
            d.Children.Add(new TextBlock { Text = k, FontSize = 13, Foreground = T.Muted });
            return new Border { MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Child = d, Width = 420 };
        }
    }
}
