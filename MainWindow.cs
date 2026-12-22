// Main window: sidebar navigation, live CPU/RAM readout and the page area. Also the Overview page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PCVerdict
{
    class MainWindow : Window
    {
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        readonly Dictionary<string, RadioButton> navs = new Dictionary<string, RadioButton>();
        readonly Dictionary<string, Ellipse> dots = new Dictionary<string, Ellipse>();
        readonly Border host, guideSlot;
        readonly UIElement appLayer;
        readonly Grid overlay;
        readonly Border overlayDim;
        readonly Viewbox overlayHost;
        readonly BlurEffect blur = new BlurEffect { Radius = 0, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
        int dimDepth;
        Action popupCancel;
        IInputElement focusBeforePopup;
        Page current;
        public event Action<string> PageShown;
        readonly TextBlock cpuText, ramText;
        readonly ProgressBar cpuBar, ramBar;
        long lastIdle, lastKernel, lastUser;

        public OverviewPage Overview;
        public FullTestPage Full;
        public ReportPage Report;
        public BatteryPage Battery;
        public StoragePage Storage;
        public MemoryPage Memory;
        public CpuPage Cpu;
        public GpuPage Gpu;
        public DisplayPage Display;
        public KeyboardPage Keyboard;
        public MousePage Mouse;
        public AudioPage Audio;
        public CameraPage Camera;
        public ConnectivityPage Connectivity;
        public SecurityPage Security;

        public MainWindow()
        {
            App.Main = this;
            Title = App.Name;
            Width = 1320; Height = 860;
            MinWidth = 1040; MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var wa = SystemParameters.WorkArea;
            if (wa.Width < 1360 || wa.Height < 900) WindowState = WindowState.Maximized;
            Background = T.Bg;
            Foreground = T.Text;
            FontFamily = T.Font;
            UseLayoutRounding = true;
            SourceInitialized += (s, e) =>
            {
                Native.DarkTitleBar(this);
                var src = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                if (src != null) src.AddHook(CloseHook);
            };

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(244) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // ---- sidebar
            var side = new DockPanel();
            root.Children.Add(new Border { Background = T.Side, BorderBrush = T.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = side });

            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 20, 16, 16) };
            brand.Children.Add(Logo.Element(38));
            var bt = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            bt.Children.Add(new TextBlock { Text = App.Name, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = T.Text });
            bt.Children.Add(new TextBlock { Text = "Hardware check-up", FontSize = 11.5, Foreground = T.Muted });
            brand.Children.Add(bt);
            DockPanel.SetDock(brand, Dock.Top);
            side.Children.Add(brand);

            var bottom = new StackPanel { Margin = new Thickness(20, 10, 20, 18) };
            cpuText = new TextBlock { FontSize = 11.5, Foreground = T.Muted, FontFamily = T.Mono };
            cpuBar = new ProgressBar { Height = 5, Maximum = 100, Margin = new Thickness(0, 4, 0, 10) };
            ramText = new TextBlock { FontSize = 11.5, Foreground = T.Muted, FontFamily = T.Mono };
            ramBar = new ProgressBar { Height = 5, Maximum = 100, Margin = new Thickness(0, 4, 0, 12) };
            bottom.Children.Add(cpuText); bottom.Children.Add(cpuBar);
            bottom.Children.Add(ramText); bottom.Children.Add(ramBar);
            if (App.IsAdmin)
            {
                var b = new Badge(TestStatus.Pass);
                b.SetText("ADMINISTRATOR", T.Good);
                b.ToolTip = "Running with admin rights: disk wear, temperatures, TPM and BitLocker can be read.";
                bottom.Children.Add(b);
            }
            else
            {
                var admin = Ui.Btn("Restart as administrator", "BtnSmall");
                admin.Margin = new Thickness(0);
                admin.HorizontalAlignment = HorizontalAlignment.Stretch;
                admin.ToolTip = "Admin rights let the app read disk wear and temperature, run the disk surface scan, and check TPM and BitLocker.";
                admin.Click += (s, e) => RestartAsAdmin();
                bottom.Children.Add(admin);
            }
            DockPanel.SetDock(bottom, Dock.Bottom);
            side.Children.Add(bottom);

            var nav = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            side.Children.Add(new ScrollViewer { Content = nav, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            // page area, with a slot above it for the Full Test guide bar
            var main = new DockPanel();
            Grid.SetColumn(main, 1);
            guideSlot = new Border { Visibility = Visibility.Collapsed };
            DockPanel.SetDock(guideSlot, Dock.Top);
            main.Children.Add(guideSlot);
            host = new Border();
            main.Children.Add(host);
            root.Children.Add(main);

            // pop-up layer: covers the window, and blurs and dims the app behind a pop-up
            appLayer = root;
            overlay = new Grid { Visibility = Visibility.Collapsed };
            overlayDim = new Border { Background = Ui.Alpha(T.Bg, 150) };
            overlayDim.MouseLeftButtonDown += (s, e) => { if (popupCancel != null) popupCancel(); };
            overlay.Children.Add(overlayDim);
            // DownOnly: a pop-up taller than a small window shrinks to fit instead of being cut off
            overlayHost = new Viewbox
            {
                Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(24),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            overlay.Children.Add(overlayHost);
            KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetDirectionalNavigation(overlay, KeyboardNavigationMode.Cycle);
            PreviewKeyDown += (s, e) =>
            {
                if (popupCancel == null) return;
                if (e.Key == Key.Escape) { popupCancel(); e.Handled = true; }
                // keep the keyboard inside the pop-up: a key meant for a control behind it moves the focus into the pop-up instead
                else if (System.Windows.Input.Keyboard.FocusedElement != null && !overlay.IsKeyboardFocusWithin) { FocusPopup(); e.Handled = true; }
            };
            var shell = new Grid();
            shell.Children.Add(root);
            shell.Children.Add(overlay);
            Content = shell;

            // ---- pages
            Overview = new OverviewPage();
            Full = new FullTestPage();
            Report = new ReportPage();
            Battery = new BatteryPage();
            Storage = new StoragePage();
            Memory = new MemoryPage();
            Cpu = new CpuPage();
            Gpu = new GpuPage();
            Display = new DisplayPage();
            Keyboard = new KeyboardPage();
            Mouse = new MousePage();
            Audio = new AudioPage();
            Camera = new CameraPage();
            Connectivity = new ConnectivityPage();
            Security = new SecurityPage();

            Group(nav, "Start");
            NavItem(nav, Overview, Icons.Home, "Overview");
            NavItem(nav, Full, Icons.Checklist, "Full Test");
            NavItem(nav, Report, Icons.Report, "Report");
            Group(nav, "Hardware");
            NavItem(nav, Battery, Icons.Battery, "Battery");
            NavItem(nav, Storage, Icons.Storage, "Storage");
            NavItem(nav, Memory, Icons.Memory, "Memory");
            NavItem(nav, Cpu, Icons.Cpu, "Processor");
            NavItem(nav, Gpu, Icons.Gpu, "Graphics");
            Group(nav, "Screen & input");
            NavItem(nav, Display, Icons.Display, "Display");
            NavItem(nav, Keyboard, Icons.Keyboard, "Keyboard");
            NavItem(nav, Mouse, Icons.Mouse, "Touchpad & mouse");
            NavItem(nav, Audio, Icons.Audio, "Speakers & mic");
            NavItem(nav, Camera, Icons.Camera, "Camera");
            Group(nav, "System");
            NavItem(nav, Connectivity, Icons.Wifi, "Wi-Fi & ports");
            NavItem(nav, Security, Icons.Shield, "Windows & security");

            Results.Changed += t => UpdateDot(t.Page);

            Closing += (s, e) =>
            {
                foreach (var p in pages.Values)
                {
                    try { p.OnClosing(); } catch { }
                }
            };

            // command line: /auto ["report path"]  /page <name>  /shots "folder"
            var args = Environment.GetCommandLineArgs();
            string startPage = Arg(args, "/page");
            ShowPage(startPage ?? "overview");
            int ai = Array.FindIndex(args, a => a.Equals("/auto", StringComparison.OrdinalIgnoreCase));
            if (ai >= 0)
            {
                var path = ai + 1 < args.Length && !args[ai + 1].StartsWith("/") ? args[ai + 1]
                    : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Device-Report");
                ContentRendered += async (s, e) => { await Full.AutoRunAndSave(path); };
            }
            var shots = Arg(args, "/shots");
            if (shots != null) ContentRendered += async (s, e) => { await TakeShots(shots); };

            Native.GetSystemTimes(out lastIdle, out lastKernel, out lastUser);
            UpdateLive();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => UpdateLive();
            timer.Start();
        }

        static string Arg(string[] args, string name)
        {
            int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("/") ? args[i + 1] : null;
        }

        void Group(StackPanel nav, string title)
        {
            nav.Children.Add(new TextBlock { Text = title.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = T.Faint, Margin = new Thickness(24, nav.Children.Count == 0 ? 4 : 16, 0, 6) });
        }

        void NavItem(StackPanel nav, Page page, string icon, string text)
        {
            var rb = new RadioButton { Style = Ui.Style("Nav"), GroupName = "nav" };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ui.Icon(icon, T.Muted, 18);
            Ui.IconPath(ic).SetBinding(Shape.StrokeProperty, new Binding("Foreground") { Source = rb });
            g.Children.Add(ic);
            var tb = new TextBlock { Text = text, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(tb, 1);
            g.Children.Add(tb);
            var dot = new Ellipse { Width = 7, Height = 7, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            Grid.SetColumn(dot, 2);
            g.Children.Add(dot);
            rb.Content = g;
            rb.Checked += (s, e) => ShowPage(page.Key);
            nav.Children.Add(rb);
            pages[page.Key] = page;
            navs[page.Key] = rb;
            dots[page.Key] = dot;
        }

        public void ShowPage(string key)
        {
            Page p;
            if (key == null || !pages.TryGetValue(key, out p) || p == current) return;
            if (current != null) current.OnHidden();
            current = p;
            host.Child = p;
            if (navs[key].IsChecked != true) navs[key].IsChecked = true;
            p.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            p.OnShown();
            if (PageShown != null) PageShown(key);
        }

        public string CurrentPage { get { return current == null ? null : current.Key; } }

        // Shows (or with null hides) the Full Test guide bar above the page.
        public void SetGuide(UIElement bar)
        {
            guideSlot.Child = bar;
            guideSlot.Visibility = bar == null ? Visibility.Collapsed : Visibility.Visible;
        }

        // ---- pop-ups over the blurred app

        public bool PopupOpen { get { return overlayHost.Child != null; } }

        // Shows a pop-up in the middle of the window; the app behind it is blurred and dimmed and can't be used.
        // cancel runs on Esc or a click outside the pop-up (it should close the pop-up with ClosePopup).
        public void ShowPopup(FrameworkElement popup, Action cancel)
        {
            if (PopupOpen) ClosePopup();
            focusBeforePopup = System.Windows.Input.Keyboard.FocusedElement;
            popupCancel = cancel;
            overlayHost.Child = popup;
            Dim(true);
            var scale = new ScaleTransform(0.96, 0.96);
            var move = new TranslateTransform(0, 12);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(move);
            popup.RenderTransformOrigin = new Point(0.5, 0.5);
            popup.RenderTransform = tg;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var t = TimeSpan.FromMilliseconds(220);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, t) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, t) { EasingFunction = ease });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, t) { EasingFunction = ease });
            popup.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            Dispatcher.BeginInvoke(new Action(FocusPopup), DispatcherPriority.Input);
        }

        public bool IsPopup(FrameworkElement popup) { return popup != null && overlayHost.Child == popup; }

        // Closes the open pop-up as if the user pressed Esc, so the code that opened it hears back.
        public void CancelPopup()
        {
            if (popupCancel != null) popupCancel();
            if (PopupOpen) ClosePopup();
        }

        // ---- asking before the app closes

        const int WM_SYSCOMMAND = 0x0112, SC_CLOSE = 0xF060;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool IsWindowEnabled(IntPtr hwnd);

        // The title bar's X, Alt+F4 and the taskbar's "Close window" come here as SC_CLOSE: ask first (ExitPrompt).
        // Closing from code (the Exit button, "Restart as administrator", the setup closing the app before an update)
        // doesn't come this way, so it doesn't ask.
        IntPtr CloseHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFF0) == SC_CLOSE)
            {
                handled = true;
                // while a dialog or a full-screen test is open this window is disabled: that one has to close first
                if (IsWindowEnabled(hwnd)) Dispatcher.BeginInvoke(new Action(AskExit));
            }
            return IntPtr.Zero;
        }

        void AskExit()
        {
            if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
            Activate();
            ExitPrompt.Show(Close);
        }

        public void ClosePopup()
        {
            if (!PopupOpen) return;
            overlayHost.Child = null;
            popupCancel = null;
            Dim(false);
            var f = focusBeforePopup as UIElement;
            focusBeforePopup = null;
            if (f != null && f.IsVisible && f.Focusable) f.Focus();
        }

        // Puts the keyboard focus on the pop-up's first control (or the one marked with Tag "focus").
        void FocusPopup()
        {
            var popup = overlayHost.Child as FrameworkElement;
            if (popup == null || overlay.IsKeyboardFocusWithin) return;
            var first = FindFocus(popup);
            if (first != null) first.Focus();
            else popup.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }

        static UIElement FindFocus(DependencyObject d)
        {
            var fe = d as FrameworkElement;
            if (fe != null && "focus".Equals(fe.Tag) && fe.Focusable) return fe;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var r = FindFocus(VisualTreeHelper.GetChild(d, i));
                if (r != null) return r;
            }
            return null;
        }

        // Blurs and dims the app (counted, so a dialog over a pop-up keeps the blur until both are closed).
        // Used by ShowPopup and by the app's dialog windows.
        public void Dim(bool on)
        {
            int before = dimDepth;
            dimDepth = Math.Max(0, dimDepth + (on ? 1 : -1));
            if (on)
            {
                if (before > 0) return; // already blurred
                fading = false;
                overlay.Visibility = Visibility.Visible;
                appLayer.Effect = blur;
                blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(14, TimeSpan.FromMilliseconds(200)));
                overlay.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
            }
            else if (before > 0 && dimDepth == 0)
            {
                fading = true;
                var t = TimeSpan.FromMilliseconds(150);
                blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0, t));
                var fade = new DoubleAnimation(0, t);
                fade.Completed += (s, e) =>
                {
                    if (!fading) return; // blurred again meanwhile
                    fading = false;
                    overlay.Visibility = Visibility.Collapsed;
                    appLayer.Effect = null; // no effect left on the app: its text is sharp again
                };
                overlay.BeginAnimation(OpacityProperty, fade);
            }
        }

        bool fading;

        void UpdateDot(string page)
        {
            Ellipse dot;
            if (page == null || !dots.TryGetValue(page, out dot)) return;
            var items = Results.Items.Where(i => i.Page == page && i.Status != TestStatus.NotRun && i.Status != TestStatus.Running && i.Status != TestStatus.Skipped).ToList();
            if (items.Count == 0) { dot.Visibility = Visibility.Collapsed; return; }
            dot.Visibility = Visibility.Visible;
            dot.Fill = items.Any(i => i.Status == TestStatus.Fail) ? T.Bad : items.Any(i => i.Status == TestStatus.Warn) ? T.Warn : T.Good;
        }

        void RestartAsAdmin()
        {
            try
            {
                Process.Start(new ProcessStartInfo(App.ExePath) { Verb = "runas", UseShellExecute = true });
                Application.Current.Shutdown();
            }
            catch { /* the user said no to the admin prompt */ }
        }

        void UpdateLive()
        {
            long idle, kernel, user;
            double cpu = 0;
            if (Native.GetSystemTimes(out idle, out kernel, out user))
            {
                long dIdle = idle - lastIdle, dTotal = (kernel - lastKernel) + (user - lastUser);
                if (dTotal > 0) cpu = Math.Max(0, Math.Min(100, 100.0 * (dTotal - dIdle) / dTotal));
                lastIdle = idle; lastKernel = kernel; lastUser = user;
            }
            cpuText.Text = "CPU  " + cpu.ToString("0").PadLeft(3) + "%";
            cpuBar.Value = cpu;
            var m = Native.Memory();
            ramText.Text = "RAM  " + SysInfo.Size(m.ullTotalPhys - m.ullAvailPhys) + " / " + SysInfo.Size(m.ullTotalPhys);
            ramBar.Value = m.dwMemoryLoad;
        }

        // Saves a picture of every page (used to check the layout): /shots "folder"
        async Task TakeShots(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var key in pages.Keys.ToList())
            {
                if (key == "camera" || key == "keyboard") continue;
                ShowPage(key);
                await Task.Delay(key == "overview" || key == "report" ? 6000 : 3500);
                SaveShot(System.IO.Path.Combine(folder, key + ".png"));
            }
            Close();
        }

        public void SaveShot(string path)
        {
            var el = (FrameworkElement)Content;
            var src = PresentationSource.FromVisual(this);
            double scale = src != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            var rtb = new RenderTargetBitmap((int)(el.ActualWidth * scale), (int)(el.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen()) dc.DrawRectangle(T.Bg, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
            rtb.Render(bg);
            rtb.Render(el);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
        }
    }

    // ---------------------------------------------------------- Overview page

    class OverviewPage : Page
    {
        readonly TextBlock heroTitle, heroSub;
        readonly CardGrid tiles, details;
        List<Section> sections = new List<Section>();
        Task loading;

        public OverviewPage() : base("overview", "Overview", "Your PC at a glance. All details can be copied or saved.")
        {
            var refresh = Action("Refresh");
            refresh.Click += async (s, e) => { await Load(); };
            var copy = Action("Copy all");
            copy.Click += (s, e) => { try { Clipboard.SetText(SysInfo.Report(sections)); } catch { } };
            var save = Action("Save as text…");
            save.Click += (s, e) => SaveText();

            var heroBg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            heroBg.GradientStops.Add(new GradientStop(Color.FromRgb(0x31, 0x2E, 0x81), 0));
            heroBg.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x1B, 0x4B), 0.55));
            heroBg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0E, 0x4F, 0x66), 1));
            heroBg.Freeze();
            var hero = new DockPanel();
            var heroBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var start = Ui.Primary("▶  Start full test");
            start.Margin = new Thickness(8, 0, 0, 0);
            start.Click += (s, e) => App.Main.ShowPage("fulltest");
            var rep = Ui.Btn("View report");
            rep.Margin = new Thickness(8, 0, 0, 0);
            rep.Click += (s, e) => App.Main.ShowPage("report");
            heroBtns.Children.Add(start);
            heroBtns.Children.Add(rep);
            DockPanel.SetDock(heroBtns, Dock.Right);
            hero.Children.Add(heroBtns);
            var heroIcon = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(18), Background = Ui.Alpha(T.Accent, 60), Child = Ui.Icon(Icons.Laptop, Brushes.White, 34), Margin = new Thickness(0, 0, 18, 0) };
            DockPanel.SetDock(heroIcon, Dock.Left);
            hero.Children.Add(heroIcon);
            var ht = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            heroTitle = new TextBlock { Text = "This PC", FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
            heroSub = new TextBlock { Text = "Reading hardware info…", FontSize = 13, Foreground = Ui.B("#C7D2FE"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            ht.Children.Add(heroTitle);
            ht.Children.Add(heroSub);
            hero.Children.Add(ht);
            Body.Children.Add(new Border { Background = heroBg, CornerRadius = new CornerRadius(16), Padding = new Thickness(26, 22, 26, 22), Margin = new Thickness(8), Child = hero });

            tiles = new CardGrid { MinColumnWidth = 250, MaxColumns = 4 };
            Body.Children.Add(tiles);
            Body.Children.Add(Ui.Label("All details"));
            details = new CardGrid { MinColumnWidth = 430, MaxColumns = 3 };
            Body.Children.Add(details);
        }

        public override void OnShown()
        {
            if (loading == null) Load();
        }

        public Task EnsureLoaded()
        {
            return loading ?? Load();
        }

        public Task Load()
        {
            loading = LoadCore();
            return loading;
        }

        async Task LoadCore()
        {
            heroSub.Text = "Reading hardware info…";
            details.Children.Clear();
            tiles.Children.Clear();
            try { sections = await Task.Run(() => SysInfo.Collect()); }
            catch (Exception ex)
            {
                App.Log(ex);
                heroSub.Text = "Couldn't read the hardware info: " + ex.Message;
                sections = new List<Section>();
                return;
            }
            heroTitle.Text = Facts.Model(sections);
            var sub = new List<string>();
            var serial = Facts.Serial(sections);
            if (serial != "") sub.Add("Serial " + serial);
            sub.Add(Facts.Windows(sections));
            heroSub.Text = string.Join("   ·   ", sub.Where(x => x != ""));

            Tile(Icons.Cpu, T.Accent, "Processor", Facts.CpuName(sections), Facts.CpuSub(sections), "cpu");
            Tile(Icons.Memory, T.Accent2, "Memory", Facts.Ram(sections), Facts.RamSub(sections), "memory");
            Tile(Icons.Gpu, Ui.B("#A78BFA"), "Graphics", Facts.GpuName(sections), Facts.GpuSub(sections), "gpu");
            Tile(Icons.Storage, Ui.B("#F472B6"), "Storage", Facts.Disk(sections), Facts.DiskSub(sections), "storage");
            Tile(Icons.Display, Ui.B("#60A5FA"), "Display", Facts.Screen(sections), Facts.ScreenSub(sections), "display");
            Tile(Icons.Battery, T.Good, "Battery", Facts.Battery(sections), Facts.BatterySub(sections), "battery");
            Tile(Icons.Windows, Ui.B("#38BDF8"), "Windows", Facts.WindowsName(sections), Facts.WindowsSub(sections), "security");
            Tile(Icons.Wifi, T.Warn, "Wireless", Facts.Wifi(sections), Facts.WifiSub(sections), "connectivity");

            foreach (var s in sections)
                if (s.Items.Count > 0) details.Children.Add(Ui.Card(s.Title, Ui.KV(s.Items, 150), double.NaN, SectionIcon(s.Title)));
        }

        void Tile(string icon, SolidColorBrush color, string label, string value, string sub, string page)
        {
            if (string.IsNullOrEmpty(value)) value = "—";
            var sp = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var it = Ui.IconTile(icon, color, 36);
            DockPanel.SetDock(it, Dock.Left);
            head.Children.Add(it);
            head.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = T.Faint, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) });
            sp.Children.Add(head);
            sp.Children.Add(new TextBlock { Text = value, FontSize = 15.5, FontWeight = FontWeights.SemiBold, Foreground = T.Text, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(sub)) sp.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var card = Ui.Card(null, sp);
            card.Cursor = System.Windows.Input.Cursors.Hand;
            card.ToolTip = "Open " + label;
            card.MouseLeftButtonUp += (s, e) => App.Main.ShowPage(page);
            tiles.Children.Add(card);
        }

        static string SectionIcon(string title)
        {
            if (title.StartsWith("System")) return Icons.Laptop;
            if (title.StartsWith("Operating")) return Icons.Windows;
            if (title.StartsWith("Processor")) return Icons.Cpu;
            if (title.StartsWith("Memory")) return Icons.Memory;
            if (title.StartsWith("Graphics")) return Icons.Gpu;
            if (title.StartsWith("Display")) return Icons.Display;
            if (title.StartsWith("Storage")) return Icons.Storage;
            if (title.StartsWith("Battery")) return Icons.Battery;
            if (title.StartsWith("Network")) return Icons.Wifi;
            return Icons.Checklist;
        }

        void SaveText()
        {
            var dlg = new SaveFileDialog
            {
                FileName = "PC-Verdict-" + App.SafeFileName(Facts.Model(sections)) + ".txt",
                Filter = "Text file (*.txt)|*.txt"
            };
            if (dlg.ShowDialog(App.Main) != true) return;
            try { File.WriteAllText(dlg.FileName, SysInfo.Report(sections), Encoding.UTF8); }
            catch (Exception ex) { Ui.Message("Could not save", ex.Message); }
        }
    }
}
