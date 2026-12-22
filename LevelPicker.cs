// The pop-up where the user picks the Light or the Heavy test: two cards, each with an icon, the time it takes
// and what it runs. It opens over the blurred app (MainWindow.ShowPopup).
// Mouse: click a card to pick it (double-click starts it). Keyboard: Left / Right pick, Enter starts, Esc closes.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PCVerdict
{
    // One card of the pop-up.
    class LevelChoice
    {
        public TestLevel Level;
        public string Name, Icon, Time, About, Note;
        public SolidColorBrush Color;
        public readonly List<KeyValuePair<string, string>> Lines = new List<KeyValuePair<string, string>>(); // icon, text

        public void Add(string icon, string text) { Lines.Add(new KeyValuePair<string, string>(icon, text)); }
    }

    class LevelPicker
    {
        readonly LevelChoice[] choices;
        readonly Button[] cards;
        readonly Border[] marks;
        readonly Button start, cancel, close;
        readonly string verb;
        readonly FrameworkElement view;
        readonly TaskCompletionSource<TestLevel> done = new TaskCompletionSource<TestLevel>();
        int selected;

        // Shows the pop-up; the task ends with the level picked, or null if the user closed it.
        // verb is the start button's first word: "Start", "Continue" or "Run".
        public static Task<TestLevel> Ask(string title, string subtitle, string verb, LevelChoice[] choices, TestLevel initial)
        {
            var p = new LevelPicker(title, subtitle, verb, choices, initial);
            App.Main.ShowPopup(p.view, () => p.Finish(null));
            return p.done.Task;
        }

        LevelPicker(string title, string subtitle, string verb, LevelChoice[] choices, TestLevel initial)
        {
            this.choices = choices;
            this.verb = verb;
            var root = new StackPanel();

            // title, and a close button
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var titles = new StackPanel();
            titles.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = T.Text, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(subtitle))
                titles.Children.Add(new TextBlock { Text = subtitle, FontSize = 13, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });
            head.Children.Add(titles);
            close = Ui.Btn("✕", "BtnSmall");
            close.ToolTip = "Close (Esc)";
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Margin = new Thickness(16, 0, 0, 0);
            close.Click += (s, e) => Finish(null);
            AutomationProperties.SetName(close, "Close");
            Grid.SetColumn(close, 1);
            head.Children.Add(close);
            root.Children.Add(head);

            // the cards (same size, side by side)
            var grid = new UniformGrid { Columns = choices.Length, Margin = new Thickness(-8, 22, -8, 0) };
            cards = new Button[choices.Length];
            marks = new Border[choices.Length];
            for (int i = 0; i < choices.Length; i++)
            {
                int idx = i;
                var card = MakeCard(choices[i], out marks[i]);
                card.Margin = new Thickness(8, 0, 8, 0);
                card.Click += (s, e) => Select(idx);
                card.MouseDoubleClick += (s, e) => { Select(idx); Finish(choices[idx].Level); };
                cards[i] = card;
                grid.Children.Add(card);
            }
            root.Children.Add(grid);

            // footer
            var foot = new Grid { Margin = new Thickness(0, 22, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.Children.Add(new TextBlock
            {
                Text = "You can stop either test at any time and continue later.", FontSize = 12, Foreground = T.Faint,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0)
            });
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            cancel = Ui.Btn("Cancel");
            cancel.Margin = new Thickness(0); // (the style's bottom margin would make the start button, next to it, taller)
            cancel.Click += (s, e) => Finish(null);
            start = Ui.Primary("");
            start.Margin = new Thickness(10, 0, 0, 0);
            start.Click += (s, e) => Finish(choices[selected].Level);
            btns.Children.Add(cancel);
            btns.Children.Add(start);
            Grid.SetColumn(btns, 1);
            foot.Children.Add(btns);
            root.Children.Add(foot);

            view = Frame(root, choices.Length > 1 ? 760 : 420);
            view.PreviewKeyDown += OnKey;
            int first = Array.FindIndex(choices, c => c.Level == initial);
            Select(first < 0 ? 0 : first);
        }

        // A soft shadow under a rounded panel. The shadow is a separate layer, so the text stays sharp.
        // (Also used by the exit prompt.)
        public static FrameworkElement Frame(UIElement content, double width)
        {
            var g = new Grid { Width = width };
            g.Children.Add(new Border
            {
                Background = T.Card, CornerRadius = new CornerRadius(18),
                Effect = new DropShadowEffect { BlurRadius = 50, ShadowDepth = 12, Direction = 270, Opacity = 0.6, Color = Colors.Black }
            });
            g.Children.Add(new Border
            {
                Background = T.Card, BorderBrush = Ui.B("#2C3858"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18),
                Padding = new Thickness(28, 24, 28, 22), Child = content
            });
            return g;
        }

        static Button MakeCard(LevelChoice c, out Border mark)
        {
            var sp = new StackPanel();

            // big icon, and the round mark that shows which card is picked
            var top = new Grid();
            var tile = Ui.IconTile(c.Icon, c.Color, 56);
            tile.HorizontalAlignment = HorizontalAlignment.Left;
            Ui.IconPath((FrameworkElement)tile.Child).StrokeThickness = 1.8;
            top.Children.Add(tile);
            var check = Ui.Icon(Icons.Check, T.Bg, 14);
            Ui.IconPath(check).StrokeThickness = 3.2;
            mark = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = check
            };
            top.Children.Add(mark);
            sp.Children.Add(top);

            sp.Children.Add(new TextBlock { Text = c.Name, FontSize = 19, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = T.Text, Margin = new Thickness(0, 14, 0, 0) });
            sp.Children.Add(new TextBlock { Text = c.Time, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = c.Color, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
            // (room for two lines, so the lists of both cards start at the same height)
            if (c.About != null)
                sp.Children.Add(new TextBlock { Text = c.About, FontSize = 12.5, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), MinHeight = 34 });
            sp.Children.Add(new Border { Height = 1, Background = Ui.Alpha(T.Text, 26), Margin = new Thickness(0, 12, 0, 12) });

            // what it runs, one line per test
            foreach (var l in c.Lines)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var ic = Ui.Icon(l.Key, T.Muted, 16);
                ic.VerticalAlignment = VerticalAlignment.Top;
                ic.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(ic);
                var tx = new TextBlock { Text = l.Value, FontSize = 12.5, Foreground = Ui.B("#C9D1E3"), TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(tx, 1);
                row.Children.Add(tx);
                sp.Children.Add(row);
            }

            if (c.Note != null)
            {
                var ng = new Grid();
                ng.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ng.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var ni = Ui.Icon(Icons.Plug, c.Color, 15);
                ni.VerticalAlignment = VerticalAlignment.Top;
                ni.Margin = new Thickness(0, 0, 9, 0);
                ng.Children.Add(ni);
                var nt = new TextBlock { Text = c.Note, FontSize = 12, Foreground = Mix(c.Color, Colors.White, 0.35), TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(nt, 1);
                ng.Children.Add(nt);
                sp.Children.Add(new Border { Background = Ui.Alpha(c.Color, 24), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 6, 0, 0), Child = ng });
            }

            var b = new Button { Style = Ui.Style("CardBtn"), Content = sp };
            AutomationProperties.SetName(b, c.Name);
            return b;
        }

        void Select(int i)
        {
            selected = i;
            for (int k = 0; k < cards.Length; k++)
            {
                var c = choices[k];
                bool on = k == i;
                cards[k].BorderBrush = on ? c.Color : T.Line;
                cards[k].Background = on ? Mix(T.Card2, c.Color.Color, 0.11) : T.Card2;
                cards[k].Tag = on ? "focus" : null; // MainWindow focuses this one when the pop-up opens
                marks[k].Background = on ? c.Color : Brushes.Transparent;
                marks[k].BorderBrush = on ? c.Color : T.Faint;
                marks[k].Child.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            }
            start.Content = "▶  " + verb + " " + choices[i].Name.ToLowerInvariant();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            var focused = Keyboard.FocusedElement as Button;
            int fi = Array.IndexOf(cards, focused);
            if (e.Key == Key.Left || e.Key == Key.Right)
            {
                if (focused != null && fi < 0) return; // on the footer buttons: normal arrow-key moves
                int n = Math.Max(0, Math.Min(cards.Length - 1, (fi >= 0 ? fi : selected) + (e.Key == Key.Right ? 1 : -1)));
                Select(n);
                cards[n].Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (focused == cancel || focused == close) return; // Enter presses that button
                if (fi >= 0) Select(fi);
                Finish(choices[selected].Level);
                e.Handled = true;
            }
        }

        void Finish(TestLevel level)
        {
            if (done.Task.IsCompleted) return;
            App.Main.ClosePopup();
            done.TrySetResult(level);
        }

        static SolidColorBrush Mix(SolidColorBrush a, Color b, double t)
        {
            var c = a.Color;
            var r = new SolidColorBrush(Color.FromRgb((byte)(c.R + (b.R - c.R) * t), (byte)(c.G + (b.G - c.G) * t), (byte)(c.B + (b.B - c.B) * t)));
            r.Freeze();
            return r;
        }
    }
}
