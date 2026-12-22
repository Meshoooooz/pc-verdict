// Program start, native Windows calls, the test-results model and the base class for pages.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace PCVerdict
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            // The app always runs as administrator: its manifest (app.manifest) makes Windows ask at every start,
            // so there's nothing to do here. Every check still copes without admin rights, just with fewer details.
            var app = new Application();
            // Pages start loading while the window is being built (before app.Run), so make sure every
            // "await" in them comes back to the UI thread.
            System.Threading.SynchronizationContext.SetSynchronizationContext(
                new System.Windows.Threading.DispatcherSynchronizationContext(System.Windows.Threading.Dispatcher.CurrentDispatcher));
            Theme.Load(app);
            bool showing = false;
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                App.Log(e.Exception);
                if (showing) return;
                showing = true;
                try { Ui.Message("Something went wrong", e.Exception.Message); }
                catch { }
                finally { showing = false; }
            };
            app.Run(new MainWindow());
        }
    }

    static class App
    {
        public static MainWindow Main;
        public const string Name = "PC Verdict";

        public static bool IsAdmin
        {
            get
            {
                try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }

        public static string ExePath
        {
            get { using (var p = Process.GetCurrentProcess()) return p.MainModule.FileName; }
        }

        // Opens a file, folder or ms-settings: link through Explorer, so it doesn't start with admin rights.
        public static void Open(string target)
        {
            try { Process.Start("explorer.exe", "\"" + target + "\""); }
            catch (Exception ex) { Ui.Message("Couldn't open", ex.Message); }
        }

        // Runs a console tool without a window and returns what it printed ("" on failure).
        public static string Capture(string exe, string args, int timeoutMs = 15000)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage)
                };
                using (var p = Process.Start(psi))
                {
                    var task = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return ""; }
                    return task.Result;
                }
            }
            catch { return ""; }
        }

        // Errors are written to %TEMP%\PCVerdict-errors.log so problems can be traced.
        public static readonly string LogPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PCVerdict-errors.log");

        public static void Log(Exception ex)
        {
            try { System.IO.File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine + Environment.NewLine); }
            catch { }
        }

        public static string SafeFileName(string s)
        {
            var r = new string((s ?? "").Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
            while (r.Contains("--")) r = r.Replace("--", "-");
            return r.Trim('-');
        }
    }

    static class Native
    {
        [DllImport("kernel32.dll")]
        public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [StructLayout(LayoutKind.Sequential)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength = 64;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile,
                         ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        public static MEMORYSTATUSEX Memory()
        {
            var m = new MEMORYSTATUSEX();
            GlobalMemoryStatusEx(m);
            return m;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Dark title bar that matches the app (Windows 10 2004+ / Windows 11).
        public static void DarkTitleBar(Window w)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
                var c = T.Side.Color;
                int caption = c.R | (c.G << 8) | (c.B << 16);
                DwmSetWindowAttribute(h, 35, ref caption, 4);
                int text = 0xE6 | (0xEA << 8) | (0xF2 << 16);
                DwmSetWindowAttribute(h, 36, ref text, 4);
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool EnumDisplayDevices(string device, uint devNum, ref DISPLAY_DEVICE dd, uint flags);
    }

    // ------------------------------------------------------------- results

    enum TestStatus { NotRun, Running, Pass, Warn, Fail, Skipped }

    class TestItem
    {
        public string Id, Name, Description, Page, Icon;
        public bool Auto;
        public TestStatus Status;
        public string Detail = "";
    }

    static class Results
    {
        public static readonly List<TestItem> Items = new List<TestItem>();
        public static event Action<TestItem> Changed;

        // Set by the Full Test while it runs a check: the level ("Light" / "Heavy") the check's result comes from.
        public static string RunningLevel;
        // The Full Test level of each level-dependent check's current result.
        static readonly Dictionary<string, string> levels = new Dictionary<string, string>();

        // Which Full Test level ran the automatic checks: "Light", "Heavy", "Mixed" or "" (none run from the Full Test yet).
        // Only results that are there now count: a check stopped half way, or run again from its own page, drops out.
        public static string AutoLevel
        {
            get
            {
                var used = Items.Where(i => levels.ContainsKey(i.Id) && (i.Status == TestStatus.Pass || i.Status == TestStatus.Warn || i.Status == TestStatus.Fail))
                                .Select(i => levels[i.Id]).Distinct().ToList();
                return used.Count == 0 ? "" : used.Count == 1 ? used[0] : "Mixed";
            }
        }

        public static string LevelText
        {
            get
            {
                return AutoLevel == "Heavy" ? "Heavy test (long stress tests and a read of the whole disk)"
                     : AutoLevel == "Light" ? "Light test (short runs of each test)"
                     : AutoLevel == "Mixed" ? "some at the Light level, some at the Heavy level" : "";
            }
        }

        static Results()
        {
            // automatic checks
            Add("windows", "Windows activation", "Checks that Windows is genuine and activated.", true, "security", Icons.Windows);
            Add("ownership", "Ownership & management", "Checks the PC isn't locked to a company or school (Autopilot, MDM, domain).", true, "security", Icons.Lock);
            Add("drivers", "Drivers & devices", "Looks for devices with missing or failed drivers in Device Manager.", true, "security", Icons.Checklist);
            Add("battery", "Battery health", "Compares the battery's full capacity today with its original capacity.", true, "battery", Icons.Battery);
            Add("storage", "Disk health", "Reads each drive's health, wear, temperature and error counters.", true, "storage", Icons.Storage);
            Add("disk_scan", "Disk surface scan", "Reads areas spread across the whole disk to find bad or slow spots.", true, "storage", Icons.Pixels);
            Add("disk_speed", "Disk speed", "Measures the real read and write speed of the system drive.", true, "storage", Icons.Speed);
            Add("ram", "Memory (RAM) test", "Writes test patterns into free memory and checks every byte.", true, "memory", Icons.Memory);
            Add("cpu", "CPU stress test", "Loads every CPU core and checks that speed doesn't drop (overheating).", true, "cpu", Icons.Cpu);
            Add("gpu", "Graphics card", "Checks GPU drivers and hardware acceleration and runs a 3D test.", true, "gpu", Icons.Gpu);
            Add("display_mode", "Screen resolution", "Checks the screen runs at its full (native) resolution.", true, "display", Icons.Display);
            Add("network", "Wi-Fi, Bluetooth & internet", "Finds the Wi-Fi and Bluetooth adapters and checks the internet connection.", true, "connectivity", Icons.Wifi);
            // manual checks
            Add("screen", "Screen quality", "Full-screen colors and patterns: dead pixels, lines, light bleed, blur.", false, "display", Icons.Pixels);
            Add("keyboard", "Keyboard", "Press every key and check that each one lights up.", false, "keyboard", Icons.Keyboard);
            Add("mouse", "Touchpad / mouse", "Click every button, scroll and draw to check tracking.", false, "mouse", Icons.Mouse);
            Add("speakers", "Speakers", "Play sound on the left and right speakers.", false, "audio", Icons.Audio);
            Add("mic", "Microphone", "Record your voice and play it back.", false, "audio", Icons.Mic);
            Add("webcam", "Camera", "Live camera picture inside the app.", false, "camera", Icons.Camera);
            Add("charger", "Charger & charging", "Unplug and plug in the charger and check that the battery charges.", false, "battery", Icons.Bolt);
            Add("battery_drain", "Battery runtime", "Measures how fast the battery drains over 5 minutes.", false, "battery", Icons.Clock);
            Add("usb", "USB ports", "Plug a USB device into each port and check it's detected.", false, "connectivity", Icons.Usb);
            Add("ports", "Other ports", "HDMI, headphone jack, card reader and charging port.", false, null, Icons.Plug);
            Add("body", "Physical condition", "Hinges, case, screws, screen scratches and keyboard wear.", false, null, Icons.Laptop);
        }

        static void Add(string id, string name, string desc, bool auto, string page, string icon)
        {
            Items.Add(new TestItem { Id = id, Name = name, Description = desc, Auto = auto, Page = page, Icon = icon });
        }

        public static TestItem Get(string id)
        {
            return Items.First(i => i.Id == id);
        }

        public static void Set(string id, TestStatus status, string detail)
        {
            var d = Application.Current.Dispatcher;
            if (!d.CheckAccess())
            {
                d.Invoke(new Action(() => Set(id, status, detail)));
                return;
            }
            var t = Get(id);
            t.Status = status;
            t.Detail = detail ?? "";
            version++;
            if (status == TestStatus.Pass || status == TestStatus.Warn || status == TestStatus.Fail)
            {
                if (RunningLevel != null && TestLevel.Matters(id)) levels[id] = RunningLevel;
                else levels.Remove(id);
            }
            else if (status != TestStatus.Running) levels.Remove(id);
            if (Changed != null) Changed(t);
        }

        // Counts changes to the results, so the exit prompt can tell whether they changed after the report was saved.
        static int version, savedVersion;
        public static bool Saved { get { return version == savedVersion; } }
        public static void MarkSaved() { savedVersion = version; }

        public static void ResetAll()
        {
            foreach (var t in Items) Set(t.Id, TestStatus.NotRun, "");
        }

        public static int Count(TestStatus s)
        {
            return Items.Count(i => i.Status == s);
        }

        public static int NotDone
        {
            get { return Items.Count(i => i.Status == TestStatus.NotRun || i.Status == TestStatus.Running); }
        }

        // Overall verdict for the report.
        public static string Verdict(out SolidColorBrush color)
        {
            int fail = Count(TestStatus.Fail), warn = Count(TestStatus.Warn);
            if (fail > 0) { color = T.Bad; return fail == 1 ? "1 problem found" : fail + " problems found"; }
            if (NotDone > 0 && NotDone == Items.Count) { color = T.Muted; return "Not tested yet"; }
            if (NotDone > 0) { color = T.Accent; return warn > 0 ? "No failures so far, with warnings" : "No problems so far"; }
            if (warn > 0) { color = T.Warn; return "Passed with warnings"; }
            color = T.Good;
            return "All checks passed";
        }
    }

    // ------------------------------------------------------------- pages

    // Base for every page: a title row with action buttons, and scrolling content below.
    class Page : Grid
    {
        public readonly string Key, PageTitle;
        protected readonly WrapPanel Actions;
        protected StackPanel Body;
        readonly Border host;

        public Page(string key, string title, string subtitle)
        {
            Key = key;
            PageTitle = title;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var head = new DockPanel { Margin = new Thickness(32, 24, 28, 12) };
            Actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            DockPanel.SetDock(Actions, Dock.Right);
            head.Children.Add(Actions);
            var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = T.Text });
            if (subtitle != null)
                titles.Children.Add(new TextBlock { Text = subtitle, FontSize = 13, Foreground = T.Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            head.Children.Add(titles);
            Children.Add(head);

            host = new Border();
            Grid.SetRow(host, 1);
            Children.Add(host);
            Body = new StackPanel { Margin = new Thickness(24, 0, 24, 24) };
            host.Child = new ScrollViewer
            {
                Content = Body,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false
            };
        }

        // Pages with their own layout (no outer scrolling).
        protected void SetContent(UIElement e)
        {
            host.Child = e;
            Body = null;
        }

        protected Button Action(string text, string style = "Btn")
        {
            var b = Ui.Btn(text, style);
            b.Margin = new Thickness(8, 0, 0, 0);
            Actions.Children.Add(b);
            return b;
        }

        public virtual void OnShown() { }
        public virtual void OnHidden() { }
        public virtual void OnClosing() { OnHidden(); }
    }

    // Lays cards out in equal columns that adapt to the window width.
    class CardGrid : Panel
    {
        public double MinColumnWidth = 440;
        public int MaxColumns = 3;

        public static readonly DependencyProperty SpanProperty = DependencyProperty.RegisterAttached(
            "Span", typeof(int), typeof(CardGrid), new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

        public static void SetSpan(UIElement e, int span) { e.SetValue(SpanProperty, span); }
        static int GetSpan(UIElement e) { return (int)e.GetValue(SpanProperty); }

        int Columns(double width)
        {
            return Math.Max(1, Math.Min(MaxColumns, (int)(width / MinColumnWidth)));
        }

        protected override Size MeasureOverride(Size avail)
        {
            double w = double.IsInfinity(avail.Width) ? MinColumnWidth * 2 : avail.Width;
            int cols = Columns(w);
            double cw = w / cols, total = 0, rowH = 0;
            int c = 0;
            foreach (UIElement ch in InternalChildren)
            {
                if (ch.Visibility == Visibility.Collapsed) continue;
                int span = Math.Min(cols, Math.Max(1, GetSpan(ch)));
                if (c + span > cols) { total += rowH; rowH = 0; c = 0; }
                ch.Measure(new Size(cw * span, double.PositiveInfinity));
                rowH = Math.Max(rowH, ch.DesiredSize.Height);
                c += span;
            }
            total += rowH;
            return new Size(w, total);
        }

        protected override Size ArrangeOverride(Size final)
        {
            int cols = Columns(final.Width);
            double cw = final.Width / cols, y = 0;
            var row = new List<UIElement>();
            var spans = new List<int>();
            int c = 0;
            Action flush = () =>
            {
                double h = row.Count == 0 ? 0 : row.Max(e => e.DesiredSize.Height);
                double x = 0;
                for (int i = 0; i < row.Count; i++)
                {
                    row[i].Arrange(new Rect(x, y, cw * spans[i], h));
                    x += cw * spans[i];
                }
                y += h;
                row.Clear(); spans.Clear();
                c = 0;
            };
            foreach (UIElement ch in InternalChildren)
            {
                if (ch.Visibility == Visibility.Collapsed) continue;
                int span = Math.Min(cols, Math.Max(1, GetSpan(ch)));
                if (c + span > cols) flush();
                row.Add(ch); spans.Add(span);
                c += span;
            }
            flush();
            return final;
        }
    }
}
