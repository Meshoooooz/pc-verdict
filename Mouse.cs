// Touchpad & mouse page: button / wheel / sideways-scroll detection, "chatter" (worn switch) detection and a drawing pad.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCVerdict
{
    class MousePage : Page
    {
        class Tile
        {
            public Border View;
            public TextBlock Title, Count;
            public int N;
            public string Name;
        }

        readonly Dictionary<string, Tile> tiles = new Dictionary<string, Tile>();
        readonly Dictionary<MouseButton, DateTime> lastUp = new Dictionary<MouseButton, DateTime>();
        readonly Border pad;
        readonly Canvas ink;
        readonly TextBlock posText, chatterText, devicesText, padHint;
        Polyline line;
        int chatter;
        Point lastPoint;
        HwndSource source;
        bool devicesLoaded;

        static readonly SolidColorBrush TileBg = Ui.B("#1A2440");

        public MousePage() : base("mouse", "Touchpad & mouse", "Click every button, scroll both ways and draw. Each action lights up when it's detected.")
        {
            var clear = Action("Clear drawing");
            clear.Click += (s, e) => ink.Children.Clear();
            var reset = Action("Reset");
            reset.Click += (s, e) => Reset();

            var root = new Grid { Margin = new Thickness(24, 0, 24, 20) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var wrap = new WrapPanel { Margin = new Thickness(4, 0, 0, 6) };
            foreach (var n in new[] { "Left", "Right", "Middle", "Double-click", "Scroll up", "Scroll down", "Scroll left", "Scroll right", "Back", "Forward" })
                wrap.Children.Add(MakeTile(n));
            root.Children.Add(wrap);

            ink = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
            var padGrid = new Grid();
            padHint = new TextBlock
            {
                Text = "Click, double-click, scroll and draw here\nLines should be smooth, without gaps or jumps",
                Foreground = T.Faint, FontSize = 15, TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
            };
            padGrid.Children.Add(padHint);
            padGrid.Children.Add(ink);
            pad = new Border
            {
                Background = Ui.B("#0F1730"),
                BorderBrush = T.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(8, 4, 8, 8),
                Child = padGrid,
                Cursor = Cursors.Cross,
                ClipToBounds = true,
                MinHeight = 220
            };
            pad.MouseDown += OnDown;
            pad.MouseUp += OnUp;
            pad.MouseWheel += OnWheel;
            pad.MouseMove += OnMove;
            Grid.SetRow(pad, 1);
            root.Children.Add(pad);

            var bottom = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
            var info = new WrapPanel();
            chatterText = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 24, 4), VerticalAlignment = VerticalAlignment.Center };
            posText = new TextBlock { FontSize = 12, Foreground = T.Muted, Margin = new Thickness(0, 0, 24, 4), VerticalAlignment = VerticalAlignment.Center, FontFamily = T.Mono };
            devicesText = new TextBlock { FontSize = 12, Foreground = T.Muted, Margin = new Thickness(0, 0, 0, 4), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            info.Children.Add(chatterText);
            info.Children.Add(posText);
            info.Children.Add(devicesText);
            bottom.Children.Add(info);
            bottom.Children.Add(Ui.Muted("On a touchpad: tap and click both bottom corners, scroll with two fingers up/down and sideways, and drag across the whole pad. " +
                                         "A single click that counts twice (\"chatter\") means a worn button."));
            var verdict = new VerdictBar("mouse", "Did the touchpad / mouse work everywhere?", () => Summary());
            verdict.Margin = new Thickness(0, 4, 0, 0);
            bottom.Children.Add(verdict);
            Grid.SetRow(bottom, 2);
            root.Children.Add(bottom);
            SetContent(root);
            UpdateChatter();
        }

        UIElement MakeTile(string name)
        {
            var t = new Tile { Name = name };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            t.Title = new TextBlock { Text = name, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = T.Muted, HorizontalAlignment = HorizontalAlignment.Center };
            t.Count = new TextBlock { Text = "0", FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = T.Text, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(t.Title);
            sp.Children.Add(t.Count);
            t.View = new Border
            {
                Width = 108, Height = 66, Margin = new Thickness(4, 4, 6, 4),
                CornerRadius = new CornerRadius(12), Background = TileBg, BorderBrush = T.Line, BorderThickness = new Thickness(1),
                Child = sp
            };
            tiles[name] = t;
            return t.View;
        }

        void Hit(string name, bool held = false, bool count = true)
        {
            var t = tiles[name];
            if (count && !held) { t.N++; t.Count.Text = t.N.ToString(); }
            t.View.Background = held ? T.Accent : Ui.Alpha(T.Good, 60);
            t.View.BorderBrush = held ? T.Accent : T.Good;
            t.Title.Foreground = Brushes.White;
            CheckAuto();
        }

        static string ButtonName(MouseButton b)
        {
            switch (b)
            {
                case MouseButton.Left: return "Left";
                case MouseButton.Right: return "Right";
                case MouseButton.Middle: return "Middle";
                case MouseButton.XButton1: return "Back";
                default: return "Forward";
            }
        }

        public override void OnShown()
        {
            if (source == null && App.Main != null)
            {
                source = HwndSource.FromHwnd(new WindowInteropHelper(App.Main).Handle);
                if (source != null) source.AddHook(WndProc);
            }
            if (!devicesLoaded) LoadDevices();
        }

        public override void OnHidden()
        {
            if (source != null) { source.RemoveHook(WndProc); source = null; }
        }

        // Sideways scrolling (tilt wheel / two-finger swipe) only arrives as WM_MOUSEHWHEEL.
        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x020E)
            {
                int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                if (delta != 0) Hit(delta > 0 ? "Scroll right" : "Scroll left");
            }
            return IntPtr.Zero;
        }

        async void LoadDevices()
        {
            devicesLoaded = true;
            var list = await Task.Run(() => SysInfo.Query("Win32_PointingDevice")
                .Select(o => SysInfo.S(o, "Name") + ((int)SysInfo.N(o, "ConfigManagerErrorCode") != 0 ? " (device problem!)" : ""))
                .Where(n => n.Trim() != "").Distinct().ToList());
            bool ptp = false;
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad"))
                    ptp = k != null;
            }
            catch { }
            devicesText.Text = (list.Count > 0 ? "Devices: " + string.Join(", ", list) : "No pointing devices listed by Windows") +
                               (ptp ? "  ·  Precision touchpad" : "");
        }

        void OnDown(object sender, MouseButtonEventArgs e)
        {
            DateTime up;
            if (lastUp.TryGetValue(e.ChangedButton, out up) && (DateTime.Now - up).TotalMilliseconds < 45)
            {
                chatter++;
                UpdateChatter();
            }
            Hit(ButtonName(e.ChangedButton), true);
            if (e.ChangedButton == MouseButton.Left)
            {
                if (e.ClickCount == 2)
                {
                    var d = tiles["Double-click"];
                    d.N++;
                    d.Count.Text = d.N.ToString();
                    Hit("Double-click", false, false);
                }
                padHint.Visibility = Visibility.Collapsed;
                pad.CaptureMouse();
                line = new Polyline { Stroke = T.Accent2, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                lastPoint = e.GetPosition(ink);
                line.Points.Add(lastPoint);
                ink.Children.Add(line);
            }
            e.Handled = true;
        }

        void OnUp(object sender, MouseButtonEventArgs e)
        {
            lastUp[e.ChangedButton] = DateTime.Now;
            Hit(ButtonName(e.ChangedButton));
            if (e.ChangedButton == MouseButton.Left)
            {
                pad.ReleaseMouseCapture();
                line = null;
            }
            e.Handled = true;
        }

        void OnWheel(object sender, MouseWheelEventArgs e)
        {
            Hit(e.Delta > 0 ? "Scroll up" : "Scroll down");
            e.Handled = true;
        }

        void OnMove(object sender, MouseEventArgs e)
        {
            var p = e.GetPosition(ink);
            posText.Text = "x " + p.X.ToString("0").PadLeft(4) + "   y " + p.Y.ToString("0").PadLeft(4);
            if (line != null && e.LeftButton == MouseButtonState.Pressed)
            {
                lastPoint = p;
                line.Points.Add(p);
            }
        }

        void UpdateChatter()
        {
            if (chatter == 0)
            {
                chatterText.Text = "✓ No double-registered clicks";
                chatterText.Foreground = T.Good;
            }
            else
            {
                chatterText.Text = "⚠ " + chatter + " click(s) registered twice: a button may be worn";
                chatterText.Foreground = T.Bad;
            }
        }

        // When the basics were all seen, record a pass automatically (the user can still change it).
        void CheckAuto()
        {
            bool basics = tiles["Left"].N > 0 && tiles["Right"].N > 0 && tiles["Scroll up"].N > 0 && tiles["Scroll down"].N > 0;
            if (basics && Results.Get("mouse").Status == TestStatus.NotRun)
                Results.Set("mouse", chatter == 0 ? TestStatus.Pass : TestStatus.Warn, Summary());
        }

        string Summary()
        {
            var worked = tiles.Values.Where(t => t.N > 0).Select(t => t.Name).ToList();
            var s = "Detected: " + (worked.Count == 0 ? "nothing" : string.Join(", ", worked));
            if (chatter > 0) s += " · " + chatter + " clicks registered twice";
            return s;
        }

        void Reset()
        {
            foreach (var t in tiles.Values)
            {
                t.N = 0;
                t.Count.Text = "0";
                t.View.Background = TileBg;
                t.View.BorderBrush = T.Line;
                t.Title.Foreground = T.Muted;
            }
            chatter = 0;
            lastUp.Clear();
            ink.Children.Clear();
            padHint.Visibility = Visibility.Visible;
            UpdateChatter();
        }
    }
}
