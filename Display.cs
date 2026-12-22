// Display page: screen details (from the screen's EDID), resolution check and full-screen screen tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PCVerdict
{
    class DisplayOutput
    {
        public string Device = "", Adapter = "", Title = "", Maker = "", MakerCode = "", PanelModel = "", Name = "";
        public int Year, Week, NativeW, NativeH, CurW, CurH, CurHz, Bits, Scaling, MaxHz;
        public double WidthMm, HeightMm, DiagonalInch, Ppi, NativeHz;
        public bool Internal, Primary;
        public List<int> RefreshRates = new List<int>();
        public string SizeText { get { return WidthMm > 0 ? (WidthMm / 10).ToString("0.#") + " × " + (HeightMm / 10).ToString("0.#") + " cm" : ""; } }
    }

    static class DisplayInfo
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int index);

        static readonly Dictionary<string, string> Makers = new Dictionary<string, string>
        {
            { "AUO", "AU Optronics" }, { "BOE", "BOE" }, { "CMN", "Innolux" }, { "CMO", "Chi Mei" }, { "INX", "Innolux" }, { "LGD", "LG Display" },
            { "SDC", "Samsung Display" }, { "SEC", "Samsung" }, { "SHP", "Sharp" }, { "NCP", "Nanjing CEC Panda" }, { "IVO", "InfoVision" },
            { "CSO", "CSOT" }, { "TMX", "Tianma" }, { "HSD", "HannStar" }, { "LPL", "LG Philips" }, { "APP", "Apple" }, { "DEL", "Dell" },
            { "SAM", "Samsung" }, { "GSM", "LG" }, { "ACR", "Acer" }, { "AUS", "ASUS" }, { "HWP", "HP" }, { "HPN", "HP" }, { "LEN", "Lenovo" },
            { "BNQ", "BenQ" }, { "AOC", "AOC" }, { "PHL", "Philips" }, { "VSC", "ViewSonic" }, { "MSI", "MSI" }, { "GBT", "Gigabyte" },
            { "SNY", "Sony" }, { "TSB", "Toshiba" }, { "NEC", "NEC" }, { "EIZ", "EIZO" }, { "XMI", "Xiaomi" }, { "HKC", "HKC" }, { "MEI", "Panasonic" }
        };

        public static string TouchText()
        {
            int n = Native.GetSystemMetrics(95);
            return n > 0 ? "Yes (" + n + " touch points)" : "No";
        }

        public static int Scaling()
        {
            try
            {
                var dc = GetDC(IntPtr.Zero);
                int dpi = GetDeviceCaps(dc, 88);
                ReleaseDC(IntPtr.Zero, dc);
                return dpi * 100 / 96;
            }
            catch { return 0; }
        }

        public static List<DisplayOutput> Read()
        {
            var list = new List<DisplayOutput>();
            var ids = SysInfo.Query("WmiMonitorID", @"root\WMI");
            var conns = SysInfo.Query("WmiMonitorConnectionParams", @"root\WMI");
            var basics = SysInfo.Query("WmiMonitorBasicDisplayParams", @"root\WMI");
            int scaling = Scaling();
            var dd = new Native.DISPLAY_DEVICE();
            for (uint devNum = 0; ; devNum++)
            {
                dd = new Native.DISPLAY_DEVICE();
                dd.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                if (!Native.EnumDisplayDevices(null, devNum, ref dd, 0)) break;
                if ((dd.StateFlags & 1) == 0) continue; // not part of the desktop
                var o = new DisplayOutput { Device = dd.DeviceName, Adapter = dd.DeviceString, Primary = (dd.StateFlags & 4) != 0, Scaling = scaling };
                var dm = new Native.DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
                if (Native.EnumDisplaySettings(dd.DeviceName, -1, ref dm))
                {
                    o.CurW = dm.dmPelsWidth; o.CurH = dm.dmPelsHeight; o.CurHz = dm.dmDisplayFrequency; o.Bits = dm.dmBitsPerPel;
                }
                int maxW = 0, maxH = 0;
                var modes = new List<int[]>();
                for (int i = 0; ; i++)
                {
                    var m = new Native.DEVMODE();
                    m.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
                    if (!Native.EnumDisplaySettings(dd.DeviceName, i, ref m)) break;
                    modes.Add(new[] { m.dmPelsWidth, m.dmPelsHeight, m.dmDisplayFrequency });
                    if ((long)m.dmPelsWidth * m.dmPelsHeight > (long)maxW * maxH) { maxW = m.dmPelsWidth; maxH = m.dmPelsHeight; }
                }

                // the monitor behind this output, and its EDID
                var mon = new Native.DISPLAY_DEVICE();
                mon.cb = Marshal.SizeOf(typeof(Native.DISPLAY_DEVICE));
                string monId = Native.EnumDisplayDevices(dd.DeviceName, 0, ref mon, 1) ? mon.DeviceID ?? "" : "";
                string instance = null;
                foreach (var id in ids)
                {
                    var inst = SysInfo.S(id, "InstanceName");
                    var key = inst.EndsWith("_0") ? inst.Substring(0, inst.Length - 2) : inst;
                    if (key != "" && monId.IndexOf(key.Replace('\\', '#'), StringComparison.OrdinalIgnoreCase) >= 0) { instance = inst; break; }
                }
                if (instance == null && ids.Count == 1 && list.Count == 0) instance = SysInfo.S(ids[0], "InstanceName");
                if (instance != null)
                {
                    var key = instance.EndsWith("_0") ? instance.Substring(0, instance.Length - 2) : instance;
                    try
                    {
                        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + key + @"\Device Parameters"))
                            if (k != null) ParseEdid(k.GetValue("EDID") as byte[], o);
                    }
                    catch { }
                    var c = conns.FirstOrDefault(x => SysInfo.S(x, "InstanceName") == instance);
                    if (c != null)
                    {
                        long tech = (long)SysInfo.N(c, "VideoOutputTechnology");
                        o.Internal = tech == 0x80000000L || tech == -2147483648L || tech == 6 || tech == 11 || tech == 13;
                    }
                    var idObj = ids.FirstOrDefault(x => SysInfo.S(x, "InstanceName") == instance);
                    if (idObj != null)
                    {
                        if (o.MakerCode == "") o.MakerCode = WmiText(idObj, "ManufacturerName");
                        if (o.Name == "") o.Name = WmiText(idObj, "UserFriendlyName");
                        if (o.Year == 0) o.Year = (int)SysInfo.N(idObj, "YearOfManufacture");
                    }
                    var b = basics.FirstOrDefault(x => SysInfo.S(x, "InstanceName") == instance);
                    if (b != null && o.WidthMm <= 0)
                    {
                        o.WidthMm = SysInfo.N(b, "MaxHorizontalImageSize") * 10;
                        o.HeightMm = SysInfo.N(b, "MaxVerticalImageSize") * 10;
                    }
                }
                if (o.NativeW <= 0) { o.NativeW = maxW; o.NativeH = maxH; }
                o.RefreshRates = modes.Where(m => m[0] == o.NativeW && m[1] == o.NativeH && m[2] > 1).Select(m => m[2]).Distinct().OrderBy(x => x).ToList();
                o.MaxHz = o.RefreshRates.Count > 0 ? o.RefreshRates.Max() : o.CurHz;
                string maker;
                if (Makers.TryGetValue(o.MakerCode, out maker)) o.Maker = maker;
                else o.Maker = o.MakerCode;
                if (o.WidthMm > 0 && o.HeightMm > 0)
                {
                    o.DiagonalInch = Math.Sqrt(o.WidthMm * o.WidthMm + o.HeightMm * o.HeightMm) / 25.4;
                    if (o.NativeW > 0) o.Ppi = Math.Sqrt((double)o.NativeW * o.NativeW + (double)o.NativeH * o.NativeH) / o.DiagonalInch;
                }
                if (o.Name != "") o.Title = o.Name;
                else if (o.Internal) o.Title = "Built-in screen" + (o.PanelModel != "" ? " (" + o.PanelModel + ")" : "");
                else o.Title = (o.Maker != "" ? o.Maker + " " : "") + "monitor";
                list.Add(o);
            }
            return list.OrderByDescending(x => x.Internal).ThenByDescending(x => x.Primary).ToList();
        }

        static string WmiText(ManagementBaseObject o, string prop)
        {
            try
            {
                var arr = o[prop] as ushort[];
                if (arr == null) return "";
                return new string(arr.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
            }
            catch { return ""; }
        }

        // 13-byte EDID text field: ends at a line feed; some makers pack two codes separated by a non-text byte.
        static string EdidText(byte[] e, int start)
        {
            var parts = new List<string>();
            var cur = new StringBuilder();
            for (int i = start; i < start + 13 && i < e.Length; i++)
            {
                byte b = e[i];
                if (b == 0x0A) break;
                if (b >= 0x20 && b <= 0x7E) cur.Append((char)b);
                else { if (cur.ToString().Trim() != "") parts.Add(cur.ToString().Trim()); cur.Clear(); }
            }
            if (cur.ToString().Trim() != "") parts.Add(cur.ToString().Trim());
            return string.Join(" · ", parts);
        }

        static void ParseEdid(byte[] e, DisplayOutput o)
        {
            if (e == null || e.Length < 128) return;
            int mid = (e[8] << 8) | e[9];
            o.MakerCode = "" + (char)('A' - 1 + ((mid >> 10) & 31)) + (char)('A' - 1 + ((mid >> 5) & 31)) + (char)('A' - 1 + (mid & 31));
            o.Week = e[16];
            o.Year = e[17] + 1990;
            var texts = new List<string>();
            for (int d = 54; d <= 108; d += 18)
            {
                if (e[d] == 0 && e[d + 1] == 0)
                {
                    int tag = e[d + 3];
                    var text = EdidText(e, d + 5);
                    if (tag == 0xFC && text != "") o.Name = text;
                    else if (tag == 0xFE && text != "") texts.Add(text);
                }
                else if (d == 54)
                {
                    int clock = (e[d] | (e[d + 1] << 8)) * 10000;
                    int ha = e[d + 2] | ((e[d + 4] & 0xF0) << 4), hb = e[d + 3] | ((e[d + 4] & 0x0F) << 8);
                    int va = e[d + 5] | ((e[d + 7] & 0xF0) << 4), vb = e[d + 6] | ((e[d + 7] & 0x0F) << 8);
                    o.NativeW = ha;
                    o.NativeH = va;
                    if ((long)(ha + hb) * (va + vb) > 0) o.NativeHz = clock / (double)((long)(ha + hb) * (va + vb));
                    o.WidthMm = e[d + 12] | ((e[d + 14] & 0xF0) << 4);
                    o.HeightMm = e[d + 13] | ((e[d + 14] & 0x0F) << 8);
                }
            }
            if (texts.Count > 0) o.PanelModel = texts[texts.Count - 1];
            if ((o.WidthMm <= 0 || o.HeightMm <= 0) && e[21] > 0) { o.WidthMm = e[21] * 10; o.HeightMm = e[22] * 10; }
        }
    }

    class DisplayPage : Page
    {
        readonly CardGrid info;
        readonly HashSet<string> viewed = new HashSet<string>();
        readonly TextBlock brightStatus, videoNote;
        readonly string videoCredit;
        List<DisplayOutput> outs;
        bool loaded, brightBusy;

        public DisplayPage() : base("display", "Display", "Screen details, and full-screen tests for dead pixels, sharpness, motion, brightness and video.")
        {
            info = new CardGrid { MinColumnWidth = 440, MaxColumns = 2 };
            Body.Children.Add(info);
            Body.Children.Add(Ui.Label("Screen tests"));

            var tests = new CardGrid { MinColumnWidth = 300, MaxColumns = 3 };
            tests.Children.Add(TestTile(Icons.Pixels, Ui.B("#F472B6"), "Dead pixels & colors",
                "Full-screen colors. Look for black or colored dots, lines, dark patches, and light leaking at the edges on black.", "Start",
                () => { new ScreenTestWindow().ShowDialog(); viewed.Add("colors"); AskScreen(); }));
            tests.Children.Add(TestTile(Icons.Display, T.Accent2, "Sharpness (native pixels)",
                "A chart drawn pixel-by-pixel for this screen. Fine lines must look crisp, not gray or blurry, and all four edges must be visible.", "Open chart",
                () => { new SharpnessWindow().ShowDialog(); viewed.Add("sharpness"); }));
            tests.Children.Add(TestTile(Icons.Speed, T.Accent, "Motion & refresh rate",
                "Moving shapes at different speeds, with the measured frame rate. Motion should be smooth, with no stutter or tearing.", "Start",
                () => { new MotionWindow().ShowDialog(); viewed.Add("motion"); }));
            brightStatus = Ui.Muted("");
            tests.Children.Add(TestTile(Icons.Bolt, T.Warn, "Brightness",
                "Sweeps the screen brightness down and back up, then restores it. The backlight should change evenly without flicker.", "Start",
                async () => { await BrightnessTest(); viewed.Add("brightness"); }, brightStatus));
            var bundled = BundledVideos();
            videoCredit = VideoCredit(bundled);
            videoNote = Ui.Muted("");
            SetVideoNote(null);
            if (bundled.Count > 1)
                tests.Children.Add(TestTile(Icons.Video, Ui.B("#A78BFA"), "Video playback (4K)",
                    "Plays the included 4K videos full screen, one after another in a loop: colorful nature clips, then a test clip. " +
                    "Each shows its resolution next to the screen's. They should play smoothly, without stutter.", "Play 4K videos",
                    () => { if (PlayVideos(BundledVideos())) viewed.Add("video"); }, videoNote,
                    "Choose another…", () => { if (PlayVideo(null)) viewed.Add("video"); }));
            else if (bundled.Count == 1)
                tests.Children.Add(TestTile(Icons.Video, Ui.B("#A78BFA"), "Video playback (4K)",
                    "Plays the included 4K test video full screen and shows its resolution next to the screen's. It should play smoothly, without stutter.", "Play 4K video",
                    () => { if (PlayVideos(BundledVideos())) viewed.Add("video"); }, videoNote,
                    "Choose another…", () => { if (PlayVideo(null)) viewed.Add("video"); }));
            else
                tests.Children.Add(TestTile(Icons.Video, Ui.B("#A78BFA"), "Video playback (4K)",
                    "Plays a video file of your choice full screen, e.g. a 4K test video, and shows its resolution next to the screen's.", "Choose video…",
                    () => { if (PlayVideo(null)) viewed.Add("video"); }, videoNote));
            var tip = new StackPanel();
            tip.Children.Add(new TextBlock { Text = "How to judge", FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = T.Text, Margin = new Thickness(0, 0, 0, 8) });
            tip.Children.Add(Ui.Muted("Do the tests in a dim room at full brightness. One stuck or dead pixel is common on used screens; " +
                                      "groups of them, lines, a yellow/pink tint, strong light bleed or flicker are real defects."));
            tests.Children.Add(Ui.Card(null, tip));
            Body.Children.Add(tests);
            var vb = new VerdictBar("screen", "Did the screen pass every test?", () => viewed.Count == 0 ? "" : "Tests viewed: " + string.Join(", ", viewed));
            vb.Margin = new Thickness(8, 10, 8, 0);
            Body.Children.Add(vb);
        }

        static UIElement TestTile(string icon, SolidColorBrush color, string title, string text, string button, System.Action run, TextBlock extra = null,
                                  string button2 = null, System.Action run2 = null)
        {
            var sp = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(Ui.IconTile(icon, color, 36));
            head.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = T.Text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            sp.Children.Add(head);
            sp.Children.Add(Ui.Muted(text));
            var buttons = new WrapPanel { Margin = new Thickness(0, 6, 0, 4) };
            var b = Ui.Btn(button);
            b.Click += (s, e) => run();
            buttons.Children.Add(b);
            if (button2 != null && run2 != null)
            {
                var b2 = Ui.Btn(button2);
                b2.Margin = new Thickness(8, 0, 0, 0);
                b2.Click += (s, e) => run2();
                buttons.Children.Add(b2);
            }
            sp.Children.Add(buttons);
            if (extra != null) sp.Children.Add(extra);
            return Ui.Card(null, sp);
        }

        public override void OnShown()
        {
            if (loaded) return;
            loaded = true;
            Load();
        }

        async void Load()
        {
            outs = await Task.Run(() => DisplayInfo.Read());
            Show();
        }

        void Show()
        {
            info.Children.Clear();
            foreach (var o in outs)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var left = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
                left.Children.Add(Ui.Big(o.DiagonalInch > 0 ? o.DiagonalInch.ToString("0.0") + "″" : "—", 40));
                left.Children.Add(Ui.Muted(o.NativeW > 0 ? o.NativeW + " × " + o.NativeH : ""));
                left.Children.Add(Ui.Muted(o.MaxHz > 0 ? "up to " + o.MaxHz + " Hz" : ""));
                g.Children.Add(left);
                var kv = new List<KeyValuePair<string, string>>();
                kv.Add(new KeyValuePair<string, string>("Screen", o.Title));
                if (o.Maker != "") kv.Add(new KeyValuePair<string, string>("Panel maker", o.Maker + (o.MakerCode != "" && o.Maker != o.MakerCode ? " (" + o.MakerCode + ")" : "")));
                if (o.PanelModel != "") kv.Add(new KeyValuePair<string, string>("Panel model", o.PanelModel));
                if (o.Year > 1990) kv.Add(new KeyValuePair<string, string>("Made in", o.Year + (o.Week > 0 && o.Week <= 53 ? ", week " + o.Week : "")));
                if (o.WidthMm > 0) kv.Add(new KeyValuePair<string, string>("Size", o.DiagonalInch.ToString("0.0") + "″ diagonal  (" + o.SizeText + ")"));
                kv.Add(new KeyValuePair<string, string>("Native resolution", o.NativeW + " × " + o.NativeH + ResolutionName(o.NativeW, o.NativeH)));
                kv.Add(new KeyValuePair<string, string>("Current mode", o.CurW + " × " + o.CurH + " @ " + o.CurHz + " Hz" + (o.CurW == o.NativeW && o.CurH == o.NativeH ? "  ✓ native" : "  ⚠ not native")));
                if (o.RefreshRates.Count > 0) kv.Add(new KeyValuePair<string, string>("Refresh rates", string.Join(", ", o.RefreshRates) + " Hz"));
                if (o.Ppi > 0) kv.Add(new KeyValuePair<string, string>("Pixel density", o.Ppi.ToString("0") + " pixels per inch"));
                if (o.Scaling > 0) kv.Add(new KeyValuePair<string, string>("Windows scaling", o.Scaling + "%"));
                if (o.Bits > 0) kv.Add(new KeyValuePair<string, string>("Color depth", o.Bits + "-bit desktop"));
                if (o.Internal) kv.Add(new KeyValuePair<string, string>("Touch screen", DisplayInfo.TouchText()));
                kv.Add(new KeyValuePair<string, string>("Connected to", o.Adapter + (o.Internal ? " (built-in)" : "")));
                var kvg = Ui.KV(kv, 130);
                Grid.SetColumn(kvg, 1);
                g.Children.Add(kvg);
                info.Children.Add(Ui.Card(o.Internal ? "Built-in screen" : o.Primary ? "Main screen" : "Screen", g, double.NaN, Icons.Display, Ui.B("#60A5FA")));
            }
            var main = outs.FirstOrDefault();
            if (main != null)
                SetVideoNote(main.NativeW >= 3840
                    ? "This screen is " + main.NativeW + " × " + main.NativeH + ", so 4K video is shown pixel for pixel: fine detail should look crisp."
                    : "This screen is " + main.NativeW + " × " + main.NativeH + ". 4K video (3840 × 2160) is scaled down to fit, so it checks smooth playback, colors and the graphics card's " +
                      "video decoder, not extra sharpness. Use the Sharpness chart to check every pixel.");
        }

        // The note under the video tile: what the test shows on this screen, then the credit for the included clip.
        void SetVideoNote(string why)
        {
            videoNote.Inlines.Clear();
            if (!string.IsNullOrEmpty(why)) videoNote.Inlines.Add(new System.Windows.Documents.Run(why));
            if (videoCredit == null) return;
            if (videoNote.Inlines.Count > 0) videoNote.Inlines.Add(new System.Windows.Documents.LineBreak());
            videoNote.Inlines.Add(new System.Windows.Documents.Run(videoCredit) { FontSize = 11, Foreground = T.Faint });
        }

        static string ResolutionName(int w, int h)
        {
            if (w == 3840 && h == 2160) return "  (4K UHD)";
            if (w == 2560 && h == 1440) return "  (QHD)";
            if (w == 2560 && h == 1600) return "  (WQXGA)";
            if (w == 1920 && h == 1080) return "  (Full HD)";
            if (w == 1920 && h == 1200) return "  (WUXGA)";
            if (w == 1366 && h == 768) return "  (HD)";
            if (w == 3200 && h == 1800) return "  (QHD+)";
            return "";
        }

        public async Task RunAuto()
        {
            App.Main.ShowPage("display");
            outs = await Task.Run(() => DisplayInfo.Read());
            loaded = true;
            Show();
            if (outs.Count == 0) { Results.Set("display_mode", TestStatus.Warn, "No screen found"); return; }
            var problems = new List<string>();
            var details = new List<string>();
            foreach (var o in outs)
            {
                string name = o.Internal ? "Built-in screen" : o.Title;
                details.Add(name + " " + (o.DiagonalInch > 0 ? o.DiagonalInch.ToString("0.0") + "″ " : "") + o.CurW + "×" + o.CurH + " @ " + o.CurHz + " Hz" +
                            (o.MaxHz > o.CurHz ? " (" + o.MaxHz + " Hz available)" : ""));
                if (o.NativeW > 0 && (o.CurW != o.NativeW || o.CurH != o.NativeH))
                    problems.Add(name + " runs at " + o.CurW + "×" + o.CurH + " but its native resolution is " + o.NativeW + "×" + o.NativeH + " (blurry picture)");
            }
            if (problems.Count > 0) Results.Set("display_mode", TestStatus.Warn, string.Join("; ", problems));
            else Results.Set("display_mode", TestStatus.Pass, "Native resolution in use: " + string.Join("; ", details));
        }

        void AskScreen()
        {
            int r = Ui.Ask("Screen test", "Did every color look clean? No dead or stuck pixels, no lines, no dark patches, and no strong light leaking at the edges on the black screen.",
                           "Yes, clean", "No, I saw a problem", "Not sure");
            if (r == 0) Results.Set("screen", TestStatus.Pass, "No dead pixels, lines or bleed seen" + (viewed.Count > 1 ? " · tests viewed: " + string.Join(", ", viewed) : ""));
            else if (r == 1)
            {
                var note = Ui.Prompt("What did you see?", "For example: 2 dead pixels near the center, light bleed bottom left.");
                Results.Set("screen", TestStatus.Fail, "Screen defect: " + (note == "" ? "seen during the color test" : note));
            }
        }

        async Task BrightnessTest()
        {
            if (brightBusy) return;
            brightBusy = true;
            try
            {
                var cur = await Task.Run(() => SysInfo.Query("WmiMonitorBrightness", @"root\WMI"));
                var methods = await Task.Run(() => SysInfo.Query("WmiMonitorBrightnessMethods", @"root\WMI"));
                if (cur.Count == 0 || methods.Count == 0)
                {
                    brightStatus.Text = "Brightness can't be controlled by apps on this screen (normal for external monitors). Use the screen's own buttons.";
                    return;
                }
                int orig = (int)SysInfo.N(cur[0], "CurrentBrightness");
                var m = methods[0];
                var steps = new List<int>();
                for (int v = 100; v >= 10; v -= 10) steps.Add(v);
                for (int v = 20; v <= 100; v += 10) steps.Add(v);
                Exception failure = null;
                try
                {
                    foreach (var v in steps)
                    {
                        brightStatus.Text = "Brightness " + v + "%… watch for flicker or uneven areas.";
                        int level = v;
                        await Task.Run(() => m.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)level }));
                        await Task.Delay(350);
                    }
                }
                catch (Exception ex) { failure = ex; }
                // always put the brightness back where it was
                int o = orig;
                await Task.Run(() => { try { m.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)o }); } catch { } });
                if (failure != null) throw failure;
                brightStatus.Text = "Done. Brightness set back to " + orig + "%.";
            }
            catch (Exception ex) { brightStatus.Text = "Brightness test failed: " + ex.Message; }
            finally { brightBusy = false; }
        }

        static readonly string[] VideoExts = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv" };

        static string VideosFolder()
        {
            try { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(App.ExePath), "Videos"); }
            catch { return null; }
        }

        // The videos that ship in the "Videos" folder next to the app, in name order (the numbered nature clips first).
        static List<string> BundledVideos()
        {
            try
            {
                var dir = VideosFolder();
                if (dir == null || !System.IO.Directory.Exists(dir)) return new List<string>();
                return System.IO.Directory.GetFiles(dir).Where(f => VideoExts.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()))
                       .OrderBy(f => System.IO.Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch { return new List<string>(); }
        }

        // The nature clips that come with the app (Mixkit Stock Video Free License: free to use, credit appreciated but not required).
        static readonly string[] MixkitClips = { "1 Macaw parrot (4K).mp4", "2 Green parrots (4K).mp4", "3 Sunflower field (4K).mp4", "4 Elephants (4K).mp4" };

        static string VideoCredit(List<string> files)
        {
            var names = files.Select(f => System.IO.Path.GetFileName(f)).ToList();
            var parts = new List<string>();
            int mixkit = names.Count(n => MixkitClips.Contains(n, StringComparer.OrdinalIgnoreCase));
            bool jellyfin = names.Any(n => n.IndexOf("Jellyfin", StringComparison.OrdinalIgnoreCase) >= 0);
            if (mixkit > 0) parts.Add((mixkit == 1 ? "4K nature clip" : "4K nature clips") + " from Mixkit (Mixkit free license)");
            if (jellyfin) parts.Add("3840 × 2160 H.264 test clip from the Jellyfin project (by Gnattu, CC BY-SA 4.0)");
            if (parts.Count == 0) return null;
            return (mixkit + (jellyfin ? 1 : 0) == 1 ? "Included video: " : "Included videos: ") + string.Join("; ", parts) + ".";
        }

        bool PlayVideos(List<string> files)
        {
            files = files.Where(System.IO.File.Exists).ToList();
            if (files.Count == 0) return PlayVideo(null);
            new VideoWindow(files).ShowDialog();
            return true;
        }

        // file = null asks the user to choose a video.
        bool PlayVideo(string file)
        {
            if (file == null || !System.IO.File.Exists(file))
            {
                var dir = VideosFolder();
                var dlg = new OpenFileDialog
                {
                    Title = "Choose a video (a 4K test video works best)",
                    Filter = "Videos (*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv)|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv|All files (*.*)|*.*",
                    InitialDirectory = dir != null && System.IO.Directory.Exists(dir) ? dir : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
                };
                if (dlg.ShowDialog(App.Main) != true) return false;
                file = dlg.FileName;
            }
            new VideoWindow(file).ShowDialog();
            return true;
        }
    }

    // ------------------------------------------------------------ full-screen tests

    abstract class FullScreenWindow : Window
    {
        protected readonly Grid Root = new Grid();
        protected readonly Border Hint;
        protected readonly TextBlock HintText;

        protected FullScreenWindow()
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = Brushes.Black;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var area = SystemParameters.WorkArea;
            Left = 0; Top = 0;
            WindowState = WindowState.Maximized;
            UseLayoutRounding = true;
            HintText = new TextBlock { Foreground = Brushes.White, FontSize = 15, TextAlignment = TextAlignment.Center, FontFamily = T.Font, TextWrapping = TextWrapping.Wrap };
            Hint = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(215, 14, 21, 40)),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(20, 12, 20, 12),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 44),
                MaxWidth = 900,
                Child = HintText
            };
            Content = Root;
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.H) Hint.Visibility = Hint.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                else OnKey(e.Key);
            };
        }

        protected virtual void OnKey(Key k) { }

        protected void AddHint()
        {
            Panel.SetZIndex(Hint, 10);
            Root.Children.Add(Hint);
        }

        protected double ScaleX
        {
            get { var s = PresentationSource.FromVisual(this); return s == null ? 1 : s.CompositionTarget.TransformToDevice.M11; }
        }
    }

    class ScreenTestWindow : FullScreenWindow
    {
        readonly List<Brush> patterns = new List<Brush>();
        readonly List<string> names = new List<string>();
        int index;

        public ScreenTestWindow()
        {
            AddSolid("Red", Colors.Red); AddSolid("Green", Colors.Lime); AddSolid("Blue", Colors.Blue);
            AddSolid("White", Colors.White); AddSolid("Black: look for light leaking at the edges", Colors.Black);
            AddSolid("Gray", Color.FromRgb(128, 128, 128));
            AddSolid("Cyan", Colors.Cyan); AddSolid("Magenta", Colors.Magenta); AddSolid("Yellow", Colors.Yellow);
            var hg = new LinearGradientBrush(Colors.Black, Colors.White, 0);
            hg.Freeze(); patterns.Add(hg); names.Add("Gradient: should be smooth, without bands");
            var rg = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Colors.Red, 0), new GradientStop(Colors.Yellow, 0.2), new GradientStop(Colors.Lime, 0.4),
                new GradientStop(Colors.Cyan, 0.6), new GradientStop(Colors.Blue, 0.8), new GradientStop(Colors.Magenta, 1)
            }, 0);
            rg.Freeze(); patterns.Add(rg); names.Add("Color spectrum");
            AddHint();
            Apply();
            MouseLeftButtonDown += (s, e) => Next(1);
            MouseRightButtonDown += (s, e) => Next(-1);
        }

        protected override void OnKey(Key k)
        {
            if (k == Key.Left) Next(-1);
            else if (k == Key.Space || k == Key.Right || k == Key.Enter) Next(1);
        }

        void AddSolid(string name, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            patterns.Add(b);
            names.Add(name);
        }

        void Next(int d)
        {
            if (d > 0 && index == patterns.Count - 1) { Close(); return; }
            index = (index + d + patterns.Count) % patterns.Count;
            Apply();
        }

        void Apply()
        {
            Root.Background = patterns[index];
            HintText.Text = (index + 1) + " / " + patterns.Count + "   ·   " + names[index] +
                            "\nClick or Space = next    Right-click or ← = back    H = hide this    Esc = finish";
        }
    }

    // A chart drawn at the screen's real pixels (1 chart pixel = 1 screen pixel).
    class SharpnessWindow : FullScreenWindow
    {
        public SharpnessWindow()
        {
            Loaded += (s, e) => Build();
            MouseLeftButtonDown += (s, e) => Close();
        }

        void Build()
        {
            var src = PresentationSource.FromVisual(this);
            double sx = src.CompositionTarget.TransformToDevice.M11, sy = src.CompositionTarget.TransformToDevice.M22;
            int W = (int)Math.Round(ActualWidth * sx), H = (int)Math.Round(ActualHeight * sy);
            if (W < 200 || H < 200) return;
            var dv = new DrawingVisual();
            RenderOptions.SetEdgeMode(dv, EdgeMode.Aliased);
            using (var dc = dv.RenderOpen()) Draw(dc, W, H);
            var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var img = new Image { Source = rtb, Width = W / sx, Height = H / sy, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            Root.Children.Add(img);
        }

        static BitmapSource Patch(int w, int h, Func<int, int, bool> white)
        {
            var px = new int[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) px[y * w + x] = white(x, y) ? unchecked((int)0xFFFFFFFF) : unchecked((int)0xFF000000);
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        static FormattedText Text(string s, double size, Brush b, bool bold = false)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, 1.0);
        }

        static void Draw(DrawingContext dc, int W, int H)
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, W, H));
            var white = Brushes.White;
            // 1-pixel frame on the very edge of the screen, and corner marks
            dc.DrawRectangle(white, null, new Rect(0, 0, W, 1));
            dc.DrawRectangle(white, null, new Rect(0, H - 1, W, 1));
            dc.DrawRectangle(white, null, new Rect(0, 0, 1, H));
            dc.DrawRectangle(white, null, new Rect(W - 1, 0, 1, H));
            int cm = Math.Max(30, W / 40);
            foreach (var c in new[] { new Point(3, 3), new Point(W - 3 - cm, 3), new Point(3, H - 3 - cm), new Point(W - 3 - cm, H - 3 - cm) })
            {
                dc.DrawRectangle(Brushes.Red, null, new Rect(c.X, c.Y, cm, 3));
                dc.DrawRectangle(Brushes.Red, null, new Rect(c.X, c.Y, 3, cm));
                dc.DrawRectangle(Brushes.Red, null, new Rect(c.X, c.Y + cm - 3, cm, 3));
                dc.DrawRectangle(Brushes.Red, null, new Rect(c.X + cm - 3, c.Y, 3, cm));
            }
            // centre circle (should be perfectly round) and cross
            var pen = new Pen(Ui.B("#4B5563"), 1);
            dc.DrawLine(pen, new Point(W / 2 + 0.5, 0), new Point(W / 2 + 0.5, H));
            dc.DrawLine(pen, new Point(0, H / 2 + 0.5), new Point(W, H / 2 + 0.5));
            dc.DrawEllipse(null, new Pen(Ui.B("#6B7280"), 2), new Point(W / 2, H / 2), H * 0.42, H * 0.42);

            var title = Text("Native pixel chart  ·  " + W + " × " + H + " pixels", Math.Max(18, H / 40.0), white, true);
            dc.DrawText(title, new Point((W - title.Width) / 2, H * 0.07));
            var sub = Text("Fine lines and checkers should look crisp and even, not gray mush, wavy or blurry. The red corners and the thin white frame must all be visible.",
                Math.Max(12, H / 75.0), Ui.B("#C7D2FE"));
            sub.MaxTextWidth = W * 0.8;
            sub.TextAlignment = TextAlignment.Center;
            dc.DrawText(sub, new Point(W * 0.1, H * 0.07 + title.Height + 6));

            // test patches
            int pw = Math.Max(120, W / 10), ph = Math.Max(80, H / 9), gap = Math.Max(16, W / 80);
            var patches = new List<KeyValuePair<string, BitmapSource>>
            {
                new KeyValuePair<string, BitmapSource>("1-px vertical lines", Patch(pw, ph, (x, y) => x % 2 == 0)),
                new KeyValuePair<string, BitmapSource>("1-px horizontal lines", Patch(pw, ph, (x, y) => y % 2 == 0)),
                new KeyValuePair<string, BitmapSource>("1-px checkerboard", Patch(pw, ph, (x, y) => (x + y) % 2 == 0)),
                new KeyValuePair<string, BitmapSource>("2-px lines", Patch(pw, ph, (x, y) => (x / 2) % 2 == 0)),
                new KeyValuePair<string, BitmapSource>("2-px checkerboard", Patch(pw, ph, (x, y) => ((x / 2) + (y / 2)) % 2 == 0)),
                new KeyValuePair<string, BitmapSource>("Diagonal lines", Patch(pw, ph, (x, y) => (x + y) % 4 == 0)),
            };
            int total = patches.Count * pw + (patches.Count - 1) * gap;
            int px0 = (W - total) / 2, py0 = (int)(H * 0.30);
            var labelSize = Math.Max(11, H / 85.0);
            for (int i = 0; i < patches.Count; i++)
            {
                int x = px0 + i * (pw + gap);
                dc.DrawImage(patches[i].Value, new Rect(x, py0, pw, ph));
                dc.DrawRectangle(null, new Pen(Ui.B("#374151"), 1), new Rect(x - 0.5, py0 - 0.5, pw + 1, ph + 1));
                var l = Text(patches[i].Key, labelSize, Ui.B("#9CA3AF"));
                dc.DrawText(l, new Point(x + (pw - l.Width) / 2, py0 + ph + 6));
            }

            // gray steps
            int sy0 = py0 + ph + (int)(H * 0.07);
            int steps = 16, sw = Math.Min(W * 6 / 10 / steps, 90), sh = Math.Max(40, H / 18);
            int sx0 = (W - steps * sw) / 2;
            for (int i = 0; i < steps; i++)
            {
                byte v = (byte)(i * 255 / (steps - 1));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(v, v, v)), null, new Rect(sx0 + i * sw, sy0, sw, sh));
            }
            var gl = Text("16 gray steps: each block should look different from its neighbours", labelSize, Ui.B("#9CA3AF"));
            dc.DrawText(gl, new Point((W - gl.Width) / 2, sy0 + sh + 6));
            // near black and near white
            int ny = sy0 + sh + (int)(H * 0.06);
            byte[] darks = { 0, 3, 6, 9, 12, 16, 20, 24 }, lights = { 231, 235, 239, 243, 247, 250, 253, 255 };
            int bw = Math.Min(W / 24, 70), bh = Math.Max(36, H / 20);
            int dx0 = W / 2 - gap - darks.Length * bw, lx0 = W / 2 + gap;
            for (int i = 0; i < darks.Length; i++)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(darks[i], darks[i], darks[i])), new Pen(Ui.B("#1F2937"), 1), new Rect(dx0 + i * bw, ny, bw, bh));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(lights[i], lights[i], lights[i])), null, new Rect(lx0 + i * bw, ny, bw, bh));
            }
            var dl = Text("Near-black: you should see most steps", labelSize, Ui.B("#9CA3AF"));
            dc.DrawText(dl, new Point(dx0 + (darks.Length * bw - dl.Width) / 2, ny + bh + 6));
            var ll = Text("Near-white: you should see most steps", labelSize, Ui.B("#9CA3AF"));
            dc.DrawText(ll, new Point(lx0 + (lights.Length * bw - ll.Width) / 2, ny + bh + 6));

            // small text
            int ty = ny + bh + (int)(H * 0.07);
            double tx = W * 0.18;
            foreach (var size in new[] { 8.0, 9.0, 10.0, 11.0, 12.0, 14.0 })
            {
                var t = Text(size + " px  The quick brown fox jumps over the lazy dog 0123456789", size, white);
                dc.DrawText(t, new Point(tx, ty));
                ty += (int)(size * 1.6);
            }
            var esc = Text("Click or press Esc to close", labelSize, Ui.B("#6B7280"));
            dc.DrawText(esc, new Point(W - esc.Width - W * 0.05, H - esc.Height - H * 0.04));
        }
    }

    // Moving shapes and the measured frame rate.
    class MotionWindow : FullScreenWindow
    {
        readonly Canvas canvas = new Canvas();
        readonly List<Border> movers = new List<Border>();
        readonly double[] speeds = { 480, 960, 1920 };
        readonly List<Border> frameBoxes = new List<Border>();
        readonly TextBlock fpsText;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Queue<double> stamps = new Queue<double>();
        TimeSpan lastRender;
        long frame;
        readonly int reportedHz;

        public MotionWindow()
        {
            Root.Children.Add(canvas);
            var dm = new Native.DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
            if (Native.EnumDisplaySettings(null, -1, ref dm)) reportedHz = dm.dmDisplayFrequency;
            fpsText = new TextBlock { Foreground = Brushes.White, FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Margin = new Thickness(40, 30, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            Root.Children.Add(fpsText);
            for (int i = 0; i < speeds.Length; i++)
            {
                var b = new Border
                {
                    Width = 120, Height = 120, CornerRadius = new CornerRadius(18), Background = i == 0 ? T.Good : i == 1 ? T.Accent2 : T.Accent,
                    Child = new TextBlock { Text = speeds[i] + "\npx/s", Foreground = Brushes.Black, FontSize = 18, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                movers.Add(b);
                canvas.Children.Add(b);
            }
            for (int i = 0; i < 12; i++)
            {
                var fb = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(6), Background = T.Card2 };
                frameBoxes.Add(fb);
                canvas.Children.Add(fb);
            }
            HintText.Text = "Moving squares should glide smoothly, without stutter, jumps or tearing lines. Some blur behind them is normal on LCD screens.\n" +
                            "The row of boxes lights one box per frame. H = hide this   Esc = close";
            AddHint();
            CompositionTarget.Rendering += OnRender;
            Closed += (s, e) => CompositionTarget.Rendering -= OnRender;
            MouseLeftButtonDown += (s, e) => Close();
        }

        void OnRender(object sender, EventArgs e)
        {
            var re = e as RenderingEventArgs;
            if (re != null)
            {
                if (re.RenderingTime == lastRender) return;
                lastRender = re.RenderingTime;
            }
            double t = clock.Elapsed.TotalSeconds;
            stamps.Enqueue(t);
            while (stamps.Count > 2 && t - stamps.Peek() > 1.0) stamps.Dequeue();
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0) return;
            for (int i = 0; i < movers.Count; i++)
            {
                double travel = w + 120;
                double x = (t * speeds[i]) % travel - 120;
                Canvas.SetLeft(movers[i], x);
                Canvas.SetTop(movers[i], h * (0.25 + i * 0.2));
            }
            frame++;
            double startX = (w - frameBoxes.Count * 44) / 2;
            for (int i = 0; i < frameBoxes.Count; i++)
            {
                Canvas.SetLeft(frameBoxes[i], startX + i * 44);
                Canvas.SetTop(frameBoxes[i], h * 0.13);
                frameBoxes[i].Background = frame % frameBoxes.Count == i ? Brushes.White : T.Card2;
            }
            if (frame % 15 == 0 && stamps.Count > 10)
            {
                double fps = (stamps.Count - 1) / (stamps.Last() - stamps.Peek());
                fpsText.Text = fps.ToString("0") + " frames per second" + (reportedHz > 0 ? "   ·   screen set to " + reportedHz + " Hz" : "");
            }
        }
    }

    // Plays one video, or a list of videos one after another, full screen and in a loop, with each video's resolution shown.
    class VideoWindow : FullScreenWindow
    {
        readonly MediaElement media;
        readonly TextBlock top;
        readonly ProgressBar pos;
        readonly DispatcherTimer timer;
        readonly List<string> files;
        int index;
        bool playing;

        public VideoWindow(string file) : this(new List<string> { file }) { }

        public VideoWindow(List<string> playlist)
        {
            files = playlist;
            media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform };
            Root.Children.Add(media);
            top = new TextBlock { Foreground = Brushes.White, FontSize = 15, Margin = new Thickness(26, 20, 26, 0), VerticalAlignment = VerticalAlignment.Top, TextWrapping = TextWrapping.Wrap, FontFamily = T.Font };
            var topBg = new Border { Background = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Top, Child = top, Padding = new Thickness(0, 0, 0, 14) };
            Root.Children.Add(topBg);
            pos = new ProgressBar { Maximum = 1, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(26, 0, 26, 18), Height = 5 };
            Root.Children.Add(pos);
            HintText.Text = files.Count > 1
                ? "Space = pause / play    N / P = next / previous video    ← → = back / forward 10 s    H = hide    Esc = close"
                : "Space = pause / play    ← → = back / forward 10 s    H = hide    Esc = close";
            Hint.Margin = new Thickness(0, 0, 0, 40);
            AddHint();
            media.MediaOpened += (s, e) =>
            {
                var src = PresentationSource.FromVisual(this);
                double scale = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
                int sw = (int)Math.Round(ActualWidth * scale), sh = (int)Math.Round(ActualHeight * scale);
                int vw = media.NaturalVideoWidth, vh = media.NaturalVideoHeight;
                string label = vw >= 3800 ? "4K" : vw >= 2500 ? "1440p" : vw >= 1900 ? "1080p" : vw >= 1270 ? "720p" : "SD";
                double shown = vw > 0 ? Math.Min((double)sw / vw, (double)sh / vh) : 1;
                top.Text = ClipName() + "\nVideo " + vw + " × " + vh + " (" + label + ")   ·   screen " + sw + " × " + sh +
                           (shown < 0.99 ? "   ·   shown at " + (shown * 100).ToString("0") + "% size (scaled down to fit)" : shown > 1.01 ? "   ·   scaled up " + shown.ToString("0.0") + "×" : "   ·   shown pixel for pixel") +
                           (media.NaturalDuration.HasTimeSpan ? "   ·   length " + media.NaturalDuration.TimeSpan.ToString(@"m\:ss") : "");
            };
            media.MediaFailed += (s, e) =>
            {
                top.Text = ClipName() + "\nThis video can't be played: " + (e.ErrorException != null ? e.ErrorException.Message : "unknown error") +
                           "\nTip: MP4 files with H.264 video always work. HEVC (H.265) needs the free \"HEVC Video Extensions\" from the Microsoft Store." +
                           (files.Count > 1 ? "\nPress N for the next video." : "");
            };
            // at the end: the next video (after the last one, back to the first); a single video just repeats
            media.MediaEnded += (s, e) =>
            {
                if (files.Count > 1) Open(index + 1);
                else { media.Position = TimeSpan.Zero; media.Play(); }
            };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (s, e) =>
            {
                if (media.NaturalDuration.HasTimeSpan && media.NaturalDuration.TimeSpan.TotalSeconds > 0)
                    pos.Value = media.Position.TotalSeconds / media.NaturalDuration.TimeSpan.TotalSeconds;
            };
            Loaded += (s, e) => { Open(0); timer.Start(); };
            Closed += (s, e) => { timer.Stop(); media.Close(); };
            MouseLeftButtonDown += (s, e) => Toggle();
        }

        // "Video 2 of 5 · Green parrots (4K)": the file name without its number and extension
        string ClipName()
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(files[index]);
            var m = System.Text.RegularExpressions.Regex.Match(name, @"^\d+[\s._-]+(.+)$");
            if (m.Success) name = m.Groups[1].Value;
            return (files.Count > 1 ? "Video " + (index + 1) + " of " + files.Count + "   ·   " : "") + name;
        }

        void Open(int i)
        {
            index = ((i % files.Count) + files.Count) % files.Count;
            pos.Value = 0;
            top.Text = ClipName() + "\nOpening…";
            media.Source = new Uri(files[index]);
            media.Play();
            playing = true;
        }

        void Toggle()
        {
            if (playing) media.Pause(); else media.Play();
            playing = !playing;
        }

        protected override void OnKey(Key k)
        {
            if (k == Key.Space) Toggle();
            else if ((k == Key.N || k == Key.PageDown) && files.Count > 1) Open(index + 1);
            else if ((k == Key.P || k == Key.PageUp) && files.Count > 1) Open(index - 1);
            else if (k == Key.Right) media.Position += TimeSpan.FromSeconds(10);
            else if (k == Key.Left) media.Position = media.Position > TimeSpan.FromSeconds(10) ? media.Position - TimeSpan.FromSeconds(10) : TimeSpan.Zero;
        }
    }
}
