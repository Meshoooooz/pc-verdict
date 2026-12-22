// Graphics page: graphics card details, 3D stress test and benchmark.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace PCVerdict
{
    class GpuPage : Page
    {
        const double WarmupSeconds = 3;
        static readonly int[][] Levels = { new[] { 3, 24 }, new[] { 5, 40 }, new[] { 7, 56 }, new[] { 9, 72 } };
        static readonly string[] LevelNames = { "Light", "Medium", "Heavy", "Extreme" };

        readonly Viewport3D vp;
        readonly PerspectiveCamera cam;
        readonly Model3DGroup objects;
        readonly AxisAngleRotation3D groupRot;
        readonly List<AxisAngleRotation3D> rots = new List<AxisAngleRotation3D>();
        readonly List<double> speeds = new List<double>();
        readonly Material[] materials;

        readonly Segmented levelSeg;
        readonly Button startBtn, benchBtn;
        readonly TextBlock fpsBig, fpsSub, sceneInfo, resultText, statusText;
        readonly StackPanel gpuList;
        readonly ProgressBar progress;
        int level = 1;
        bool loaded;

        bool running, benchmarking;
        double benchSeconds = 20;
        TaskCompletionSource<double> benchDone;
        readonly Stopwatch clock = new Stopwatch();
        TimeSpan lastRenderTime;
        double lastFrameT, lastFpsT;
        int frameCount;
        long triangles;
        readonly List<double> samples = new List<double>();

        public static int RenderTier { get { return RenderCapability.Tier >> 16; } }

        public GpuPage() : base("gpu", "Graphics", "Graphics card details and a 3D test that loads the GPU.")
        {
            materials = MakeMaterials();
            var settings = Action("Graphics settings");
            settings.ToolTip = "Windows Settings › Display › Graphics: choose which GPU an app uses.";
            settings.Click += (s, e) => App.Open("ms-settings:display-advancedgraphics");

            var root = new Grid { Margin = new Thickness(24, 0, 24, 24) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var side = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            gpuList = new StackPanel();
            gpuList.Children.Add(Ui.Muted("Reading…"));
            side.Children.Add(Ui.Card("Graphics cards", gpuList, double.NaN, Icons.Gpu, Ui.B("#A78BFA")));

            var t = new StackPanel();
            int tier = RenderTier;
            var tierBadge = new Badge(tier == 2 ? TestStatus.Pass : TestStatus.Fail);
            tierBadge.SetText(tier == 2 ? "GPU ACCELERATION ON" : tier == 1 ? "PARTIAL ACCELERATION" : "NO GPU ACCELERATION", tier == 2 ? T.Good : T.Bad);
            tierBadge.Margin = new Thickness(0, 0, 0, 12);
            t.Children.Add(tierBadge);
            t.Children.Add(new TextBlock { Text = "LOAD", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = T.Faint, Margin = new Thickness(0, 0, 0, 6) });
            levelSeg = new Segmented(LevelNames);
            levelSeg.Selected = 1;
            levelSeg.Changed += i => { level = i; if (vp != null) BuildScene(i); };
            t.Children.Add(levelSeg);
            sceneInfo = Ui.Muted("");
            t.Children.Add(sceneInfo);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            startBtn = Ui.Primary("▶  Stress test");
            startBtn.Click += (s, e) => { if (running) Stop(); else Start(false); };
            benchBtn = Ui.Btn("20-second benchmark");
            benchBtn.Click += (s, e) => { if (running) Stop(); benchSeconds = 20; Start(true); };
            row.Children.Add(startBtn);
            row.Children.Add(benchBtn);
            t.Children.Add(row);
            progress = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 2, 0, 10), Visibility = Visibility.Collapsed };
            t.Children.Add(progress);
            statusText = Ui.Muted("");
            t.Children.Add(statusText);
            resultText = Ui.Text("", 14, T.Text);
            t.Children.Add(resultText);
            side.Children.Add(Ui.Card("3D test", t, double.NaN, Icons.Play, T.Accent));

            side.Children.Add(Ui.Card("Tips", Ui.Muted(
                "FPS can't go above the screen's refresh rate, so use Heavy or Extreme to compare PCs. Flickering, strange colors, " +
                "freezes or crashes during the stress test point to a GPU or driver problem. On laptops with two GPUs Windows may run " +
                "this test on the built-in one; set this app to \"High performance\" in Graphics settings to test the dedicated GPU."), double.NaN, Icons.Warn, T.Warn));

            var view = new Border { Background = Ui.B("#070B16"), CornerRadius = new CornerRadius(14), BorderBrush = T.Line, BorderThickness = new Thickness(1), Margin = new Thickness(8), ClipToBounds = true };
            Grid.SetColumn(view, 1);
            var grid = new Grid();
            vp = new Viewport3D();
            cam = new PerspectiveCamera(new Point3D(0, 0, 10), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 45);
            vp.Camera = cam;
            var all = new Model3DGroup();
            all.Children.Add(new AmbientLight(Color.FromRgb(35, 35, 45)));
            all.Children.Add(new DirectionalLight(Color.FromRgb(230, 230, 230), new Vector3D(-1, -1, -2)));
            all.Children.Add(new PointLight(Color.FromRgb(255, 120, 70), new Point3D(7, 5, 7)));
            all.Children.Add(new PointLight(Color.FromRgb(70, 150, 255), new Point3D(-7, -4, 7)));
            objects = new Model3DGroup();
            groupRot = new AxisAngleRotation3D(new Vector3D(0.2, 1, 0.1), 0);
            objects.Transform = new RotateTransform3D(groupRot);
            all.Children.Add(objects);
            vp.Children.Add(new ModelVisual3D { Content = all });
            grid.Children.Add(vp);
            var overlay = new StackPanel();
            fpsBig = new TextBlock { Text = "Ready", Foreground = Brushes.White, FontSize = 34, FontWeight = FontWeights.SemiBold, FontFamily = T.Display };
            fpsSub = new TextBlock { Text = "Press Stress test or Benchmark", Foreground = T.Muted, FontSize = 12.5 };
            overlay.Children.Add(fpsBig);
            overlay.Children.Add(fpsSub);
            // a see-through panel keeps the numbers readable over the moving 3D scene
            grid.Children.Add(new Border
            {
                Child = overlay, Background = Ui.B("#C0070B16"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 8, 18, 12),
                Margin = new Thickness(14), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false
            });
            view.Child = grid;
            root.Children.Add(view);
            SetContent(root);

            BuildScene(1);
        }

        public override void OnShown()
        {
            if (loaded) return;
            loaded = true;
            LoadGpus();
        }

        public override void OnHidden()
        {
            if (running && benchDone == null) Stop();
        }

        public override void OnClosing() { Stop(); }

        class GpuInfo { public string Name, Memory, Driver, Problem; }

        async void LoadGpus()
        {
            var gpus = await Task.Run(() =>
            {
                var vram = SysInfo.GpuMemoryFromRegistry();
                return SysInfo.Query("Win32_VideoController").Select(g =>
                {
                    var name = SysInfo.S(g, "Name");
                    ulong v;
                    double mem = vram.TryGetValue(name, out v) ? v : SysInfo.N(g, "AdapterRAM");
                    int err = (int)SysInfo.N(g, "ConfigManagerErrorCode");
                    var date = SysInfo.CimDate(SysInfo.S(g, "DriverDate"));
                    return new GpuInfo
                    {
                        Name = name,
                        Memory = mem > 0 ? SysInfo.Size(mem) : "",
                        Driver = SysInfo.S(g, "DriverVersion") + (date != "" ? " (" + date + ")" : ""),
                        Problem = err == 0 ? null : err == 22 ? "Disabled in Device Manager" : "Device problem (code " + err + ")"
                    };
                }).ToList();
            });
            gpuList.Children.Clear();
            foreach (var g in gpus)
            {
                var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
                bool ok = g.Problem == null;
                var head = new DockPanel();
                var b = new Badge(ok ? TestStatus.Pass : TestStatus.Fail);
                b.SetText(ok ? "WORKING" : "PROBLEM", ok ? T.Good : T.Bad);
                DockPanel.SetDock(b, Dock.Right);
                head.Children.Add(b);
                head.Children.Add(new TextBlock { Text = g.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = T.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) });
                sp.Children.Add(head);
                var parts = new List<string>();
                if (g.Memory != "") parts.Add(g.Memory + " video memory");
                if (g.Driver.Trim() != "") parts.Add("driver " + g.Driver);
                if (!ok) parts.Add(g.Problem);
                sp.Children.Add(new TextBlock { Text = string.Join("  ·  ", parts), FontSize = 12, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
                gpuList.Children.Add(sp);
            }
            if (gpus.Count == 0) gpuList.Children.Add(Ui.Muted("No graphics card found."));
        }

        static string FormatTris(long t)
        {
            return t >= 1000000 ? (t / 1e6).ToString("0.0") + "M triangles" : (t / 1e3).ToString("0") + "K triangles";
        }

        static Material[] MakeMaterials()
        {
            string[][] pairs =
            {
                new[] { "#EF4444", "#F59E0B" }, new[] { "#3B82F6", "#06B6D4" }, new[] { "#10B981", "#84CC16" },
                new[] { "#8B5CF6", "#EC4899" }, new[] { "#F97316", "#FACC15" }, new[] { "#14B8A6", "#6366F1" }
            };
            var mats = new Material[pairs.Length];
            for (int i = 0; i < pairs.Length; i++)
            {
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), SpreadMethod = GradientSpreadMethod.Reflect };
                brush.GradientStops.Add(new GradientStop(Ui.B(pairs[i][0]).Color, 0));
                brush.GradientStops.Add(new GradientStop(Ui.B(pairs[i][1]).Color, 0.125));
                brush.Freeze();
                var g = new MaterialGroup();
                g.Children.Add(new DiffuseMaterial(brush));
                g.Children.Add(new SpecularMaterial(Brushes.White, 40));
                g.Freeze();
                mats[i] = g;
            }
            return mats;
        }

        static MeshGeometry3D Sphere(int slices, int stacks)
        {
            var pos = new Point3DCollection();
            var nor = new Vector3DCollection();
            var tex = new PointCollection();
            var idx = new Int32Collection();
            const double R = 0.4;
            for (int i = 0; i <= stacks; i++)
            {
                double phi = Math.PI * i / stacks, y = Math.Cos(phi), r = Math.Sin(phi);
                for (int j = 0; j <= slices; j++)
                {
                    double th = 2 * Math.PI * j / slices, x = r * Math.Cos(th), z = r * Math.Sin(th);
                    pos.Add(new Point3D(x * R, y * R, z * R));
                    nor.Add(new Vector3D(x, y, z));
                    tex.Add(new Point((double)j / slices, (double)i / stacks));
                }
            }
            int w = slices + 1;
            for (int i = 0; i < stacks; i++)
                for (int j = 0; j < slices; j++)
                {
                    int a = i * w + j, b = a + w;
                    idx.Add(a); idx.Add(a + 1); idx.Add(b);
                    idx.Add(a + 1); idx.Add(b + 1); idx.Add(b);
                }
            var m = new MeshGeometry3D { Positions = pos, Normals = nor, TextureCoordinates = tex, TriangleIndices = idx };
            m.Freeze();
            return m;
        }

        void BuildScene(int lvl)
        {
            if (lvl < 0) return;
            int n = Levels[lvl][0], seg = Levels[lvl][1];
            var mesh = Sphere(seg, seg / 2);
            objects.Children.Clear();
            rots.Clear(); speeds.Clear();
            var rnd = new Random(42);
            double off = (n - 1) / 2.0;
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                    for (int z = 0; z < n; z++)
                    {
                        var axis = new Vector3D(rnd.NextDouble() - 0.5, rnd.NextDouble() - 0.5, rnd.NextDouble() - 0.5);
                        if (axis.Length < 0.05) axis = new Vector3D(0, 1, 0);
                        var rot = new AxisAngleRotation3D(axis, rnd.Next(360));
                        var tg = new Transform3DGroup();
                        tg.Children.Add(new RotateTransform3D(rot));
                        tg.Children.Add(new TranslateTransform3D(x - off, y - off, z - off));
                        objects.Children.Add(new GeometryModel3D(mesh, materials[(x + y * 2 + z * 3) % materials.Length]) { Transform = tg });
                        rots.Add(rot);
                        speeds.Add(60 + rnd.NextDouble() * 120);
                    }
            cam.Position = new Point3D(0, 0, n * 1.9 + 1.5);
            triangles = (long)n * n * n * seg * seg;
            sceneInfo.Text = (n * n * n) + " spheres  ·  " + FormatTris(triangles) + " per frame  ·  4 lights";
        }

        void Start(bool bench)
        {
            running = true;
            benchmarking = bench;
            levelSeg.IsEnabled = false;
            startBtn.Content = "■  Stop";
            benchBtn.IsEnabled = false;
            resultText.Text = "";
            samples.Clear();
            clock.Restart();
            lastFrameT = lastFpsT = 0;
            frameCount = 0;
            progress.Value = 0;
            progress.Visibility = bench ? Visibility.Visible : Visibility.Collapsed;
            statusText.Text = bench ? "Benchmark running. Don't use the PC until it finishes…" : "Stress test running. Press Stop when done.";
            fpsBig.Text = "…";
            fpsSub.Text = LevelNames[level] + " load";
            CompositionTarget.Rendering += OnRendering;
        }

        public void Stop()
        {
            if (!running) return;
            CompositionTarget.Rendering -= OnRendering;
            running = false;
            levelSeg.IsEnabled = true;
            startBtn.Content = "▶  Stress test";
            benchBtn.IsEnabled = true;
            progress.Visibility = Visibility.Collapsed;
            if (benchmarking)
            {
                statusText.Text = "Benchmark stopped.";
                if (benchDone != null) { var t = benchDone; benchDone = null; t.TrySetResult(-1); }
            }
            else
            {
                statusText.Text = "Stress test stopped after " + clock.Elapsed.ToString(@"mm\:ss") + ".";
                if (samples.Count > 0)
                    resultText.Text = "Average " + samples.Average().ToString("0") + " FPS, lowest " + samples.Min().ToString("0") + " FPS.";
            }
            benchmarking = false;
        }

        void OnRendering(object sender, EventArgs e)
        {
            var re = e as RenderingEventArgs;
            if (re != null)
            {
                if (re.RenderingTime == lastRenderTime) return;
                lastRenderTime = re.RenderingTime;
            }
            double t = clock.Elapsed.TotalSeconds, dt = t - lastFrameT;
            lastFrameT = t;
            groupRot.Angle = (groupRot.Angle + dt * 15) % 360;
            for (int i = 0; i < rots.Count; i++) rots[i].Angle = (rots[i].Angle + dt * speeds[i]) % 360;

            frameCount++;
            if (t - lastFpsT >= 0.5)
            {
                double fps = frameCount / (t - lastFpsT);
                frameCount = 0;
                lastFpsT = t;
                fpsBig.Text = fps.ToString("0") + " FPS";
                if (!benchmarking || t >= WarmupSeconds) samples.Add(fps);
            }
            if (benchmarking)
            {
                double p = t / benchSeconds;
                progress.Value = Math.Min(1, p);
                if (p >= 1) FinishBenchmark();
            }
        }

        void FinishBenchmark()
        {
            var lvl = LevelNames[level];
            double avg = samples.Count > 0 ? samples.Average() : 0;
            double min = samples.Count > 0 ? samples.Min() : 0;
            long score = (long)Math.Round(avg * triangles / 10000.0);
            var done = benchDone;
            benchDone = null;
            Stop();
            statusText.Text = "Benchmark finished (" + lvl + ").";
            resultText.Inlines.Clear();
            resultText.Inlines.Add(new System.Windows.Documents.Run("Score " + score.ToString("N0") + "\n") { FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = T.Accent });
            resultText.Inlines.Add(new System.Windows.Documents.Run("Average " + avg.ToString("0.0") + " FPS, lowest " + min.ToString("0.0") + " FPS") { Foreground = T.Muted });
            if (done != null) done.TrySetResult(avg);
        }

        bool autoStop;

        // The Full Test's Stop button (also works while the drivers are still being checked).
        public void StopTest() { autoStop = true; Stop(); }

        // Used by the Full Test: driver check + a run on the Heavy level: 12 seconds (Light test) or 2 minutes (Heavy test).
        public async Task RunAuto(int seconds = 12)
        {
            App.Main.ShowPage("gpu");
            autoStop = false;
            var gpus = await Task.Run(() => SysInfo.Query("Win32_VideoController"));
            var problems = new List<string>();
            var names = new List<string>();
            foreach (var g in gpus)
            {
                var name = SysInfo.S(g, "Name");
                names.Add(name);
                int err = (int)SysInfo.N(g, "ConfigManagerErrorCode");
                if (err != 0) problems.Add(name + " has a device problem (code " + err + ")");
                if (name.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) >= 0) problems.Add("No graphics driver installed (Microsoft Basic Display Adapter)");
            }
            if (autoStop) { Results.Set("gpu", TestStatus.Warn, "3D test was stopped early · " + string.Join(", ", names)); return; }
            if (running) Stop();
            levelSeg.Selected = 2;
            benchSeconds = seconds;
            benchDone = new TaskCompletionSource<double>();
            var task = benchDone.Task;
            Start(true);
            double avg = await task;

            var detail = string.Join(", ", names);
            bool throttled = false;
            if (avg >= 0)
            {
                detail += " · 3D test: " + avg.ToString("0") + " FPS (heavy scene, " + (seconds >= 60 ? (seconds / 60) + " min" : seconds + " s") + ")";
                // long run: compare the start with the end; a big drop means the graphics chip got too hot and slowed down
                if (seconds >= 60 && samples.Count >= 20)
                {
                    int k = Math.Max(4, samples.Count / 8);
                    double first = samples.Take(k).Average(), last = samples.Skip(samples.Count - k).Average();
                    double drop = first > 0 ? (first - last) / first * 100 : 0;
                    detail += drop > 5 ? ", frame rate dropped " + drop.ToString("0") + "% by the end" : ", frame rate steady";
                    throttled = drop > 25;
                }
            }
            if (RenderTier < 2) problems.Add("Windows is not using GPU acceleration");
            if (problems.Count > 0) Results.Set("gpu", TestStatus.Fail, string.Join("; ", problems) + " · " + detail);
            else if (avg < 0) Results.Set("gpu", TestStatus.Warn, "3D test was stopped early · " + detail);
            else if (throttled) Results.Set("gpu", TestStatus.Warn, "Frame rate fell a lot during the test - likely overheating (thermal throttling) · " + detail);
            else Results.Set("gpu", TestStatus.Pass, "Drivers OK, hardware acceleration on · " + detail);
        }
    }
}
