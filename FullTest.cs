// Full Test page: one checklist for checking a used computer, with every automatic and manual test.
// "Start full test" runs the automatic checks at the chosen level (Light or Heavy); they can be stopped and
// continued later. Then a guide takes the user through the manual checks one by one, at their own pace.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCVerdict
{
    // How long the automatic stress tests run at each level of the Full Test.
    class TestLevel
    {
        public string Name;
        public int CpuSeconds, GpuSeconds, RamPasses, SpeedMB;
        public bool DeepScan;

        public static readonly TestLevel Light = new TestLevel { Name = "Light", CpuSeconds = 20, GpuSeconds = 12, RamPasses = 2, SpeedMB = 256 };
        public static readonly TestLevel Heavy = new TestLevel { Name = "Heavy", CpuSeconds = 180, GpuSeconds = 120, RamPasses = 10, SpeedMB = 1024, DeepScan = true };

        // the checks whose length depends on the level
        public static bool Matters(string id) { return id == "disk_scan" || id == "disk_speed" || id == "ram" || id == "cpu" || id == "gpu"; }
    }

    class FullTestPage : Page
    {
        class Row
        {
            public Badge Badge;
            public TextBlock Detail;
            public Button RunBtn;
        }

        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        readonly Border ringHost;
        readonly TextBlock verdictText, runStatus, lightInfo, heavyInfo;
        readonly TextBlock[] counts = new TextBlock[4];
        readonly ProgressBar progress;
        readonly Button runAll, reportBtn, resetBtn;
        readonly Guide guide;
        TestLevel lastLevel = TestLevel.Light; // picked first in the next Light / Heavy pop-up

        // the bar shown above every page while the automatic checks run
        readonly Border runBar;
        readonly TextBlock runChip, runTitle, runInfo;
        readonly ProgressBar runProgress;
        readonly Button runStop;
        readonly DispatcherTimer runTimer;
        List<TestItem> runList;
        TestLevel runLevel;
        double[] runEst;
        int runIndex;
        DateTime runStart;

        bool running, stopRequested;
        Task<DiskReport> sysDiskTask;

        public FullTestPage() : base("fulltest", "Full Test", "One checklist for buying or selling a used computer.")
        {
            runAll = Action("▶  Start full test", "BtnPrimary");
            runAll.Click += async (s, e) => await StartOrContinue();
            reportBtn = Action("Open report");
            reportBtn.Click += (s, e) => App.Main.ShowPage("report");
            resetBtn = Action("Reset");
            resetBtn.Click += (s, e) =>
            {
                if (Ui.Ask("Reset all results?", "Every test goes back to \"not tested\".", "Reset", "Cancel") != 0) return;
                guide.End(false, true);
                Results.ResetAll();
                runStatus.Text = "";
            };

            // summary
            var sum = new Grid();
            sum.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sum.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ringHost = new Border { Margin = new Thickness(0, 0, 26, 0), VerticalAlignment = VerticalAlignment.Center };
            sum.Children.Add(ringHost);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            verdictText = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Margin = new Thickness(0, 0, 0, 12) };
            right.Children.Add(verdictText);
            var chips = new WrapPanel();
            string[] labels = { "Passed", "Warnings", "Failed", "Not tested" };
            SolidColorBrush[] colors = { T.Good, T.Warn, T.Bad, T.Muted };
            for (int i = 0; i < 4; i++)
            {
                var sp = new StackPanel { Margin = new Thickness(0, 0, 34, 6) };
                counts[i] = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = colors[i] };
                sp.Children.Add(counts[i]);
                sp.Children.Add(new TextBlock { Text = labels[i], FontSize = 12, Foreground = T.Muted });
                chips.Children.Add(sp);
            }
            right.Children.Add(chips);
            progress = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 10, 0, 6), Visibility = Visibility.Collapsed };
            right.Children.Add(progress);
            runStatus = new TextBlock { FontSize = 12.5, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap };
            right.Children.Add(runStatus);
            Grid.SetColumn(right, 1);
            sum.Children.Add(right);
            var top = new CardGrid { MinColumnWidth = 380, MaxColumns = 3 };
            var sumCard = Ui.Card(null, sum);
            CardGrid.SetSpan(sumCard, 2);
            top.Children.Add(sumCard);

            // how it works (the Light / Heavy choice itself pops up when the test starts)
            var steps = new StackPanel();
            steps.Children.Add(Step("1", "Press Start full test, then pick the test", null,
                LevelInfo(Icons.Feather, T.Accent2, out lightInfo), LevelInfo(Icons.Flame, T.Warn, out heavyInfo)));
            steps.Children.Add(Step("2", "Do the checks the app shows you", "After the automatic checks, the app opens each manual check in turn: do it, answer Works or Problem, then press Next."));
            steps.Children.Add(Step("3", "Save the report", "As PDF, image or web page, to share with the buyer."));
            top.Children.Add(Ui.Card("How it works", steps));
            Body.Children.Add(top);

            Body.Children.Add(Ui.Label("Automatic checks"));
            foreach (var t in Results.Items.Where(i => i.Auto)) Body.Children.Add(MakeRow(t));
            Body.Children.Add(Ui.Label("Manual checks"));
            foreach (var t in Results.Items.Where(i => !i.Auto)) Body.Children.Add(MakeRow(t));

            // bar for the automatic part
            var rg = new Grid();
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var rl = new StackPanel();
            var rh = new StackPanel { Orientation = Orientation.Horizontal };
            rh.Children.Add(Guide.MakeChip(out runChip));
            runTitle = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = T.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            rh.Children.Add(runTitle);
            rl.Children.Add(rh);
            runInfo = new TextBlock { FontSize = 12.5, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) };
            rl.Children.Add(runInfo);
            rg.Children.Add(rl);
            runStop = Guide.BarButton("■  Stop", "Btn");
            runStop.ToolTip = "Stop the automatic checks. Continue full test carries on from the check that was stopped.";
            runStop.VerticalAlignment = VerticalAlignment.Center;
            runStop.Click += (s, e) => Stop();
            Grid.SetColumn(runStop, 1);
            rg.Children.Add(runStop);
            runProgress = new ProgressBar { Maximum = 1, Height = 4, Margin = new Thickness(0, 10, 0, 0) };
            var rsp = new StackPanel();
            rsp.Children.Add(rg);
            rsp.Children.Add(runProgress);
            runBar = Guide.MakeBar(rsp);
            runTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            runTimer.Tick += (s, e) => UpdateRunInfo();

            guide = new Guide();
            guide.Ended += OnGuideEnded;

            Results.Changed += t => { Update(t); UpdateSummary(); UpdateMainButton(); };
            foreach (var t in Results.Items) Update(t);
            UpdateSummary();
            ShowEstimates();
            UpdateMainButton();
        }

        public override void OnShown()
        {
            if (sysDiskTask == null) LoadDisk();
        }

        // The system disk's size and type, for the deep-scan time estimate (read once, in the background).
        Task<DiskReport> SysDisk()
        {
            if (sysDiskTask == null)
                sysDiskTask = Task.Run(() =>
                {
                    int n = DiskHealth.SystemDisk();
                    return DiskHealth.Read().FirstOrDefault(d => d.Number == n);
                });
            return sysDiskTask;
        }

        async void LoadDisk()
        {
            try { await SysDisk(); } catch { }
            ShowEstimates();
        }

        DiskReport KnownDisk()
        {
            return sysDiskTask != null && sysDiskTask.Status == TaskStatus.RanToCompletion ? sysDiskTask.Result : null;
        }

        // One line under step 1: the level's icon, then its name and time.
        static UIElement LevelInfo(string icon, SolidColorBrush color, out TextBlock text)
        {
            var g = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ic = Ui.IconTile(icon, color, 24);
            ic.Margin = new Thickness(0, 0, 9, 0);
            g.Children.Add(ic);
            text = new TextBlock { FontSize = 12, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            return g;
        }

        static UIElement Step(string n, string title, string text, params UIElement[] extra)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = Ui.Alpha(T.Accent, 50), VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = n, Foreground = T.Text, FontWeight = FontWeights.Bold, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            var sp = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = T.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap });
            if (text != null) sp.Children.Add(new TextBlock { Text = text, Foreground = T.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            foreach (var e in extra) sp.Children.Add(e);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            return g;
        }

        UIElement MakeRow(TestItem t)
        {
            var row = new Row();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(116) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(Ui.IconTile(t.Icon, T.Accent, 38));

            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            name.Children.Add(new TextBlock { Text = t.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = T.Text });
            name.Children.Add(new TextBlock { Text = t.Description, FontSize = 12, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(name, 1);
            g.Children.Add(name);

            row.Badge = new Badge(t.Status);
            Grid.SetColumn(row.Badge, 2);
            g.Children.Add(row.Badge);

            row.Detail = new TextBlock { FontSize = 12, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            Grid.SetColumn(row.Detail, 3);
            g.Children.Add(row.Detail);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (t.Auto)
            {
                row.RunBtn = Ui.Btn("Run", "BtnSmall");
                row.RunBtn.ToolTip = TestLevel.Matters(t.Id) ? "Run this check again (you pick Light or Heavy first)" : "Run this check again";
                row.RunBtn.Click += async (s, e) => await RunSingle(t);
                actions.Children.Add(row.RunBtn);
            }
            if (t.Page != null)
            {
                var open = Ui.Btn(t.Auto ? "Details" : "Open test", "BtnSmall");
                open.Click += (s, e) => App.Main.ShowPage(t.Page);
                actions.Children.Add(open);
            }
            else
            {
                var ok = Ui.Btn("✓ OK", "BtnSmall");
                ok.Foreground = T.Good;
                ok.Click += (s, e) => Results.Set(t.Id, TestStatus.Pass, "Checked: OK");
                var bad = Ui.Btn("✗ Problem", "BtnSmall");
                bad.Foreground = T.Bad;
                bad.Click += (s, e) =>
                {
                    var note = Ui.Prompt("What's wrong?", "Describe the problem in a few words. It will appear in the report.");
                    Results.Set(t.Id, TestStatus.Fail, "Problem: " + (note == "" ? "found during the check" : note));
                };
                actions.Children.Add(ok);
                actions.Children.Add(bad);
            }
            Grid.SetColumn(actions, 4);
            g.Children.Add(actions);

            rows[t.Id] = row;
            return new Border
            {
                Background = T.Card,
                BorderBrush = T.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 12, 12),
                Margin = new Thickness(8, 3, 8, 3),
                Child = g
            };
        }

        void Update(TestItem t)
        {
            Row r;
            if (!rows.TryGetValue(t.Id, out r)) return;
            r.Badge.Set(t.Status);
            r.Detail.Text = t.Detail;
            r.Detail.Foreground = t.Status == TestStatus.Fail ? Ui.B("#FCA5A5") : t.Status == TestStatus.Warn ? Ui.B("#FCD34D") : T.Muted;
        }

        void UpdateSummary()
        {
            int pass = Results.Count(TestStatus.Pass), warn = Results.Count(TestStatus.Warn), fail = Results.Count(TestStatus.Fail);
            int todo = Results.NotDone;
            int total = Results.Items.Count;
            counts[0].Text = pass.ToString();
            counts[1].Text = warn.ToString();
            counts[2].Text = fail.ToString();
            counts[3].Text = todo.ToString();
            SolidColorBrush c;
            verdictText.Text = Results.Verdict(out c);
            verdictText.Foreground = c;
            double done = total - todo;
            ringHost.Child = Ui.Ring(done / total, c, 132, (int)done + "/" + total, "checks done");
        }

        static bool IsDone(TestItem t) { return t.Status != TestStatus.NotRun && t.Status != TestStatus.Running; }

        void UpdateMainButton()
        {
            if (running) { runAll.Content = "■  Stop"; return; }
            bool none = Results.Items.All(i => i.Status == TestStatus.NotRun);
            bool all = Results.Items.All(IsDone);
            runAll.Content = none || all ? "▶  Start full test" : "▶  Continue full test";
        }

        void SetBusy(bool busy)
        {
            running = busy;
            runAll.IsEnabled = true;
            resetBtn.IsEnabled = !busy;
            foreach (var r in rows.Values) if (r.RunBtn != null) r.RunBtn.IsEnabled = !busy;
            UpdateMainButton();
        }

        // ---------------------------------------------------------- levels and time estimates

        // The two lines under step 1, with the time each level takes on this PC.
        void ShowEstimates()
        {
            var autos = Results.Items.Where(i => i.Auto).ToList();
            SetInfo(lightInfo, "Light", "about " + StoragePage.Duration(Estimate(autos, TestLevel.Light)) + ", short runs of every test");
            SetInfo(heavyInfo, "Heavy", "about " + StoragePage.Duration(Estimate(autos, TestLevel.Heavy)) + " on this PC, long stress tests");
        }

        static void SetInfo(TextBlock tb, string name, string text)
        {
            tb.Inlines.Clear();
            tb.Inlines.Add(new System.Windows.Documents.Run(name) { Foreground = T.Text, FontWeight = FontWeights.SemiBold });
            tb.Inlines.Add(new System.Windows.Documents.Run("  ·  " + text));
        }

        static string Span(int s) { return s >= 60 && s % 60 == 0 ? (s / 60) + " min" : s + " s"; }
        static string Mb(int mb) { return mb >= 1024 && mb % 1024 == 0 ? (mb / 1024) + " GB" : mb + " MB"; }

        double Estimate(IEnumerable<TestItem> items, TestLevel lvl)
        {
            double s = 0;
            foreach (var t in items) s += Estimate(t.Id, lvl);
            return s;
        }

        // Rough seconds each check takes (measured on a Core i7 laptop; the disk read depends on the disk).
        double Estimate(string id, TestLevel lvl)
        {
            switch (id)
            {
                case "cpu": return lvl.CpuSeconds + 3;
                case "gpu": return lvl.GpuSeconds + 5;
                case "ram": return MemoryPage.EstimateSeconds(lvl.RamPasses);
                case "disk_scan":
                    if (!lvl.DeepScan) return 20;
                    var d = KnownDisk();
                    return d != null ? Math.Max(20, StoragePage.DeepScanSeconds(d)) + 5 : 300;
                case "disk_speed": return lvl.SpeedMB >= 1024 ? 15 : 6;
                case "drivers": return 6;
                case "network": return 6;
                default: return 3;
            }
        }

        // The Light / Heavy pop-up for the given checks. Returns the level picked, or null if it was closed.
        async Task<TestLevel> ChooseLevel(List<TestItem> todo, string title, string subtitle, string verb)
        {
            try { await SysDisk(); } catch { } // the disk's size, for the time of the whole-disk read
            return await LevelPicker.Ask(title, subtitle, verb, new[] { Choice(TestLevel.Light, todo), Choice(TestLevel.Heavy, todo) }, lastLevel);
        }

        // One card of the pop-up: time and what runs, for just the checks still to do.
        LevelChoice Choice(TestLevel l, List<TestItem> todo)
        {
            bool heavy = l == TestLevel.Heavy;
            var c = new LevelChoice
            {
                Level = l,
                Name = heavy ? "Heavy test" : "Light test",
                Icon = heavy ? Icons.Flame : Icons.Feather,
                Color = heavy ? T.Warn : T.Accent2,
                Time = "About " + Rough(Estimate(todo, l)) + (heavy ? " on this PC" : ""),
                About = heavy ? "Long stress tests that bring out overheating and weak parts." : "Short runs of every test: a quick first look at the PC.",
                Note = heavy ? "Plug in the charger. The fans will get loud and the PC warm: that's normal." : null
            };
            var ids = new HashSet<string>(todo.Select(t => t.Id));
            if (ids.Contains("cpu")) c.Add(Icons.Cpu, Span(l.CpuSeconds) + " of full processor load");
            if (ids.Contains("gpu")) c.Add(Icons.Gpu, Span(l.GpuSeconds) + " 3D test" + (l.GpuSeconds >= 60 ? ", watching for overheating" : ""));
            if (ids.Contains("ram")) c.Add(Icons.Memory, l.RamPasses + (l.RamPasses == 1 ? " memory test pass" : " memory test passes"));
            if (ids.Contains("disk_scan"))
            {
                var d = KnownDisk();
                c.Add(Icons.Storage, !l.DeepScan ? "Quick disk check" : "Read of the whole disk" + (d != null && d.SizeBytes > 0
                    ? " (" + SysInfo.DiskSize(d.SizeBytes) + ", about " + StoragePage.Duration(StoragePage.DeepScanSeconds(d)) + ")" : ""));
            }
            if (ids.Contains("disk_speed")) c.Add(Icons.Speed, Mb(l.SpeedMB) + " disk speed test");
            // the short checks the level doesn't change, named (the first three)
            var quick = todo.Where(t => !TestLevel.Matters(t.Id)).Select(t => ShortName(t)).ToList();
            if (quick.Count > 0)
                c.Add(Icons.Checklist, quick.Count + (quick.Count == 1 ? " quick check: " : " quick checks: ") + string.Join(", ", quick.Take(3)) + (quick.Count > 3 ? "…" : ""));
            return c;
        }

        static string ShortName(TestItem t)
        {
            switch (t.Id)
            {
                case "windows": return "Windows";
                case "ownership": return "ownership";
                case "drivers": return "drivers";
                case "battery": return "battery";
                case "storage": return "disk health";
                case "display_mode": return "screen resolution";
                case "network": return "Wi-Fi";
                default: return t.Name.ToLowerInvariant();
            }
        }

        // A time estimate without false precision: "25 seconds", "80 seconds", "11 minutes".
        static string Rough(double seconds)
        {
            return StoragePage.Duration(seconds < 90 ? Math.Max(5, Math.Round(seconds / 5) * 5) : seconds);
        }

        // ---------------------------------------------------------- running

        async Task StartOrContinue()
        {
            if (running) { Stop(); return; }
            if (Results.Items.All(IsDone))
            {
                if (Ui.Ask("Test again from the start?", "Every check goes back to \"not tested\" and the full test starts again.", "Start again", "Cancel") != 0) return;
                guide.End(false, true);
                Results.ResetAll();
            }
            var todo = Results.Items.Where(i => i.Auto && i.Status == TestStatus.NotRun).ToList();
            if (todo.Count > 0)
            {
                var lvl = lastLevel;
                if (todo.Any(t => TestLevel.Matters(t.Id)))
                {
                    // the Light / Heavy pop-up
                    bool fresh = Results.Items.All(i => i.Status == TestStatus.NotRun);
                    lvl = fresh
                        ? await ChooseLevel(todo, "Choose the full test", "Both run the automatic checks first, then take you through the checks you do yourself.", "Start")
                        : await ChooseLevel(todo, "Continue the full test", (todo.Count == 1 ? "1 automatic check is" : todo.Count + " automatic checks are") +
                                            " still to do. Pick how long they should run.", "Continue");
                    if (lvl == null) return;
                    lastLevel = lvl;
                }
                if (!await RunAutomatic(todo, lvl, false)) return; // stopped
                var autos = Results.Items.Where(i => i.Auto).ToList();
                int pass = autos.Count(i => i.Status == TestStatus.Pass), warn = autos.Count(i => i.Status == TestStatus.Warn), fail = autos.Count(i => i.Status == TestStatus.Fail);
                int notDone = autos.Count(i => i.Status == TestStatus.NotRun);
                var tally = pass + " passed, " + warn + (warn == 1 ? " warning" : " warnings") + ", " + fail + " failed" + (notDone > 0 ? ", " + notDone + " couldn't run" : "");
                if (Ui.Ask("Automatic checks done", "Automatic checks: " + tally + ".\n\nNow the checks you do yourself. The app opens each one in turn: do the test, " +
                           "answer Works or Problem, then press Next. Go at your own pace; you can close the guide at any time and continue later.",
                           "Start manual checks", "Later") != 0)
                {
                    runStatus.Text = "Automatic checks done (" + tally + "). Press Continue full test when you're ready for the manual checks.";
                    return;
                }
            }
            runStatus.Text = "";
            guide.Start();
        }

        async Task RunSingle(TestItem t)
        {
            if (running) return;
            var list = new List<TestItem> { t };
            var lvl = lastLevel;
            if (TestLevel.Matters(t.Id))
            {
                lvl = await ChooseLevel(list, t.Name, "Pick how long this check should run.", "Run");
                if (lvl == null || running) return;
            }
            await RunAutomatic(list, lvl, true);
        }

        // Runs the given automatic checks one after another with a bar (and Stop) above the page.
        // Returns false if the user stopped them. single = one check from its row's Run button.
        async Task<bool> RunAutomatic(List<TestItem> todo, TestLevel lvl, bool single)
        {
            SetBusy(true);
            stopRequested = false;
            runList = todo;
            runLevel = lvl;
            runEst = todo.Select(t => Estimate(t.Id, lvl)).ToArray();
            bool levelShown = !single || TestLevel.Matters(todo[0].Id);
            runChip.Text = "FULL TEST" + (levelShown ? "  ·  " + lvl.Name.ToUpperInvariant() : "");
            runStop.IsEnabled = true;
            runProgress.Visibility = single ? Visibility.Collapsed : Visibility.Visible;
            App.Main.SetGuide(runBar);
            if (!single) progress.Visibility = Visibility.Visible;
            runTimer.Start();
            for (int i = 0; i < todo.Count && !stopRequested; i++)
            {
                runIndex = i;
                runStart = DateTime.Now;
                progress.Value = runProgress.Value = (double)i / todo.Count;
                runTitle.Text = single ? "Running: " + todo[i].Name : "Automatic check " + (i + 1) + " of " + todo.Count + ": " + todo[i].Name;
                runStatus.Text = (levelShown ? lvl.Name + " test  ·  " : "") + runTitle.Text + "…";
                UpdateRunInfo();
                await RunOne(todo[i].Id, lvl);
            }
            runTimer.Stop();
            runList = null;
            progress.Visibility = Visibility.Collapsed;
            if (guide.Active) guide.ShowBar(); else App.Main.SetGuide(null);
            SetBusy(false);
            if (single)
            {
                runStatus.Text = stopRequested ? "Stopped." : "";
                return !stopRequested;
            }
            App.Main.ShowPage("fulltest");
            if (stopRequested)
            {
                int left = Results.Items.Count(t => t.Auto && t.Status == TestStatus.NotRun);
                runStatus.Text = "Stopped. " + (left == 1 ? "1 automatic check is" : left + " automatic checks are") + " still to do: press Continue full test to carry on.";
                return false;
            }
            runStatus.Text = "Automatic checks done.";
            return true;
        }

        void UpdateRunInfo()
        {
            if (runList == null) return;
            if (stopRequested) { runInfo.Text = "Stopping…"; return; }
            double left = Math.Max(0, runEst[runIndex] - (DateTime.Now - runStart).TotalSeconds);
            for (int i = runIndex + 1; i < runList.Count; i++) left += runEst[i];
            string when = left < 60 ? "less than a minute left" : "about " + StoragePage.Duration(left) + " left";
            string what = runLevel == TestLevel.Heavy && runList.Any(t => TestLevel.Matters(t.Id))
                ? "Long stress tests: the fans get loud and the PC warm. "
                : "The app runs these checks by itself. ";
            runInfo.Text = what + "Leave the PC alone until they finish: " + when + ".";
        }

        void Stop()
        {
            if (!running || stopRequested) return;
            stopRequested = true;
            runAll.IsEnabled = false;
            runStop.IsEnabled = false;
            runStatus.Text = "Stopping…";
            UpdateRunInfo();
            var m = App.Main;
            m.Cpu.StopTest();
            m.Gpu.StopTest();
            m.Memory.StopTest();
            m.Storage.StopTests();
        }

        async Task RunOne(string id, TestLevel lvl)
        {
            var item = Results.Get(id);
            try
            {
                Results.Set(id, TestStatus.Running, "");
                Results.RunningLevel = lvl.Name; // the report shows which level each result came from
                var m = App.Main;
                switch (id)
                {
                    case "windows": await m.Security.RunActivation(); break;
                    case "ownership": await m.Security.RunOwnership(); break;
                    case "drivers": await m.Security.RunDrivers(); break;
                    case "battery": await m.Battery.RunAuto(); break;
                    case "storage": await m.Storage.RunHealth(); break;
                    case "disk_scan":
                        if (lvl.DeepScan) await m.Storage.RunDeepScanAuto();
                        else await m.Storage.RunScanAuto();
                        break;
                    case "disk_speed": await m.Storage.RunSpeedAuto(lvl.SpeedMB); break;
                    case "ram": await m.Memory.RunAuto(lvl.RamPasses); break;
                    case "cpu": await m.Cpu.RunAuto(lvl.CpuSeconds); break;
                    case "gpu": await m.Gpu.RunAuto(lvl.GpuSeconds); break;
                    case "display_mode": await m.Display.RunAuto(); break;
                    case "network": await m.Connectivity.RunAuto(); break;
                }
                // stopped half way: back to "not tested", so Continue runs it again
                if (stopRequested && (item.Status == TestStatus.Running ||
                                      (item.Status == TestStatus.Warn && item.Detail.IndexOf("stopped", StringComparison.OrdinalIgnoreCase) >= 0)))
                    Results.Set(id, TestStatus.NotRun, "Stopped before the end");
                else if (item.Status == TestStatus.Running) Results.Set(id, TestStatus.Warn, "The check ended without a result. Run it again.");
            }
            catch (Exception ex)
            {
                Results.Set(id, TestStatus.Warn, "The check couldn't run: " + ex.Message);
            }
            finally { Results.RunningLevel = null; }
        }

        void OnGuideEnded(bool finished)
        {
            App.Main.ShowPage("fulltest");
            UpdateMainButton();
            if (!finished)
            {
                runStatus.Text = "Guide closed. Press Continue full test to go on from where you left off.";
                return;
            }
            int todo = Results.NotDone;
            runStatus.Text = todo == 0 ? "Full test finished: every check is done."
                : "Full test finished. " + (todo == 1 ? "1 check is" : todo + " checks are") + " still not tested: press Continue full test to do " + (todo == 1 ? "it." : "them.");
            SolidColorBrush c;
            var verdict = Results.Verdict(out c);
            var msg = verdict + ".\n\n" + Results.Count(TestStatus.Pass) + " passed · " + Results.Count(TestStatus.Warn) + " warnings · " + Results.Count(TestStatus.Fail) + " failed · " +
                      todo + " not tested.\n\nOpen the report to save it as a PDF, picture or web page for the buyer.";
            if (Ui.Ask("Full test finished", msg, "Open report", "Close") == 0) App.Main.ShowPage("report");
        }

        // Command line: PCVerdict.exe /auto "C:\path\report[.pdf|.png|.html]" [/heavy]
        // runs the automatic checks and saves the report without any clicks (no extension = all three).
        public async Task AutoRunAndSave(string path)
        {
            App.Main.ShowPage("fulltest");
            bool heavy = Environment.GetCommandLineArgs().Any(a => a.Equals("/heavy", StringComparison.OrdinalIgnoreCase));
            lastLevel = heavy ? TestLevel.Heavy : TestLevel.Light;
            await RunAutomatic(Results.Items.Where(i => i.Auto).ToList(), heavy ? TestLevel.Heavy : TestLevel.Light, false);
            await App.Main.Overview.EnsureLoaded();
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            var saved = new List<string>();
            try
            {
                if (ext == ".pdf" || ext == "") { var p = ext == "" ? path + ".pdf" : path; ReportExport.SavePdf(p); saved.Add(p); }
                if (ext == ".png" || ext == "") { var p = ext == "" ? path + ".png" : path; ReportExport.SavePng(p); saved.Add(p); }
                if (ext == ".html" || ext == "") { var p = ext == "" ? path + ".html" : path; ReportExport.SaveHtml(p); saved.Add(p); }
                runStatus.Text = "Report saved: " + string.Join(", ", saved);
            }
            catch (Exception ex) { runStatus.Text = "Could not save the report: " + ex.Message; }
        }
    }

    // Takes the user through the manual checks one at a time: it opens each test's page and shows a bar on top
    // with what to do, Works / Problem, and Back / Next. Nothing moves on by itself: the user presses Next.
    class Guide
    {
        class Step
        {
            public string Id, Page, Todo;
            public bool Answer = true; // Works / Problem in the bar (off when the test gives the result itself)
        }

        static readonly Step[] Steps =
        {
            new Step { Id = "screen", Page = "display", Todo = "Run the color, sharpness and motion tests below and look closely: dead or stuck pixels, lines, dark patches, light leaking at the edges, blur. Esc closes a test." },
            new Step { Id = "keyboard", Page = "keyboard", Todo = "Press every key once. Each one turns green when it works: look for keys that stay gray, stick or repeat." },
            new Step { Id = "mouse", Page = "mouse", Todo = "Click every button, scroll both ways and draw on the test area. The pointer should move smoothly, with no jumps." },
            new Step { Id = "speakers", Page = "audio", Todo = "Turn the volume up and play Left, Right and the sweep: listen for crackling, rattling or a silent side. Then try headphones." },
            new Step { Id = "mic", Page = "audio", Todo = "Press Record and talk for 5 seconds. It plays back by itself: your voice should sound clear." },
            new Step { Id = "webcam", Page = "camera", Todo = "Look at the live picture: sharp, natural colors, no lines or spots, and the camera light on. Cover the lens: it should go dark." },
            new Step { Id = "charger", Page = "battery", Todo = "Press Start charger test, unplug the charger, wait a few seconds, then plug it back in." },
            new Step { Id = "battery_drain", Page = "battery", Answer = false, Todo = "Optional, takes 5 minutes: unplug the charger and press Start 5-minute runtime test; it gives the result by itself. Short on time? Press Skip." },
            new Step { Id = "usb", Page = "connectivity", Todo = "Plug a USB device (flash drive, mouse, phone cable) into each USB port in turn, USB-C too. Each port that works shows up here." },
            new Step { Id = "ports", Page = "connectivity", Todo = "Try the other ports: HDMI with a TV or monitor, the headphone jack, the memory card reader, the network port and the charging port." },
            new Step { Id = "body", Page = null, Todo = "Look the PC over: hinges (the lid should stay where you put it), cracks, missing screws or rubber feet, scratches on the screen, shiny worn keys." },
        };

        readonly Border bar;
        readonly TextBlock chip, title, todo;
        readonly Badge badge;
        readonly Button back, next, works, problem, showTest;
        readonly ProgressBar prog;
        int index = -1, last = -1;

        public event Action<bool> Ended; // true = the user went through to the end
        public bool Active { get { return index >= 0; } }

        public Guide()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(MakeChip(out chip));
            title = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = T.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            head.Children.Add(title);
            g.Children.Add(head);

            var nav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            showTest = BarButton("↩  Show this test", "Btn");
            showTest.Click += (s, e) => { if (Active) App.Main.ShowPage(PageOf(index)); };
            back = BarButton("◀  Back", "Btn");
            back.Click += (s, e) => Move(-1);
            next = BarButton("Skip  ▶", "Btn");
            next.Click += (s, e) => Move(+1);
            var close = BarButton("✕", "Btn");
            close.ToolTip = "Close the guide. Continue full test brings you back here.";
            close.Click += (s, e) => End(false, false);
            nav.Children.Add(showTest);
            nav.Children.Add(back);
            nav.Children.Add(next);
            nav.Children.Add(close);
            Grid.SetColumn(nav, 1);
            g.Children.Add(nav);

            todo = new TextBlock { FontSize = 12.5, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 24, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(todo, 1);
            g.Children.Add(todo);

            var ans = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            badge = new Badge(TestStatus.NotRun) { Margin = new Thickness(0, 0, 4, 0) };
            works = BarButton("✓  Works", "BtnGood");
            works.Click += (s, e) => { if (Active) VerdictBar.Works(Steps[index].Id); };
            problem = BarButton("✗  Problem", "BtnBad");
            problem.Click += (s, e) => { if (Active) VerdictBar.Problem(Steps[index].Id); };
            ans.Children.Add(badge);
            ans.Children.Add(works);
            ans.Children.Add(problem);
            Grid.SetRow(ans, 1);
            Grid.SetColumn(ans, 1);
            g.Children.Add(ans);

            prog = new ProgressBar { Maximum = 1, Height = 4, Margin = new Thickness(0, 10, 0, 0) };
            var sp = new StackPanel();
            sp.Children.Add(g);
            sp.Children.Add(prog);
            bar = MakeBar(sp);

            Results.Changed += t => { if (Active) Refresh(); };
            App.Main.PageShown += k => { if (Active) Refresh(); };
        }

        // ---- look of the Full Test bars

        public static Border MakeBar(UIElement child)
        {
            return new Border
            {
                Background = Ui.Alpha(T.Accent, 30),
                BorderBrush = Ui.Alpha(T.Accent, 110),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(32, 12, 28, 10),
                Child = child
            };
        }

        public static Border MakeChip(out TextBlock text)
        {
            text = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
            return new Border { Background = Ui.Alpha(T.Accent, 120), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center, Child = text };
        }

        public static Button BarButton(string text, string style)
        {
            var b = Ui.Btn(text, style);
            b.Padding = new Thickness(12, 6, 12, 6);
            b.FontSize = 12.5;
            b.Margin = new Thickness(6, 0, 0, 0);
            b.Focusable = false; // never keeps the keyboard focus, so Space / Enter in the keyboard test can't press it
            return b;
        }

        // ---- steps

        static string PageOf(int i) { return Steps[i].Page ?? "fulltest"; }

        static bool Applies(int i)
        {
            if (Results.Get(Steps[i].Id).Status == TestStatus.Skipped) return false;
            // no battery: nothing to check on the battery page
            if (Steps[i].Page == "battery" && Results.Get("battery").Status == TestStatus.Skipped) return false;
            return true;
        }

        static bool Done(int i)
        {
            var s = Results.Get(Steps[i].Id).Status;
            return s != TestStatus.NotRun && s != TestStatus.Running;
        }

        // the next step that applies after 'from' (dir +1) or before it (dir -1), or -1
        static int Find(int from, int dir)
        {
            for (int i = from + dir; i >= 0 && i < Steps.Length; i += dir) if (Applies(i)) return i;
            return -1;
        }

        // Starts the guide, or picks up where it was closed: the first check not done yet, from the last one shown.
        public void Start()
        {
            int from = last >= 0 ? last : 0, pick = -1;
            for (int k = from; k < Steps.Length && pick < 0; k++) if (Applies(k) && !Done(k)) pick = k;
            for (int k = 0; k < from && pick < 0; k++) if (Applies(k) && !Done(k)) pick = k;
            if (pick < 0)
            {
                // every manual check is already answered: nothing to guide
                last = -1;
                if (Ended != null) Ended(true);
                return;
            }
            Show(pick);
        }

        // Puts the bar back (after a single check was run while the guide was open).
        public void ShowBar()
        {
            if (!Active) return;
            App.Main.SetGuide(bar);
            Refresh();
        }

        void Show(int i)
        {
            index = last = i;
            App.Main.SetGuide(bar);
            App.Main.ShowPage(PageOf(i));
            Refresh();
        }

        void Move(int dir)
        {
            if (!Active) return;
            int i = Find(index, dir);
            if (i >= 0) Show(i);
            else if (dir > 0) End(true, false);
        }

        // finished = went through to the end; quiet = reset or restart, no message
        public void End(bool finished, bool quiet)
        {
            if (quiet) last = -1;
            if (!Active) return;
            index = -1;
            if (finished) last = -1;
            App.Main.SetGuide(null);
            if (!quiet && Ended != null) Ended(finished);
        }

        void Refresh()
        {
            var s = Steps[index];
            var it = Results.Get(s.Id);
            int n = 0, pos = 0, done = 0;
            for (int k = 0; k < Steps.Length; k++)
            {
                if (!Applies(k) && k != index) continue;
                n++;
                if (k <= index) pos++;
                if (Done(k)) done++;
            }
            chip.Text = "MANUAL CHECK " + pos + " OF " + n;
            title.Text = it.Name;
            todo.Text = s.Todo;
            works.Visibility = problem.Visibility = s.Answer ? Visibility.Visible : Visibility.Collapsed;
            bool answered = Done(index);
            badge.Visibility = answered || it.Status == TestStatus.Running ? Visibility.Visible : Visibility.Collapsed;
            badge.Set(it.Status);
            bool isLast = Find(index, +1) < 0;
            next.Content = isLast ? "Finish  ✓" : answered ? "Next  ▶" : "Skip  ▶";
            next.Style = Ui.Style(answered ? "BtnPrimary" : "Btn");
            next.ToolTip = answered ? null : "Leave this check as not tested and go on";
            back.IsEnabled = Find(index, -1) >= 0;
            showTest.Visibility = App.Main.CurrentPage != PageOf(index) ? Visibility.Visible : Visibility.Collapsed;
            prog.Value = n == 0 ? 0 : (double)done / n;
        }
    }
}
