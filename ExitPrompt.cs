// The pop-up that asks before PC Verdict closes (the title bar's X, Alt+F4, the taskbar's "Close window"). It opens
// over the blurred app like the other pop-ups (MainWindow.ShowPopup) and says what closing would lose: a test that's
// still running, or results that aren't saved in a report yet (then a button saves the report first).
// Keyboard: Enter exits, Esc stays. A click outside the pop-up stays too.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PCVerdict
{
    static class ExitPrompt
    {
        static FrameworkElement view;

        public static void Show(Action exit)
        {
            var main = App.Main;
            if (main.IsPopup(view)) return;          // already asking
            if (main.PopupOpen) main.CancelPopup();  // e.g. the Light / Heavy picker: closed as if cancelled

            int running = Results.Items.Count(i => i.Status == TestStatus.Running);
            int done = Results.Items.Count(i => i.Status == TestStatus.Pass || i.Status == TestStatus.Warn || i.Status == TestStatus.Fail);
            bool unsaved = done > 0 && !Results.Saved;
            string text;
            if (running > 0)
                text = "A test is still running: exiting stops it." + (unsaved ? " Results that aren't saved in a report are lost." : "");
            else if (unsaved)
                text = (done == 1 ? "1 test result isn't" : done + " test results aren't") + " saved in a report yet. They're lost when the app closes.";
            else if (done > 0)
                text = "Your results are saved in a report.";
            else
                text = "Are you sure you want to close the app?";

            var root = new StackPanel();

            // icon (a warning when something would be lost), title and what closing means
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement icon = running > 0 || unsaved ? (FrameworkElement)Ui.IconTile(Icons.Warn, T.Warn, 48) : Logo.Element(48);
            icon.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(icon);
            var titles = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            titles.Children.Add(new TextBlock { Text = "Exit " + App.Name + "?", FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = T.Display, Foreground = T.Text, TextWrapping = TextWrapping.Wrap });
            titles.Children.Add(new TextBlock { Text = text, FontSize = 13, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            Grid.SetColumn(titles, 1);
            head.Children.Add(titles);
            root.Children.Add(head);

            // buttons: Save report… on the left (only when there's something to save), Cancel and Exit on the right
            var foot = new Grid { Margin = new Thickness(0, 24, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (unsaved)
            {
                var save = Ui.Btn("Save report…");
                save.Margin = new Thickness(0);
                save.HorizontalAlignment = HorizontalAlignment.Left;
                save.ToolTip = "Opens the report and saves it as a PDF. The app stays open.";
                save.Click += (s, e) => { main.ClosePopup(); main.ShowPage("report"); main.Report.AskSave(); };
                foot.Children.Add(save);
            }
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var stay = Ui.Btn("Cancel");
            stay.Margin = new Thickness(0); // (the style's bottom margin would make Exit, next to it, taller)
            stay.Click += (s, e) => main.ClosePopup();
            var go = Ui.Primary("Exit");
            go.Margin = new Thickness(10, 0, 0, 0);
            go.Tag = "focus"; // focused when the pop-up opens, so Enter exits
            go.Click += (s, e) => { main.ClosePopup(); exit(); };
            btns.Children.Add(stay);
            btns.Children.Add(go);
            Grid.SetColumn(btns, 1);
            foot.Children.Add(btns);
            root.Children.Add(foot);

            view = LevelPicker.Frame(root, 470);
            AutomationProperties.SetName(view, "Exit " + App.Name);
            main.ShowPopup(view, main.ClosePopup);
        }
    }
}
