// Camera page: live webcam picture inside the app (Windows' own camera API, no other app needed).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = global::Windows.Foundation;
using WMC = global::Windows.Media.Capture;
using WMF = global::Windows.Media.Capture.Frames;
using WGI = global::Windows.Graphics.Imaging;
using WSS = global::Windows.Storage.Streams;
using WMP = global::Windows.Media.MediaProperties;

namespace PCVerdict
{
    // Awaiting WinRT async calls without the System.Runtime.WindowsRuntime helpers.
    static class WinRT
    {
        public static Task<T> Op<T>(WF.IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = new WF.AsyncOperationCompletedHandler<T>((o, s) =>
            {
                if (s == WF.AsyncStatus.Completed) tcs.TrySetResult(o.GetResults());
                else if (s == WF.AsyncStatus.Error) tcs.TrySetException(o.ErrorCode);
                else tcs.TrySetCanceled();
            });
            return tcs.Task;
        }

        public static Task Act(WF.IAsyncAction op)
        {
            var tcs = new TaskCompletionSource<bool>();
            op.Completed = new WF.AsyncActionCompletedHandler((o, s) =>
            {
                if (s == WF.AsyncStatus.Completed) { o.GetResults(); tcs.TrySetResult(true); }
                else if (s == WF.AsyncStatus.Error) tcs.TrySetException(o.ErrorCode);
                else tcs.TrySetCanceled();
            });
            return tcs.Task;
        }
    }

    class CameraPage : Page
    {
        readonly Image view;
        readonly ScaleTransform flip = new ScaleTransform(-1, 1);
        readonly TextBlock overlay, camName, camInfo, fpsText, hint;
        readonly StackPanel camChoices;
        readonly Button startBtn, snapBtn, privacyBtn;
        readonly CheckBox mirror;
        Segmented camSeg;
        WriteableBitmap bmp;

        readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        bool wanted, listed;
        List<WMF.MediaFrameSourceGroup> groups = new List<WMF.MediaFrameSourceGroup>();
        int groupIndex;
        WMC.MediaCapture capture;
        WMF.MediaFrameReader reader;
        string activeName = "", activeFormat = "";

        // frame hand-off between the camera thread and the UI
        int uiBusy, arrived, frameW, frameH;
        byte[] frame;
        WSS.Buffer winBuf;
        double brightness = -1;
        DateTime startedAt;
        readonly DispatcherTimer statsTimer;

        public CameraPage() : base("camera", "Camera", "Live picture from the webcam. Check it's sharp, the colors look natural and the camera light is on.")
        {
            var root = new Grid { Margin = new Thickness(24, 0, 24, 24) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });

            var viewHost = new Grid();
            view = new Image { Stretch = Stretch.Uniform, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = flip };
            RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
            viewHost.Children.Add(view);
            overlay = new TextBlock { Foreground = T.Muted, FontSize = 15, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 460, Margin = new Thickness(20) };
            viewHost.Children.Add(overlay);
            var frameBorder = new Border { Background = Ui.B("#060A14"), CornerRadius = new CornerRadius(16), BorderBrush = T.Line, BorderThickness = new Thickness(1), Margin = new Thickness(8), ClipToBounds = true, Child = viewHost };
            root.Children.Add(frameBorder);

            var side = new StackPanel();
            var sideScroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            Grid.SetColumn(sideScroll, 1);
            root.Children.Add(sideScroll);

            var c1 = new StackPanel();
            camName = Ui.Text("Looking for cameras…", 15, T.Text, FontWeights.SemiBold);
            c1.Children.Add(camName);
            camInfo = Ui.Muted("");
            c1.Children.Add(camInfo);
            fpsText = Ui.Text("", 13, T.Accent2);
            c1.Children.Add(fpsText);
            camChoices = new StackPanel();
            c1.Children.Add(camChoices);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            startBtn = Ui.Primary("■  Stop camera");
            startBtn.Click += async (s, e) => { wanted = !wanted; await Sync(); };
            snapBtn = Ui.Btn("Save snapshot");
            snapBtn.IsEnabled = false;
            snapBtn.Click += (s, e) => Snapshot();
            row.Children.Add(startBtn);
            row.Children.Add(snapBtn);
            c1.Children.Add(row);
            mirror = new CheckBox { Content = "Mirror picture", IsChecked = true, Foreground = T.Text, Margin = new Thickness(0, 4, 0, 6) };
            mirror.Checked += (s, e) => flip.ScaleX = -1;
            mirror.Unchecked += (s, e) => flip.ScaleX = 1;
            c1.Children.Add(mirror);
            hint = Ui.Text("", 13, T.Warn);
            c1.Children.Add(hint);
            privacyBtn = Ui.Btn("Open camera privacy settings");
            privacyBtn.Visibility = Visibility.Collapsed;
            privacyBtn.HorizontalAlignment = HorizontalAlignment.Left;
            privacyBtn.Click += (s, e) => App.Open("ms-settings:privacy-webcam");
            c1.Children.Add(privacyBtn);
            side.Children.Add(Ui.Card("Webcam", c1, double.NaN, Icons.Camera, Ui.B("#F472B6")));

            var c2 = new StackPanel();
            c2.Children.Add(Ui.Muted("•  Picture is sharp, not blurry or foggy\n•  Colors look natural (no pink, green or purple tint)\n" +
                                     "•  No dead lines, spots or flicker\n•  The light next to the camera is on\n•  Move your hand: motion should be smooth"));
            c2.Children.Add(new VerdictBar("webcam", "Camera OK?", () => activeName == "" ? "" : activeName + (activeFormat != "" ? ", " + activeFormat : "")));
            side.Children.Add(Ui.Card("What to check", c2, double.NaN, Icons.Checklist, T.Good));
            SetContent(root);

            statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            statsTimer.Tick += (s, e) => UpdateStats();
        }

        public override void OnShown()
        {
            wanted = true;
            var t = Sync();
        }

        public override void OnHidden()
        {
            wanted = false;
            var t = Sync();
        }

        public override void OnClosing()
        {
            wanted = false;
            try { StopCore().Wait(1500); } catch { }
        }

        async Task Sync()
        {
            await gate.WaitAsync();
            try
            {
                if (wanted && capture == null) await StartCore();
                else if (!wanted && capture != null) await StopCore();
            }
            finally
            {
                gate.Release();
                startBtn.Content = capture != null ? "■  Stop camera" : "▶  Start camera";
            }
        }

        async Task Switch(int index)
        {
            if (index == groupIndex && capture != null) return;
            groupIndex = index;
            await gate.WaitAsync();
            try
            {
                await StopCore();
                if (wanted) await StartCore();
            }
            finally
            {
                gate.Release();
                startBtn.Content = capture != null ? "■  Stop camera" : "▶  Start camera";
            }
        }

        async Task ListCameras()
        {
            var all = await WinRT.Op(WMF.MediaFrameSourceGroup.FindAllAsync());
            groups = all.Where(g => g.SourceInfos.Any(s => s.SourceKind == WMF.MediaFrameSourceKind.Color)).ToList();
            listed = true;
            camChoices.Children.Clear();
            if (groups.Count > 1)
            {
                camSeg = new Segmented(groups.Select(g => g.DisplayName).ToArray());
                camSeg.Selected = groupIndex;
                camSeg.Changed += async i => await Switch(i);
                camChoices.Children.Add(camSeg);
            }
        }

        async Task StartCore()
        {
            hint.Text = "";
            privacyBtn.Visibility = Visibility.Collapsed;
            overlay.Text = "Starting the camera…";
            overlay.Visibility = Visibility.Visible;
            Exception failure = null;
            try
            {
                if (!listed) await ListCameras();
                if (groups.Count == 0)
                {
                    camName.Text = "No camera found";
                    overlay.Text = "Windows didn't find a camera.\nIt may be missing, turned off in the BIOS, blocked by a privacy switch or key (often F-keys with a camera icon), or its driver is missing.";
                    var problem = await Task.Run(() => SysInfo.Query("Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image'")
                        .Where(o => (int)SysInfo.N(o, "ConfigManagerErrorCode") != 0).Select(o => SysInfo.S(o, "Name")).FirstOrDefault());
                    if (problem != null) overlay.Text += "\n\nDevice with a problem: " + problem;
                    Results.Set("webcam", TestStatus.Fail, "No working camera found" + (problem != null ? " (" + problem + " has a driver problem)" : ""));
                    return;
                }
                if (groupIndex >= groups.Count) groupIndex = 0;
                var grp = groups[groupIndex];
                activeName = grp.DisplayName;
                camName.Text = activeName;

                var mc = new WMC.MediaCapture();
                var settings = new WMC.MediaCaptureInitializationSettings
                {
                    SourceGroup = grp,
                    SharingMode = WMC.MediaCaptureSharingMode.ExclusiveControl,
                    MemoryPreference = WMC.MediaCaptureMemoryPreference.Cpu,
                    StreamingCaptureMode = WMC.StreamingCaptureMode.Video
                };
                await WinRT.Act(mc.InitializeAsync(settings));
                capture = mc;
                var src = mc.FrameSources.Values.First(s => s.Info.SourceKind == WMF.MediaFrameSourceKind.Color);

                // best mode up to 1080p with at least 15 fps
                var best = src.SupportedFormats
                    .Where(f => f.VideoFormat != null && f.VideoFormat.Width <= 1920 && Fps(f) >= 14.5)
                    .OrderByDescending(f => (long)f.VideoFormat.Width * f.VideoFormat.Height).ThenByDescending(f => Fps(f))
                    .FirstOrDefault();
                if (best != null)
                {
                    try { await WinRT.Act(src.SetFormatAsync(best)); } catch { }
                }
                var fmt = src.CurrentFormat;
                long maxPixels = src.SupportedFormats.Where(f => f.VideoFormat != null).Select(f => (long)f.VideoFormat.Width * f.VideoFormat.Height).DefaultIfEmpty(0).Max();
                var maxFmt = src.SupportedFormats.Where(f => f.VideoFormat != null).OrderByDescending(f => (long)f.VideoFormat.Width * f.VideoFormat.Height).FirstOrDefault();
                activeFormat = fmt.VideoFormat.Width + " × " + fmt.VideoFormat.Height + " @ " + Fps(fmt).ToString("0") + " fps";
                camInfo.Text = "Mode: " + activeFormat + " (" + fmt.Subtype + ")" +
                               (maxFmt != null ? "\nBest the camera supports: " + maxFmt.VideoFormat.Width + " × " + maxFmt.VideoFormat.Height + " (" + Megapixels(maxPixels) + ")" : "");

                reader = await WinRT.Op(mc.CreateFrameReaderAsync(src, WMP.MediaEncodingSubtypes.Bgra8));
                reader.FrameArrived += OnFrame;
                var st = await WinRT.Op(reader.StartAsync());
                if (st != WMF.MediaFrameReaderStartStatus.Success)
                {
                    await StopCore();
                    ShowError("The camera didn't start (" + st + "). If another app is using it (Camera, Teams, Zoom…), close that app and press Start camera.");
                    return;
                }
                startedAt = DateTime.Now;
                Interlocked.Exchange(ref arrived, 0);
                brightness = -1;
                statsTimer.Start();
                overlay.Text = "Waiting for the first picture…";
                snapBtn.IsEnabled = true;
            }
            catch (Exception ex) { failure = ex; }
            if (failure != null)
            {
                var ex = failure;
                await StopCore();
                uint hr = (uint)ex.HResult;
                if (ex is UnauthorizedAccessException || hr == 0x80070005)
                {
                    ShowError("Windows is blocking camera access for desktop apps.\nTurn on \"Camera access\" and \"Let desktop apps access your camera\" in the camera privacy settings, then come back here.");
                    privacyBtn.Visibility = Visibility.Visible;
                }
                else if (hr == 0xC00D3704 || hr == 0xC00DABE4 || hr == 0x80070020)
                    ShowError("The camera is being used by another app. Close the other app (Camera, Teams, Zoom, a browser tab…) and press Start camera.");
                else
                    ShowError("Couldn't start the camera: " + ex.Message.Trim() + " (0x" + hr.ToString("X8") + ")");
            }
        }

        static double Fps(WMF.MediaFrameFormat f)
        {
            return f.FrameRate == null || f.FrameRate.Denominator == 0 ? 0 : f.FrameRate.Numerator / (double)f.FrameRate.Denominator;
        }

        static string Megapixels(long px)
        {
            double mp = px / 1e6;
            return mp < 1 ? mp.ToString("0.0") + " MP" : mp.ToString("0.#") + " MP";
        }

        void ShowError(string text)
        {
            overlay.Text = text;
            overlay.Visibility = Visibility.Visible;
            view.Source = null;
            bmp = null;
        }

        async Task StopCore()
        {
            statsTimer.Stop();
            snapBtn.IsEnabled = bmp != null;
            var r = reader;
            var c = capture;
            reader = null;
            capture = null;
            if (r != null)
            {
                r.FrameArrived -= OnFrame;
                try { await WinRT.Act(r.StopAsync()); } catch { }
                try { r.Dispose(); } catch { }
            }
            if (c != null) { try { c.Dispose(); } catch { } }
            fpsText.Text = "";
            if (bmp != null) overlay.Text = "";
            else if (overlay.Text == "Starting the camera…" || overlay.Text == "Waiting for the first picture…") overlay.Text = "Camera stopped.";
        }

        // Runs on a camera thread for each new picture.
        void OnFrame(WMF.MediaFrameReader r, WMF.MediaFrameArrivedEventArgs a)
        {
            Interlocked.Increment(ref arrived);
            if (Interlocked.CompareExchange(ref uiBusy, 1, 0) != 0) return; // UI still drawing the previous picture: skip this one
            bool handedOff = false;
            try
            {
                using (var fr = r.TryAcquireLatestFrame())
                {
                    if (fr == null || fr.VideoMediaFrame == null) return;
                    var sb = fr.VideoMediaFrame.SoftwareBitmap;
                    if (sb == null) return;
                    bool converted = false;
                    if (sb.BitmapPixelFormat != WGI.BitmapPixelFormat.Bgra8)
                    {
                        sb = WGI.SoftwareBitmap.Convert(sb, WGI.BitmapPixelFormat.Bgra8, WGI.BitmapAlphaMode.Premultiplied);
                        converted = true;
                    }
                    try
                    {
                        int w = sb.PixelWidth, h = sb.PixelHeight;
                        uint size = (uint)(w * h * 4);
                        if (winBuf == null || winBuf.Capacity != size) winBuf = new WSS.Buffer(size);
                        sb.CopyToBuffer(winBuf);
                        if (frame == null || frame.Length != winBuf.Length) frame = new byte[winBuf.Length];
                        using (var dr = WSS.DataReader.FromBuffer(winBuf)) dr.ReadBytes(frame);
                        frameW = w;
                        frameH = h;
                        long sum = 0;
                        int n = 0;
                        for (int i = 0; i + 2 < frame.Length; i += 4 * 97) { sum += frame[i] + frame[i + 1] + frame[i + 2]; n++; }
                        brightness = n > 0 ? sum / (3.0 * n) : -1;
                    }
                    finally { if (converted) sb.Dispose(); }
                }
                handedOff = true;
                Dispatcher.BeginInvoke(new Action(ShowFrame));
            }
            catch { }
            finally { if (!handedOff) Interlocked.Exchange(ref uiBusy, 0); }
        }

        void ShowFrame()
        {
            try
            {
                if (capture == null || frame == null) return;
                if (bmp == null || bmp.PixelWidth != frameW || bmp.PixelHeight != frameH)
                {
                    bmp = new WriteableBitmap(frameW, frameH, 96, 96, PixelFormats.Bgr32, null);
                    view.Source = bmp;
                }
                bmp.WritePixels(new Int32Rect(0, 0, frameW, frameH), frame, frameW * 4, 0);
                if (overlay.Text != "") overlay.Text = "";
            }
            finally { Interlocked.Exchange(ref uiBusy, 0); }
        }

        void UpdateStats()
        {
            int n = Interlocked.Exchange(ref arrived, 0);
            fpsText.Text = capture == null ? "" : "● Live  ·  " + n + " frames per second";
            if (capture == null) return;
            if ((DateTime.Now - startedAt).TotalSeconds < 4) return;
            if (bmp == null) hint.Text = "No picture is arriving from the camera.";
            else if (brightness >= 0 && brightness < 14)
                hint.Text = "The picture is almost black. Is a privacy shutter closed or the camera covered? Many laptops also have a camera on/off key.";
            else if (brightness > 245) hint.Text = "The picture is almost white (overexposed).";
            else hint.Text = "";
        }

        void Snapshot()
        {
            if (bmp == null) return;
            try
            {
                var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                var path = Path.Combine(folder, "Camera test " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".png");
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp.Clone()));
                using (var fs = File.Create(path)) enc.Save(fs);
                int r = Ui.Ask("Snapshot saved", path, "Open it", "Show in folder", "Close");
                if (r == 0) App.Open(path);
                else if (r == 1) { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } }
            }
            catch (Exception ex) { Ui.Message("Couldn't save the snapshot", ex.Message); }
        }
    }
}
