// Keyboard page: an on-screen keyboard that lights up each key you press.
// Uses a low-level keyboard hook (only while this page is open and the app is in front)
// so it also sees keys like Win, PrtSc, Alt and Fn media keys without them triggering Windows actions.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace PCVerdict
{
    class KeyboardPage : Page
    {
        const double U = 46; // one key unit in pixels

        class KeyDef
        {
            public string Label;
            public int Id;
            public double X, Y, W, H;
            public Border View;
            public bool Tested, Down;
        }

        readonly List<KeyDef> defs = new List<KeyDef>();
        readonly Dictionary<int, KeyDef> byId = new Dictionary<int, KeyDef>();
        readonly HashSet<string> otherKeys = new HashSet<string>();
        readonly TextBlock counter, otherText, lastKey, state;
        readonly ProgressBar progress;
        double cx, cy;

        static readonly SolidColorBrush KeyBg = Ui.B("#1C2643"), KeyLine = Ui.B("#2A3656"), KeyText = Ui.B("#AEB8CF");
        static readonly SolidColorBrush DoneBg = Ui.Alpha(T.Good, 70), DownBg = T.Accent;

        delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LowLevelProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int nCode, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        readonly LowLevelProc proc;
        IntPtr hook = IntPtr.Zero;

        public KeyboardPage() : base("keyboard", "Keyboard", "Press every key. Each key turns green once it works, and blue while you hold it.")
        {
            proc = HookProc;
            var reset = Action("Reset");
            reset.Click += (s, e) => Reset();

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = new StackPanel { Margin = new Thickness(0, 0, 28, 0), MinWidth = 210 };
            counter = Ui.Big("0 / 0", 30);
            left.Children.Add(counter);
            left.Children.Add(Ui.Muted("keys tested"));
            progress = new ProgressBar { Maximum = 1, Margin = new Thickness(0, 8, 0, 0), Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
            left.Children.Add(progress);
            top.Children.Add(left);
            var right = new StackPanel();
            Grid.SetColumn(right, 1);
            state = Ui.Text("", 13, T.Accent2, FontWeights.SemiBold);
            right.Children.Add(state);
            lastKey = Ui.Text("Last key: —", 13, T.Text);
            right.Children.Add(lastKey);
            otherText = Ui.Muted("");
            right.Children.Add(otherText);
            right.Children.Add(Ui.Muted("While this page is open, keys don't do anything else, so Win, Alt+Tab and PrtSc are safe to press. " +
                                        "Keys a laptop doesn't have (e.g. right Win, Pause) simply stay gray. Fn is handled by the laptop itself: " +
                                        "test it with the F-keys, e.g. Fn + volume or brightness."));
            top.Children.Add(right);
            Body.Children.Add(Ui.Card(null, top));

            BuildLayout();
            var canvas = new Canvas { Width = 23 * U, Height = 6.25 * U };
            foreach (var k in defs)
            {
                var tb = new TextBlock { Text = k.Label, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Foreground = KeyText };
                k.View = new Border
                {
                    Width = k.W * U - 5,
                    Height = k.H * U - 5,
                    CornerRadius = new CornerRadius(7),
                    Background = KeyBg,
                    BorderBrush = KeyLine,
                    BorderThickness = new Thickness(1, 1, 1, 3),
                    Child = tb
                };
                Canvas.SetLeft(k.View, k.X * U + 2.5);
                Canvas.SetTop(k.View, k.Y * U + 2.5);
                canvas.Children.Add(k.View);
                byId[k.Id] = k;
            }
            var board = new Border
            {
                Background = Ui.B("#0F1730"),
                CornerRadius = new CornerRadius(16),
                BorderBrush = T.Line,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18),
                Margin = new Thickness(8),
                Child = new Viewbox { Child = canvas, Stretch = Stretch.Uniform, MaxHeight = 420 }
            };
            Body.Children.Add(board);

            var verdict = new VerdictBar("keyboard", "Did every key work?", () => Summary());
            verdict.Margin = new Thickness(8, 6, 8, 0);
            Body.Children.Add(verdict);
            UpdateCounter();
        }

        void K(string label, int id, double w = 1, double h = 1)
        {
            defs.Add(new KeyDef { Label = label, Id = id, X = cx, Y = cy, W = w, H = h });
            cx += w;
        }

        void At(double x, double y) { cx = x; cy = y; }

        void BuildLayout()
        {
            At(0, 0);
            K("Esc", 0x1B); cx += 1;
            for (int i = 0; i < 12; i++)
            {
                K("F" + (i + 1), 0x70 + i);
                if (i == 3 || i == 7) cx += 0.5;
            }
            At(15.5, 0); K("PrtSc", 0x2C); K("ScrLk", 0x91); K("Pause", 0x13);

            At(0, 1.25);
            K("`", 0xC0);
            for (int i = 1; i <= 9; i++) K(i.ToString(), 0x30 + i);
            K("0", 0x30); K("-", 0xBD); K("=", 0xBB); K("Backspace", 0x08, 2);
            At(15.5, 1.25); K("Ins", 0x2D); K("Home", 0x24); K("PgUp", 0x21);
            At(19, 1.25); K("Num", 0x90); K("/", 0x6F); K("*", 0x6A); K("-", 0x6D);

            At(0, 2.25);
            K("Tab", 0x09, 1.5);
            foreach (var c in "QWERTYUIOP") K(c.ToString(), c);
            K("[", 0xDB); K("]", 0xDD); K("\\", 0xDC, 1.5);
            At(15.5, 2.25); K("Del", 0x2E); K("End", 0x23); K("PgDn", 0x22);
            At(19, 2.25); K("7", 0x67); K("8", 0x68); K("9", 0x69); K("+", 0x6B, 1, 2);

            At(0, 3.25);
            K("Caps", 0x14, 1.75);
            foreach (var c in "ASDFGHJKL") K(c.ToString(), c);
            K(";", 0xBA); K("'", 0xDE); K("Enter", 0x0D, 2.25);
            At(19, 3.25); K("4", 0x64); K("5", 0x65); K("6", 0x66);

            At(0, 4.25);
            K("Shift", 0xA0, 2.25);
            foreach (var c in "ZXCVBNM") K(c.ToString(), c);
            K(",", 0xBC); K(".", 0xBE); K("/", 0xBF); K("Shift", 0xA1, 2.75);
            At(16.5, 4.25); K("↑", 0x26);
            At(19, 4.25); K("1", 0x61); K("2", 0x62); K("3", 0x63); K("Enter", 0x10D, 1, 2);

            At(0, 5.25);
            K("Ctrl", 0xA2, 1.25); K("Win", 0x5B, 1.25); K("Alt", 0xA4, 1.25); K("Space", 0x20, 6.25);
            K("Alt", 0xA5, 1.25); K("Win", 0x5C, 1.25); K("Menu", 0x5D, 1.25); K("Ctrl", 0xA3, 1.25);
            At(15.5, 5.25); K("←", 0x25); K("↓", 0x28); K("→", 0x27);
            At(19, 5.25); K("0", 0x60, 2); K(".", 0x6E);
        }

        // Virtual key + "extended" flag → layout id (tells numpad keys apart from the arrow/navigation keys).
        static int MapKey(int vk, bool ext)
        {
            if (vk == 0x0D && ext) return 0x10D;
            if (!ext)
            {
                switch (vk)
                {
                    case 0x2D: return 0x60;
                    case 0x23: return 0x61;
                    case 0x28: return 0x62;
                    case 0x22: return 0x63;
                    case 0x25: return 0x64;
                    case 0x0C: return 0x65;
                    case 0x27: return 0x66;
                    case 0x24: return 0x67;
                    case 0x26: return 0x68;
                    case 0x21: return 0x69;
                    case 0x2E: return 0x6E;
                }
            }
            if (vk == 0x10) return ext ? 0xA1 : 0xA0;
            if (vk == 0x11) return ext ? 0xA3 : 0xA2;
            if (vk == 0x12) return ext ? 0xA5 : 0xA4;
            return vk;
        }

        public override void OnShown() { SetActive(true); }
        public override void OnHidden() { SetActive(false); }

        void SetActive(bool on)
        {
            if (on && hook == IntPtr.Zero)
            {
                using (var p = Process.GetCurrentProcess())
                using (var m = p.MainModule)
                    hook = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, proc, GetModuleHandle(m.ModuleName), 0);
                state.Text = hook != IntPtr.Zero ? "● Listening: press the keys now" : "Couldn't start the keyboard listener.";
            }
            else if (!on && hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
                foreach (var k in defs) if (k.Down) { k.Down = false; Paint(k); }
            }
        }

        bool AppInFront()
        {
            if (App.Main == null) return false;
            return Native.GetForegroundWindow() == new WindowInteropHelper(App.Main).Handle;
        }

        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && AppInFront())
            {
                var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                int msg = wParam.ToInt32();
                bool down = msg == 0x100 || msg == 0x104;
                bool ext = (k.flags & 1) != 0;
                try { OnKey(MapKey((int)k.vkCode, ext), (int)k.vkCode, down); } catch { }
                return (IntPtr)1; // swallow the key so it doesn't trigger anything
            }
            return CallNextHookEx(hook, nCode, wParam, lParam);
        }

        void OnKey(int id, int vk, bool down)
        {
            KeyDef k;
            if (byId.TryGetValue(id, out k))
            {
                k.Down = down;
                if (down) k.Tested = true;
                Paint(k);
                lastKey.Text = "Last key: " + k.Label;
            }
            else if (down)
            {
                var name = KeyInterop.KeyFromVirtualKey(vk).ToString();
                if (name == "None") name = "0x" + vk.ToString("X2");
                if (otherKeys.Add(name)) otherText.Text = "Extra keys detected (media / Fn keys): " + string.Join(", ", otherKeys);
                lastKey.Text = "Last key: " + name;
            }
            UpdateCounter();
        }

        void Paint(KeyDef k)
        {
            var tb = (TextBlock)k.View.Child;
            if (k.Down) { k.View.Background = DownBg; k.View.BorderBrush = DownBg; tb.Foreground = Brushes.White; }
            else if (k.Tested) { k.View.Background = DoneBg; k.View.BorderBrush = T.Good; tb.Foreground = Brushes.White; }
            else { k.View.Background = KeyBg; k.View.BorderBrush = KeyLine; tb.Foreground = KeyText; }
        }

        void UpdateCounter()
        {
            int n = defs.Count(d => d.Tested);
            counter.Text = n + " / " + defs.Count;
            progress.Value = (double)n / defs.Count;
        }

        void Reset()
        {
            foreach (var k in defs) { k.Tested = k.Down = false; Paint(k); }
            otherKeys.Clear();
            otherText.Text = "";
            lastKey.Text = "Last key: —";
            UpdateCounter();
        }

        string Summary()
        {
            int n = defs.Count(d => d.Tested);
            var s = n + " keys pressed and detected";
            if (otherKeys.Count > 0) s += ", plus " + otherKeys.Count + " media/Fn keys";
            return s;
        }
    }
}
