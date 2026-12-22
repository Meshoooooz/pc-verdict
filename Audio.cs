// Speakers & mic page: left/right speaker tones and a sweep, microphone record + playback with a waveform, audio devices.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCVerdict
{
    static class Wav
    {
        static void Header(BinaryWriter w, int rate, short channels, int dataLen)
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + dataLen);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write(channels); w.Write(rate); w.Write(rate * channels * 2);
            w.Write((short)(channels * 2)); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(dataLen);
        }

        // Stereo sine tone (or log sweep from f0 to f1) on the chosen channels.
        public static MemoryStream Tone(double seconds, double f0, double f1, bool left, bool right)
        {
            const int rate = 44100;
            int n = (int)(rate * seconds);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            Header(w, rate, 2, n * 4);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double f = f0 == f1 ? f0 : f0 * Math.Pow(f1 / f0, t);
                phase += 2 * Math.PI * f / rate;
                double env = Math.Min(1, Math.Min(i, n - i) / (rate * 0.02));
                short v = (short)(Math.Sin(phase) * 0.45 * env * 32767);
                w.Write(left ? v : (short)0);
                w.Write(right ? v : (short)0);
            }
            ms.Position = 0;
            return ms;
        }

        public static MemoryStream FromPcm(byte[] pcm, int rate)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            Header(w, rate, 1, pcm.Length);
            w.Write(pcm);
            ms.Position = 0;
            return ms;
        }
    }

    // Minimal microphone recorder using the classic Windows waveIn API.
    static class Mic
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }

        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint dev, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, uint size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
        [DllImport("winmm.dll")] public static extern int waveInGetNumDevs();

        public const int Rate = 16000;

        // Returns an error message, or null on success.
        public static string Record(int seconds, Action<double> level, out byte[] pcm)
        {
            pcm = null;
            int chunk = Rate * 2 / 10; // 100 ms
            int count = seconds * 10;
            var fmt = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = Rate, nAvgBytesPerSec = Rate * 2, nBlockAlign = 2, wBitsPerSample = 16, cbSize = 0 };
            IntPtr h;
            int r = waveInOpen(out h, 0xFFFFFFFF, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
            if (r != 0)
                return "Couldn't open a microphone (error " + r + "). Check that one is connected and that " +
                       "Settings › Privacy & security › Microphone allows desktop apps.";

            int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
            int flagsOff = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwFlags");
            int recOff = (int)Marshal.OffsetOf(typeof(WAVEHDR), "dwBytesRecorded");
            var data = new IntPtr[count];
            var hdrs = new IntPtr[count];
            var output = new MemoryStream();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    data[i] = Marshal.AllocHGlobal(chunk);
                    hdrs[i] = Marshal.AllocHGlobal(hdrSize);
                    Marshal.StructureToPtr(new WAVEHDR { lpData = data[i], dwBufferLength = (uint)chunk }, hdrs[i], false);
                    waveInPrepareHeader(h, hdrs[i], (uint)hdrSize);
                    waveInAddBuffer(h, hdrs[i], (uint)hdrSize);
                }
                waveInStart(h);
                var buf = new byte[chunk];
                for (int i = 0; i < count; i++)
                {
                    var sw = Stopwatch.StartNew();
                    while ((Marshal.ReadInt32(hdrs[i], flagsOff) & 1) == 0 && sw.ElapsedMilliseconds < 2000) Thread.Sleep(10);
                    int got = Math.Min(chunk, Marshal.ReadInt32(hdrs[i], recOff));
                    Marshal.Copy(data[i], buf, 0, got);
                    output.Write(buf, 0, got);
                    int peak = 0;
                    for (int j = 0; j + 1 < got; j += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(buf, j)));
                    level(peak / 32768.0);
                }
            }
            finally
            {
                waveInReset(h);
                for (int i = 0; i < count; i++)
                {
                    if (hdrs[i] != IntPtr.Zero) { waveInUnprepareHeader(h, hdrs[i], (uint)hdrSize); Marshal.FreeHGlobal(hdrs[i]); }
                    if (data[i] != IntPtr.Zero) Marshal.FreeHGlobal(data[i]);
                }
                waveInClose(h);
            }
            pcm = output.ToArray();
            return null;
        }
    }

    class AudioPage : Page
    {
        SoundPlayer player;
        byte[] recording;
        readonly ProgressBar micLevel;
        readonly TextBlock micStatus, devices, playing;
        readonly Button recBtn, playBtn;
        readonly Canvas wave;
        readonly HashSet<string> played = new HashSet<string>();
        bool loaded;

        public AudioPage() : base("audio", "Speakers & mic", "Check both speakers, the headphone jack and the microphone.")
        {
            var settings = Action("Sound settings");
            settings.Click += (s, e) => App.Open("ms-settings:sound");
            var grid = new CardGrid { MinColumnWidth = 440, MaxColumns = 2 };
            Body.Children.Add(grid);

            // speakers
            var s1 = new StackPanel();
            s1.Children.Add(Ui.Muted("Turn the volume up. Each button plays a tone: check it comes from the right side, and listen for crackling, " +
                                     "buzzing or rattling during the sweep."));
            var b1 = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            b1.Children.Add(PlayButton("◀  Left", "left", () => Wav.Tone(1.5, 440, 440, true, false)));
            b1.Children.Add(PlayButton("Right  ▶", "right", () => Wav.Tone(1.5, 440, 440, false, true)));
            b1.Children.Add(PlayButton("Both", "both", () => Wav.Tone(1.5, 660, 660, true, true)));
            b1.Children.Add(PlayButton("Sweep: bass → treble", "sweep", () => Wav.Tone(7, 50, 14000, true, true)));
            s1.Children.Add(b1);
            playing = Ui.Text("", 13, T.Accent2);
            s1.Children.Add(playing);
            s1.Children.Add(Ui.Muted("Then plug in headphones and play Left and Right again to test the headphone jack."));
            s1.Children.Add(new VerdictBar("speakers", "Speakers OK?", () => played.Count == 0 ? "" : "Played: " + string.Join(", ", played)));
            grid.Children.Add(Ui.Card("Speakers", s1, double.NaN, Icons.Audio, T.Accent2));

            // microphone
            var s2 = new StackPanel();
            s2.Children.Add(Ui.Muted("Press Record and talk normally for 5 seconds. It plays back automatically: your voice should be clear, not quiet or crackly."));
            var b2 = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            recBtn = Ui.Primary("●  Record 5 seconds");
            recBtn.Click += async (s, e) => await RecordMic();
            playBtn = Ui.Btn("▶  Play again");
            playBtn.IsEnabled = false;
            playBtn.Click += (s, e) => { if (recording != null) Play(Wav.FromPcm(recording, Mic.Rate)); };
            b2.Children.Add(recBtn);
            b2.Children.Add(playBtn);
            s2.Children.Add(b2);
            micLevel = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 4, 0, 10) };
            s2.Children.Add(micLevel);
            wave = new Canvas { Height = 70, Background = T.Card2, ClipToBounds = true };
            s2.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = wave, Margin = new Thickness(0, 0, 0, 10) });
            micStatus = Ui.Text("", 13, T.Text);
            s2.Children.Add(micStatus);
            s2.Children.Add(new VerdictBar("mic", "Microphone OK?", null));
            grid.Children.Add(Ui.Card("Microphone", s2, double.NaN, Icons.Mic, Ui.B("#F472B6")));

            devices = Ui.Muted("Reading…");
            var dc = Ui.Card("Audio devices", devices, double.NaN, Icons.Checklist, T.Accent);
            CardGrid.SetSpan(dc, 2);
            grid.Children.Add(dc);
        }

        public override void OnShown()
        {
            if (loaded) return;
            loaded = true;
            LoadDevices();
        }

        public override void OnHidden()
        {
            if (player != null) { try { player.Stop(); } catch { } }
        }

        Button PlayButton(string text, string name, Func<MemoryStream> make)
        {
            var b = Ui.Btn(text);
            b.Click += (s, e) => { played.Add(name); playing.Text = "Playing: " + text.Replace("◀", "").Replace("▶", "").Trim(); Play(make()); };
            return b;
        }

        void Play(MemoryStream wav)
        {
            try
            {
                if (player != null) player.Stop();
                player = new SoundPlayer(wav);
                player.Play();
            }
            catch (Exception ex) { Ui.Message("Couldn't play sound", ex.Message); }
        }

        async void LoadDevices()
        {
            var list = await Task.Run(() => SysInfo.Query("Win32_SoundDevice")
                .Select(o => SysInfo.S(o, "Name") + ((int)SysInfo.N(o, "ConfigManagerErrorCode") != 0 ? "  (device problem, code " + SysInfo.S(o, "ConfigManagerErrorCode") + ")" : ""))
                .Distinct().ToList());
            int mics = Mic.waveInGetNumDevs();
            devices.Text = (list.Count == 0 ? "No sound devices found." : string.Join("\n", list.Select(x => "•  " + x))) +
                           "\n\nRecording devices (microphones): " + (mics > 0 ? mics.ToString() : "none found");
        }

        async Task RecordMic()
        {
            recBtn.IsEnabled = playBtn.IsEnabled = false;
            micStatus.Text = "Recording… speak now";
            micStatus.Foreground = T.Accent2;
            wave.Children.Clear();
            double maxPeak = 0;
            byte[] pcm = null;
            var dispatcher = Dispatcher;
            string err = await Task.Run(() =>
            {
                byte[] p;
                var e = Mic.Record(5, lvl =>
                {
                    maxPeak = Math.Max(maxPeak, lvl);
                    dispatcher.BeginInvoke(new Action(() => micLevel.Value = lvl));
                }, out p);
                pcm = p;
                return e;
            });
            recBtn.IsEnabled = true;
            micLevel.Value = 0;
            if (err != null)
            {
                micStatus.Text = err;
                micStatus.Foreground = T.Bad;
                Results.Set("mic", TestStatus.Fail, "Microphone could not be opened");
                return;
            }
            recording = pcm;
            playBtn.IsEnabled = true;
            DrawWave(pcm);
            if (maxPeak < 0.02) { micStatus.Text = "⚠ Almost no sound was picked up. The microphone may be muted, disabled or broken."; micStatus.Foreground = T.Warn; }
            else if (maxPeak < 0.08) { micStatus.Text = "Sound picked up, but quietly. Listen to the playback."; micStatus.Foreground = T.Warn; }
            else { micStatus.Text = "✓ Sound picked up (peak " + (maxPeak * 100).ToString("0") + "%). Listen to the playback."; micStatus.Foreground = T.Good; }
            Play(Wav.FromPcm(recording, Mic.Rate));
        }

        void DrawWave(byte[] pcm)
        {
            wave.Children.Clear();
            double w = wave.ActualWidth > 0 ? wave.ActualWidth : 400, h = wave.Height, mid = h / 2;
            int samples = pcm.Length / 2;
            int bars = (int)(w / 3);
            if (samples == 0 || bars <= 0) return;
            int per = Math.Max(1, samples / bars);
            for (int b = 0; b < bars; b++)
            {
                int peak = 0;
                for (int i = b * per; i < (b + 1) * per && i < samples; i++) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(pcm, i * 2)));
                double v = Math.Max(1, peak / 32768.0 * (h - 8));
                wave.Children.Add(new Rectangle { Width = 2, Height = v, Fill = Ui.B("#F472B6"), RadiusX = 1, RadiusY = 1 });
                Canvas.SetLeft(wave.Children[wave.Children.Count - 1], b * 3);
                Canvas.SetTop(wave.Children[wave.Children.Count - 1], mid - v / 2);
            }
        }
    }
}
