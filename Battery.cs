// Battery page: live status, health (wear), charger test and a 5-minute drain test.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Xml.Linq;

namespace PCVerdict
{
    static class BatteryData
    {
        public class Info
        {
            public bool Present;
            public double DesignMWh, FullMWh;
            public int Cycles = -1;
            public string Name = "", Maker = "", Chemistry = "";
            public double Health { get { return DesignMWh > 0 && FullMWh > 0 ? FullMWh * 100 / DesignMWh : -1; } }
        }

        public class Live
        {
            public bool HasBattery, OnAc, Charging;
            public int Percent = -1, SecondsLeft = -1;
            public double RateMW, RemainingMWh, VoltageMV;
        }

        const string WmiNs = @"root\WMI";

        static string Chem(int c)
        {
            switch (c)
            {
                case 3: return "Lead acid";
                case 4: return "Nickel cadmium";
                case 5: return "Nickel metal hydride";
                case 6: return "Lithium-ion";
                case 8: return "Lithium polymer";
                default: return "";
            }
        }

        public static Info Read()
        {
            var i = new Info();
            foreach (var b in SysInfo.Query("Win32_Battery"))
            {
                i.Present = true;
                i.Name = SysInfo.S(b, "Name");
                i.Chemistry = Chem((int)SysInfo.N(b, "Chemistry"));
            }
            if (!i.Present) return i;
            foreach (var o in SysInfo.Query("BatteryStaticData", WmiNs))
            {
                i.DesignMWh = SysInfo.N(o, "DesignedCapacity");
                i.Maker = SysInfo.S(o, "ManufactureName");
                if (i.Name == "") i.Name = SysInfo.S(o, "DeviceName");
                break;
            }
            foreach (var o in SysInfo.Query("BatteryFullChargedCapacity", WmiNs)) { i.FullMWh = SysInfo.N(o, "FullChargedCapacity"); break; }
            foreach (var o in SysInfo.Query("BatteryCycleCount", WmiNs)) { i.Cycles = (int)SysInfo.N(o, "CycleCount"); break; }
            if (i.DesignMWh <= 0 || i.FullMWh <= 0 || i.Cycles <= 0) FromPowercfg(i);
            return i;
        }

        // Fallback: Windows' own battery report has design/full capacity and cycle count.
        static void FromPowercfg(Info i)
        {
            var path = Path.Combine(Path.GetTempPath(), "pcinfo-battery-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                App.Capture("powercfg.exe", "/batteryreport /xml /output \"" + path + "\"", 20000);
                if (!File.Exists(path)) return;
                var doc = XDocument.Load(path);
                var bat = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Battery");
                if (bat == null) return;
                Func<string, string> get = n =>
                {
                    var e = bat.Elements().FirstOrDefault(x => x.Name.LocalName == n);
                    return e == null ? "" : e.Value.Trim();
                };
                double d;
                if (i.DesignMWh <= 0 && double.TryParse(get("DesignCapacity"), NumberStyles.Any, CultureInfo.InvariantCulture, out d)) i.DesignMWh = d;
                if (i.FullMWh <= 0 && double.TryParse(get("FullChargeCapacity"), NumberStyles.Any, CultureInfo.InvariantCulture, out d)) i.FullMWh = d;
                if (i.Cycles <= 0 && double.TryParse(get("CycleCount"), NumberStyles.Any, CultureInfo.InvariantCulture, out d)) i.Cycles = (int)d;
                if (i.Maker == "") i.Maker = get("Manufacturer");
                if (i.Chemistry == "")
                {
                    var c = get("Chemistry").ToUpperInvariant();
                    i.Chemistry = c == "LIP" ? "Lithium polymer" : (c == "LION" || c == "LI-I" || c == "LI") ? "Lithium-ion" : get("Chemistry");
                }
            }
            catch { }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        public static Live ReadLive()
        {
            var l = new Live();
            Native.SYSTEM_POWER_STATUS s;
            if (Native.GetSystemPowerStatus(out s))
            {
                l.OnAc = s.ACLineStatus == 1;
                l.HasBattery = (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255;
                l.Charging = (s.BatteryFlag & 8) != 0;
                l.Percent = s.BatteryLifePercent == 255 ? -1 : s.BatteryLifePercent;
                l.SecondsLeft = s.BatteryLifeTime;
            }
            foreach (var o in SysInfo.Query("BatteryStatus", WmiNs))
            {
                double dr = SysInfo.N(o, "DischargeRate"), cr = SysInfo.N(o, "ChargeRate");
                l.RateMW = dr > 0 ? -dr : cr;
                l.RemainingMWh = SysInfo.N(o, "RemainingCapacity");
                l.VoltageMV = SysInfo.N(o, "Voltage");
                break;
            }
            return l;
        }
    }

    class BatteryPage : Page
    {
        readonly Border chargeRing, healthRing;
        readonly TextBlock stateText, liveDetails, healthTitle, chargerStatus, drainStatus;
        readonly Grid healthDetails;
        readonly ProgressBar drainBar;
        readonly Button chargerBtn, drainBtn;
        BatteryData.Info info;
        BatteryData.Live live;
        bool reading, loaded;

        // charger test
        bool chargerTesting, sawUnplug, sawReplug;
        int replugTicks;

        // drain test
        const double DrainSeconds = 300;
        bool draining;
        DateTime drainStart;
        double drainStartMWh;
        int drainStartPct;

        public BatteryPage() : base("battery", "Battery", "Charge, health (wear) and real-life runtime of the battery.")
        {
            var refresh = Action("Re-read battery");
            refresh.Click += async (s, e) => { await RunAuto(); };
            var report = Action("Windows battery report");
            report.ToolTip = "Opens Windows' own detailed battery report (capacity history, usage) in your browser.";
            report.Click += async (s, e) => await OpenWindowsReport();

            var grid = new CardGrid { MinColumnWidth = 430, MaxColumns = 2 };
            Body.Children.Add(grid);

            // live status
            var g1 = new Grid();
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            chargeRing = new Border { Margin = new Thickness(0, 0, 22, 0), Child = Ui.Ring(0, T.Accent, 120, "…", "charge") };
            g1.Children.Add(chargeRing);
            var s1 = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stateText = Ui.Text("", 17, T.Text, FontWeights.SemiBold);
            liveDetails = Ui.Muted("");
            s1.Children.Add(stateText);
            s1.Children.Add(liveDetails);
            Grid.SetColumn(s1, 1);
            g1.Children.Add(s1);
            grid.Children.Add(Ui.Card("Status", g1, double.NaN, Icons.Bolt, T.Accent2));

            // health
            var g2 = new Grid();
            g2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            healthRing = new Border { Margin = new Thickness(0, 0, 22, 0), Child = Ui.Ring(0, T.Good, 120, "…", "health") };
            g2.Children.Add(healthRing);
            var s2 = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            healthTitle = Ui.Text("Reading battery data…", 17, T.Text, FontWeights.SemiBold);
            s2.Children.Add(healthTitle);
            healthDetails = new Grid();
            s2.Children.Add(healthDetails);
            Grid.SetColumn(s2, 1);
            g2.Children.Add(s2);
            var hs = new StackPanel();
            hs.Children.Add(g2);
            hs.Children.Add(new Border { Height = 1, Background = T.Line, Margin = new Thickness(0, 14, 0, 10) });
            hs.Children.Add(Ui.Muted("Health = how much charge the battery holds today compared with when it was new. 80% or more is good, " +
                                     "60–80% is worn, under 60% should be replaced. Laptop batteries usually reach 80% after about 300–500 full charge cycles."));
            grid.Children.Add(Ui.Card("Health", hs, double.NaN, Icons.Battery, T.Good));

            // charger
            var s3 = new StackPanel();
            s3.Children.Add(Ui.Muted("Checks the charger and charging port. Press Start, unplug the charger, wait a few seconds, then plug it back in."));
            chargerBtn = Ui.Primary("▶  Start charger test");
            chargerBtn.HorizontalAlignment = HorizontalAlignment.Left;
            chargerBtn.Margin = new Thickness(0, 6, 0, 8);
            chargerBtn.Click += (s, e) => StartChargerTest();
            chargerStatus = Ui.Text("", 14, T.Accent2, FontWeights.SemiBold);
            s3.Children.Add(chargerBtn);
            s3.Children.Add(chargerStatus);
            s3.Children.Add(new VerdictBar("charger", "Charger OK?", null));
            grid.Children.Add(Ui.Card("Charger test", s3, double.NaN, Icons.Plug, T.Warn));

            // drain
            var s4 = new StackPanel();
            s4.Children.Add(Ui.Muted("Measures how fast the battery drains over 5 minutes and estimates the runtime on a full charge. " +
                                     "Unplug the charger first and use the PC normally (screen on)."));
            drainBtn = Ui.Primary("▶  Start 5-minute runtime test");
            drainBtn.HorizontalAlignment = HorizontalAlignment.Left;
            drainBtn.Margin = new Thickness(0, 6, 0, 8);
            drainBtn.Click += (s, e) => { if (draining) StopDrain("Runtime test stopped."); else StartDrain(); };
            drainBar = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
            drainStatus = Ui.Text("", 14, T.Accent2, FontWeights.SemiBold);
            s4.Children.Add(drainBtn);
            s4.Children.Add(drainBar);
            s4.Children.Add(drainStatus);
            grid.Children.Add(Ui.Card("Runtime test", s4, double.NaN, Icons.Clock, Ui.B("#A78BFA")));

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += async (s, e) => await Tick();
            timer.Start();
        }

        public override async void OnShown()
        {
            if (!loaded) await RunAuto();
        }

        // Reads battery health and records it for the Full Test.
        public async Task RunAuto()
        {
            loaded = true;
            healthTitle.Text = "Reading battery data…";
            info = await Task.Run(() => BatteryData.Read());
            healthDetails.Children.Clear();
            healthDetails.RowDefinitions.Clear();
            if (!info.Present)
            {
                healthTitle.Text = "No battery";
                healthRing.Child = Ui.Ring(0, T.Muted, 120, "—", "health");
                healthDetails.Children.Add(Ui.Muted("This computer has no battery (desktop PC), or Windows can't see it."));
                Results.Set("battery", TestStatus.Skipped, "No battery found");
                return;
            }
            var kv = new List<KeyValuePair<string, string>>();
            if (info.DesignMWh > 0) kv.Add(new KeyValuePair<string, string>("When new", (info.DesignMWh / 1000).ToString("0.0") + " Wh"));
            if (info.FullMWh > 0) kv.Add(new KeyValuePair<string, string>("Full charge today", (info.FullMWh / 1000).ToString("0.0") + " Wh"));
            kv.Add(new KeyValuePair<string, string>("Charge cycles", info.Cycles > 0 ? info.Cycles.ToString() : "Not reported by this battery"));
            var name = (info.Maker + " " + info.Name).Trim();
            if (name != "") kv.Add(new KeyValuePair<string, string>("Battery", name));
            if (info.Chemistry != "") kv.Add(new KeyValuePair<string, string>("Type", info.Chemistry));
            var g = Ui.KV(kv, 130);
            healthDetails.Children.Add(g);

            double h = info.Health;
            if (h < 0)
            {
                healthTitle.Text = "Capacity not reported";
                healthRing.Child = Ui.Ring(0, T.Muted, 120, "?", "health");
                Results.Set("battery", TestStatus.Warn, "Windows didn't report the battery capacity");
                return;
            }
            var status = h >= 80 ? TestStatus.Pass : h >= 60 ? TestStatus.Warn : TestStatus.Fail;
            var shown = Math.Min(h, 100);
            healthRing.Child = Ui.Ring(shown / 100, Ui.StatusBrush(status), 120, shown.ToString("0") + "%", "health");
            healthTitle.Text = status == TestStatus.Pass ? (h >= 95 ? "Excellent condition" : "Good condition") : status == TestStatus.Warn ? "Worn battery" : "Replace the battery soon";
            healthTitle.Foreground = Ui.StatusBrush(status);
            var detail = shown.ToString("0") + "% of original capacity (" + (info.FullMWh / 1000).ToString("0.0") + " of " + (info.DesignMWh / 1000).ToString("0.0") + " Wh)";
            if (info.Cycles > 0) detail += ", " + info.Cycles + " charge cycles";
            if (status == TestStatus.Warn) detail += " - battery is worn";
            if (status == TestStatus.Fail) detail += " - battery should be replaced";
            Results.Set("battery", status, detail);
        }

        async Task OpenWindowsReport()
        {
            var path = Path.Combine(Path.GetTempPath(), "battery-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".html");
            await Task.Run(() => App.Capture("powercfg.exe", "/batteryreport /output \"" + path + "\"", 30000));
            if (File.Exists(path)) App.Open(path);
            else Ui.Message("Battery report", "Windows couldn't create the battery report on this PC.");
        }

        async Task Tick()
        {
            if (reading || !IsVisible && !chargerTesting && !draining) return;
            reading = true;
            try { live = await Task.Run(() => BatteryData.ReadLive()); }
            finally { reading = false; }
            ShowLive();
            if (chargerTesting) ChargerTick();
            if (draining) DrainTick();
        }

        void ShowLive()
        {
            if (!live.HasBattery)
            {
                chargeRing.Child = Ui.Ring(0, T.Muted, 120, "—", "charge");
                stateText.Text = "No battery detected";
                liveDetails.Text = live.OnAc ? "Running on mains power." : "";
                return;
            }
            var c = live.Percent >= 0 ? live.Percent : 0;
            chargeRing.Child = Ui.Ring(c / 100.0, live.Charging ? T.Accent2 : c <= 20 ? T.Bad : T.Accent, 120, live.Percent >= 0 ? live.Percent + "%" : "?", "charge");
            stateText.Text = live.Charging ? "Charging" : live.OnAc ? "Plugged in, not charging" : "On battery";
            var parts = new List<string>();
            if (live.RateMW < 0) parts.Add("Using " + (-live.RateMW / 1000).ToString("0.0") + " W");
            else if (live.RateMW > 0) parts.Add("Charging at " + (live.RateMW / 1000).ToString("0.0") + " W");
            if (live.VoltageMV > 0) parts.Add((live.VoltageMV / 1000).ToString("0.00") + " V");
            if (live.RemainingMWh > 0) parts.Add((live.RemainingMWh / 1000).ToString("0.0") + " Wh left");
            if (!live.OnAc && live.SecondsLeft > 0) parts.Add("about " + TimeSpan.FromSeconds(live.SecondsLeft).ToString(@"h\:mm") + " h remaining");
            liveDetails.Text = string.Join("   ·   ", parts);
        }

        // ---- charger test
        void StartChargerTest()
        {
            if (live != null && !live.HasBattery)
            {
                chargerStatus.Text = "No battery: nothing to test.";
                Results.Set("charger", TestStatus.Skipped, "No battery");
                return;
            }
            chargerTesting = true;
            sawUnplug = sawReplug = false;
            replugTicks = 0;
            chargerStatus.Text = "Step 1: unplug the charger now…";
            Results.Set("charger", TestStatus.Running, "");
        }

        void ChargerTick()
        {
            if (!sawUnplug)
            {
                if (!live.OnAc) { sawUnplug = true; chargerStatus.Text = "✓ Unplugged. Step 2: plug the charger back in…"; }
                return;
            }
            if (!sawReplug)
            {
                if (live.OnAc) { sawReplug = true; chargerStatus.Text = "✓ Charger detected. Checking that the battery charges…"; }
                return;
            }
            replugTicks++;
            if (live.Charging || live.RateMW > 0)
            {
                chargerTesting = false;
                chargerStatus.Text = "✓ The charger works and the battery is charging.";
                Results.Set("charger", TestStatus.Pass, "Charger detected; battery charging" + (live.RateMW > 0 ? " at " + (live.RateMW / 1000).ToString("0") + " W" : ""));
            }
            else if (replugTicks >= 5)
            {
                chargerTesting = false;
                if (live.Percent >= 95)
                {
                    chargerStatus.Text = "✓ Charger detected. The battery is full, so it isn't charging (normal).";
                    Results.Set("charger", TestStatus.Pass, "Charger detected; battery full");
                }
                else
                {
                    chargerStatus.Text = "⚠ Charger detected but the battery isn't charging. It may be a battery-care setting (charge limit), or a faulty battery or charger.";
                    Results.Set("charger", TestStatus.Warn, "Charger detected but battery not charging at " + live.Percent + "%");
                }
            }
        }

        // ---- drain test
        void StartDrain()
        {
            if (live == null || !live.HasBattery) { drainStatus.Text = "No battery: nothing to test."; return; }
            if (live.OnAc) { drainStatus.Text = "Unplug the charger first, then press Start."; return; }
            draining = true;
            drainStart = DateTime.Now;
            drainStartMWh = live.RemainingMWh;
            drainStartPct = live.Percent;
            drainBtn.Content = "■  Stop";
            drainBar.Visibility = Visibility.Visible;
            drainBar.Value = 0;
            drainStatus.Text = "Measuring… keep the charger unplugged.";
            Results.Set("battery_drain", TestStatus.Running, "");
        }

        void StopDrain(string message)
        {
            draining = false;
            drainBtn.Content = "▶  Start 5-minute runtime test";
            drainBar.Visibility = Visibility.Collapsed;
            drainStatus.Text = message;
            if (Results.Get("battery_drain").Status == TestStatus.Running) Results.Set("battery_drain", TestStatus.NotRun, message);
        }

        void DrainTick()
        {
            if (live.OnAc) { StopDrain("Stopped: the charger was plugged in."); return; }
            double secs = (DateTime.Now - drainStart).TotalSeconds;
            drainBar.Value = Math.Min(1, secs / DrainSeconds);
            drainStatus.Text = "Measuring… " + (int)(DrainSeconds - secs) / 60 + ":" + ((int)(DrainSeconds - secs) % 60).ToString("00") + " left. Keep the charger unplugged.";
            if (secs < DrainSeconds) return;

            double hours = secs / 3600;
            string detail;
            double runtimeH;
            if (drainStartMWh > 0 && live.RemainingMWh > 0 && drainStartMWh > live.RemainingMWh)
            {
                double watts = (drainStartMWh - live.RemainingMWh) / 1000 / hours;
                double full = info != null && info.FullMWh > 0 ? info.FullMWh / 1000 : drainStartMWh / 1000;
                runtimeH = full / watts;
                detail = "Average use " + watts.ToString("0.0") + " W → about " + runtimeH.ToString("0.0") + " h on a full charge";
            }
            else
            {
                int used = drainStartPct - live.Percent;
                if (used <= 0)
                {
                    detail = "Battery dropped less than 1% in 5 minutes: more than 8 h estimated";
                    runtimeH = 8;
                }
                else
                {
                    runtimeH = 100.0 / (used / hours);
                    detail = used + "% used in 5 min → about " + runtimeH.ToString("0.0") + " h on a full charge";
                }
            }
            draining = false;
            drainBtn.Content = "▶  Start 5-minute runtime test";
            drainBar.Visibility = Visibility.Collapsed;
            drainStatus.Text = detail;
            Results.Set("battery_drain", runtimeH >= 2 ? TestStatus.Pass : TestStatus.Warn, detail + " (with the load during the test)");
        }
    }
}
