// Report page and report files: PDF (A4 pages), PNG (one long image), web page, and printing.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PCVerdict
{
    // Colors for paper.
    static class RT
    {
        public static readonly SolidColorBrush Ink = Ui.B("#0F172A"), Sub = Ui.B("#475569"), Faint = Ui.B("#94A3B8"),
            Line = Ui.B("#E2E8F0"), Paper = Ui.B("#FFFFFF"), CardBg = Ui.B("#F8FAFC"),
            Accent = Ui.B("#4F46E5"), Good = Ui.B("#059669"), Warn = Ui.B("#D97706"), Bad = Ui.B("#DC2626"), Gray = Ui.B("#94A3B8");

        public static SolidColorBrush Status(TestStatus s)
        {
            switch (s)
            {
                case TestStatus.Pass: return Good;
                case TestStatus.Warn: return Warn;
                case TestStatus.Fail: return Bad;
                case TestStatus.Running: return Accent;
                default: return Gray;
            }
        }

        // The app's dark-theme colors turned into their paper versions.
        public static SolidColorBrush FromDark(SolidColorBrush c)
        {
            if (c == T.Good) return Good;
            if (c == T.Warn) return Warn;
            if (c == T.Bad) return Bad;
            if (c == T.Accent) return Accent;
            return Sub;
        }
    }

    class ReportBuilder
    {
        public const double PageW = 794, PageH = 1123, M = 46;
        public static double ContentW { get { return PageW - 2 * M; } }

        class Block
        {
            public FrameworkElement El;
            public bool KeepWithNext;
            public Func<FrameworkElement> Header; // repeated at the top of a new page (table header)
        }

        readonly List<Section> sections;
        public readonly string Model, Serial, Date;

        public ReportBuilder(List<Section> sections)
        {
            this.sections = sections ?? new List<Section>();
            Model = Facts.Model(this.sections);
            Serial = Facts.Serial(this.sections);
            Date = DateTime.Now.ToString("d MMMM yyyy, HH:mm");
        }

        static TextBlock Tb(string text, double size, Brush color, FontWeight? weight = null)
        {
            var t = new TextBlock { Text = text ?? "", FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap, FontFamily = T.Font };
            if (weight.HasValue) t.FontWeight = weight.Value;
            return t;
        }

        List<Block> Blocks()
        {
            var b = new List<Block>();
            b.Add(new Block { El = Hero() });
            b.Add(new Block { El = Summary() });
            b.Add(new Block { El = Heading("Device"), KeepWithNext = true });
            b.Add(new Block { El = Device() });
            b.Add(new Block { El = Heading("Test results"), KeepWithNext = true });
            b.Add(new Block { El = ResultHeader(), KeepWithNext = true });
            int n = 0;
            foreach (var t in Results.Items)
            {
                n++;
                b.Add(new Block { El = ResultRow(n, t), Header = ResultHeader });
            }
            var secs = sections.Where(s => s.Items.Count > 0).ToList();
            if (secs.Count > 0) b.Add(new Block { El = Heading("Hardware details"), KeepWithNext = true });
            for (int i = 0; i < secs.Count; i += 2)
                b.Add(new Block { El = Pair(secs[i], i + 1 < secs.Count ? secs[i + 1] : null) });
            b.Add(new Block { El = Note() });
            return b;
        }

        FrameworkElement Hero()
        {
            var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x43, 0x38, 0xCA), 0));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x6D, 0x28, 0xD9), 0.6));
            bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x0E, 0x74, 0x90), 1));
            bg.Freeze();
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            left.Children.Add(Tb("DEVICE TEST REPORT", 10.5, Ui.B("#C7D2FE"), FontWeights.Bold));
            var title = Tb(Model, 26, Brushes.White, FontWeights.SemiBold);
            title.Margin = new Thickness(0, 6, 0, 4);
            left.Children.Add(title);
            left.Children.Add(Tb((Serial != "" ? "Serial number " + Serial + "     " : "") + "Tested " + Date, 12, Ui.B("#E0E7FF")));
            g.Children.Add(left);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 0, 0, 0) };
            var logo = Logo.Element(40);
            logo.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(logo);
            var app = Tb(App.Name, 10.5, Ui.B("#E0E7FF"));
            app.Margin = new Thickness(0, 6, 0, 0);
            app.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(app);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            return new Border { Background = bg, CornerRadius = new CornerRadius(14), Padding = new Thickness(26, 22, 22, 22), Margin = new Thickness(0, 0, 0, 14), Child = g };
        }

        FrameworkElement Summary()
        {
            SolidColorBrush dark;
            var verdict = Results.Verdict(out dark);
            var c = RT.FromDark(dark);
            int total = Results.Items.Count, pass = Results.Count(TestStatus.Pass), warn = Results.Count(TestStatus.Warn),
                fail = Results.Count(TestStatus.Fail), na = Results.Count(TestStatus.Skipped), todo = Results.NotDone;
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var ring = Ui.Ring(total == 0 ? 0 : (double)pass / total, c, 92, pass + "/" + total, "passed", RT.Line, RT.Ink, RT.Sub);
            ring.Margin = new Thickness(0, 0, 22, 0);
            g.Children.Add(ring);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Tb(verdict, 21, c, FontWeights.SemiBold));
            var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            chips.Children.Add(Chip(pass, "passed", RT.Good));
            chips.Children.Add(Chip(warn, warn == 1 ? "warning" : "warnings", RT.Warn));
            chips.Children.Add(Chip(fail, "failed", RT.Bad));
            if (na > 0) chips.Children.Add(Chip(na, "not applicable", RT.Gray));
            chips.Children.Add(Chip(todo, "not tested", RT.Gray));
            sp.Children.Add(chips);
            if (Results.LevelText != "")
            {
                var lvl = Tb("Automatic checks: " + Results.LevelText, 12, RT.Sub);
                lvl.Margin = new Thickness(0, 4, 0, 0);
                sp.Children.Add(lvl);
            }
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            return new Border { Background = RT.CardBg, BorderBrush = RT.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(20, 16, 20, 16), Child = g };
        }

        static FrameworkElement Chip(int n, string label, SolidColorBrush color)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 4) };
            sp.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            var t = Tb(n + " " + label, 12, RT.Sub);
            t.TextWrapping = TextWrapping.NoWrap;
            sp.Children.Add(t);
            return sp;
        }

        static FrameworkElement Heading(string text)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 20, 0, 10) };
            sp.Children.Add(Tb(text, 15, RT.Ink, FontWeights.SemiBold));
            sp.Children.Add(new Border { Height = 2.5, Width = 34, Background = RT.Accent, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 0), CornerRadius = new CornerRadius(1) });
            return sp;
        }

        FrameworkElement Device()
        {
            var specs = new List<string[]>();
            specs.Add(new[] { "Model", Model, Serial != "" ? "Serial " + Serial : "" });
            specs.Add(new[] { "Processor", Facts.CpuName(sections), Facts.CpuSub(sections) });
            specs.Add(new[] { "Memory", Facts.Ram(sections), Facts.RamSub(sections) });
            specs.Add(new[] { "Graphics", Facts.GpuName(sections), Facts.GpuSub(sections) });
            specs.Add(new[] { "Storage", Facts.Disk(sections), Facts.DiskSub(sections) });
            specs.Add(new[] { "Display", Facts.Screen(sections), Facts.ScreenSub(sections) });
            specs.Add(new[] { "Battery", Facts.Battery(sections), Facts.BatterySub(sections) });
            var win = Results.Get("windows");
            specs.Add(new[] { "Windows", Facts.Windows(sections), win.Status == TestStatus.Pass ? "Activated" : win.Status == TestStatus.Fail ? "Not activated" : "" });

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < specs.Count; i++)
            {
                if (i % 2 == 0) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var sp = new StackPanel();
                sp.Children.Add(Tb(specs[i][0].ToUpperInvariant(), 9.5, RT.Faint, FontWeights.Bold));
                var v = Tb(string.IsNullOrEmpty(specs[i][1]) ? "—" : specs[i][1], 12.5, RT.Ink, FontWeights.SemiBold);
                v.Margin = new Thickness(0, 3, 0, 0);
                sp.Children.Add(v);
                if (!string.IsNullOrEmpty(specs[i][2])) sp.Children.Add(Tb(specs[i][2], 11, RT.Sub));
                var cell = new Border
                {
                    Child = sp, Padding = new Thickness(14, 10, 14, 10),
                    BorderBrush = RT.Line,
                    BorderThickness = new Thickness(i % 2 == 1 ? 1 : 0, i >= 2 ? 1 : 0, 0, 0)
                };
                Grid.SetRow(cell, i / 2);
                Grid.SetColumn(cell, i % 2);
                g.Children.Add(cell);
            }
            return new Border { BorderBrush = RT.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = g, Background = RT.Paper };
        }

        static Grid ResultGrid()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return g;
        }

        static FrameworkElement ResultHeader()
        {
            var g = ResultGrid();
            string[] h = { "#", "CHECK", "RESULT", "DETAILS" };
            for (int i = 0; i < 4; i++)
            {
                var t = Tb(h[i], 9.5, RT.Faint, FontWeights.Bold);
                Grid.SetColumn(t, i);
                g.Children.Add(t);
            }
            return new Border { Child = g, Padding = new Thickness(4, 0, 4, 7), BorderBrush = RT.Line, BorderThickness = new Thickness(0, 0, 0, 1.5) };
        }

        static FrameworkElement ResultRow(int n, TestItem t)
        {
            var g = ResultGrid();
            var num = Tb(n.ToString(), 11, RT.Faint);
            g.Children.Add(num);
            var name = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            name.Children.Add(Tb(t.Name, 12, RT.Ink, FontWeights.SemiBold));
            name.Children.Add(Tb(t.Auto ? "Automatic" : "Manual", 10, RT.Faint));
            Grid.SetColumn(name, 1);
            g.Children.Add(name);
            var c = RT.Status(t.Status);
            var pill = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), Background = Ui.Alpha(c, 0x22),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                Child = Tb(Ui.StatusText(t.Status), 9.5, c, FontWeights.Bold)
            };
            Grid.SetColumn(pill, 2);
            g.Children.Add(pill);
            var detail = Tb(t.Detail == "" ? (t.Status == TestStatus.NotRun ? "—" : "") : t.Detail, 11, RT.Sub);
            Grid.SetColumn(detail, 3);
            g.Children.Add(detail);
            return new Border { Child = g, Padding = new Thickness(4, 8, 4, 8), BorderBrush = RT.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
        }

        static FrameworkElement SectionCard(Section s)
        {
            var sp = new StackPanel();
            var title = Tb(s.Title, 12, RT.Accent, FontWeights.SemiBold);
            title.Margin = new Thickness(0, 0, 0, 6);
            sp.Children.Add(title);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int r = 0;
            foreach (var kv in s.Items)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = Tb(kv.Key, 10, RT.Sub);
                k.Margin = new Thickness(0, 2, 8, 2);
                var v = Tb(kv.Value, 10, RT.Ink);
                v.Margin = new Thickness(0, 2, 0, 2);
                Grid.SetRow(k, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                g.Children.Add(k); g.Children.Add(v);
                r++;
            }
            sp.Children.Add(g);
            return new Border { Background = RT.CardBg, BorderBrush = RT.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Child = sp };
        }

        static FrameworkElement Pair(Section a, Section b)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(SectionCard(a));
            if (b != null)
            {
                var cb = SectionCard(b);
                Grid.SetColumn(cb, 2);
                g.Children.Add(cb);
            }
            return g;
        }

        FrameworkElement Note()
        {
            var t = Tb("Automatic results were measured by the app on this computer. Manual results were judged by the person who ran the test. " +
                       "Created with " + App.Name + " on " + Date + ".", 10, RT.Faint);
            t.Margin = new Thickness(0, 14, 0, 0);
            return t;
        }

        // A4 pages.
        public List<FrameworkElement> Pages()
        {
            var blocks = Blocks();
            var inf = new Size(ContentW, double.PositiveInfinity);
            foreach (var b in blocks) b.El.Measure(inf);
            const double footerH = 34, headerH = 32;
            var pages = new List<List<FrameworkElement>>();
            var cur = new List<FrameworkElement>();
            double used = 0;
            bool first = true;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                double h = b.El.DesiredSize.Height, need = h;
                int j = i;
                while (blocks[j].KeepWithNext && j + 1 < blocks.Count) { j++; need += blocks[j].El.DesiredSize.Height; }
                double avail = PageH - 2 * M - footerH - (first ? 0 : headerH);
                if (used > 0 && used + need > avail)
                {
                    pages.Add(cur);
                    cur = new List<FrameworkElement>();
                    used = 0;
                    first = false;
                    if (b.Header != null)
                    {
                        var hd = b.Header();
                        hd.Measure(inf);
                        cur.Add(hd);
                        used += hd.DesiredSize.Height;
                    }
                }
                cur.Add(b.El);
                used += h;
            }
            if (cur.Count > 0) pages.Add(cur);
            var result = new List<FrameworkElement>();
            for (int p = 0; p < pages.Count; p++) result.Add(Compose(pages[p], p + 1, pages.Count));
            return result;
        }

        FrameworkElement Compose(List<FrameworkElement> items, int n, int count)
        {
            var g = new Grid { Width = PageW, Height = PageH, Background = RT.Paper };
            var sp = new StackPanel { Margin = new Thickness(M, n == 1 ? M : M + 32, M, 0), VerticalAlignment = VerticalAlignment.Top };
            foreach (var e in items) sp.Children.Add(e);
            g.Children.Add(sp);
            if (n > 1)
            {
                var head = new DockPanel { Margin = new Thickness(M, M - 10, M, 0), VerticalAlignment = VerticalAlignment.Top };
                var d = Tb(Date, 10, RT.Faint);
                DockPanel.SetDock(d, Dock.Right);
                head.Children.Add(d);
                head.Children.Add(Tb("Device test report  ·  " + Model, 10, RT.Faint, FontWeights.SemiBold));
                g.Children.Add(new Border { Child = head, BorderBrush = RT.Line, BorderThickness = new Thickness(0, 0, 0, 1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 0, 0), Padding = new Thickness(0, 0, 0, 0) });
            }
            var foot = new DockPanel { Margin = new Thickness(M, 0, M, 26), VerticalAlignment = VerticalAlignment.Bottom };
            var pn = Tb("Page " + n + " of " + count, 10, RT.Faint);
            DockPanel.SetDock(pn, Dock.Right);
            foot.Children.Add(pn);
            foot.Children.Add(Tb(App.Name + "  ·  " + Model + (Serial != "" ? "  ·  " + Serial : ""), 10, RT.Faint));
            g.Children.Add(foot);
            return g;
        }

        // Everything on one long page (for the PNG image).
        public FrameworkElement Long()
        {
            var sp = new StackPanel { Margin = new Thickness(M, M, M, M - 10) };
            foreach (var b in Blocks()) sp.Children.Add(b.El);
            return new Border { Background = RT.Paper, Width = PageW, Child = sp };
        }
    }

    static class ReportExport
    {
        static BitmapSource Snap(FrameworkElement e, double w, double h, double scale)
        {
            e.Measure(new Size(w, h));
            e.Arrange(new Rect(0, 0, w, h));
            e.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(e);
            rtb.Freeze();
            return rtb;
        }

        public static void SavePdf(string path)
        {
            var rb = new ReportBuilder(SysInfo.Last);
            var images = rb.Pages().Select(p => Snap(p, ReportBuilder.PageW, ReportBuilder.PageH, 2)).ToList();
            Pdf.Write(path, images, "Device test report - " + rb.Model);
            Results.MarkSaved();
        }

        public static void SavePng(string path)
        {
            var el = new ReportBuilder(SysInfo.Last).Long();
            el.Measure(new Size(ReportBuilder.PageW, double.PositiveInfinity));
            double h = Math.Ceiling(el.DesiredSize.Height);
            double scale = h * 2 > 16000 ? 16000 / h : 2;
            var bmp = Snap(el, ReportBuilder.PageW, h, scale);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(path)) enc.Save(fs);
            Results.MarkSaved();
        }

        public static void SaveHtml(string path)
        {
            File.WriteAllText(path, HtmlReport.Build(SysInfo.Last ?? new List<Section>()), Encoding.UTF8);
            Results.MarkSaved();
        }

        public static void Print()
        {
            var dlg = new PrintDialog();
            if (dlg.ShowDialog() != true) return;
            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = new Size(ReportBuilder.PageW, ReportBuilder.PageH);
            foreach (var p in new ReportBuilder(SysInfo.Last).Pages())
            {
                var fp = new FixedPage { Width = ReportBuilder.PageW, Height = ReportBuilder.PageH };
                fp.Children.Add(p);
                var pc = new PageContent();
                ((IAddChild)pc).AddChild(fp);
                doc.Pages.Add(pc);
            }
            dlg.PrintDocument(doc.DocumentPaginator, "Device test report");
        }
    }

    // A small PDF writer: each page is one picture (the report page rendered at 192 dpi).
    static class Pdf
    {
        public static void Write(string path, List<BitmapSource> pages, string title)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                var offsets = new Dictionary<int, long>();
                Action<string> w = s => { var b = Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); };
                w("%PDF-1.4\n");
                fs.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 6);
                int n = pages.Count, objCount = 3 + 3 * n;
                offsets[1] = fs.Position;
                w("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                offsets[2] = fs.Position;
                w("2 0 obj\n<< /Type /Pages /Kids [" + string.Join(" ", Enumerable.Range(0, n).Select(i => (4 + 3 * i) + " 0 R")) + "] /Count " + n + " >>\nendobj\n");
                offsets[3] = fs.Position;
                w("3 0 obj\n<< /Title (" + Esc(title) + ") /Producer (" + Esc(App.Name) + ") /CreationDate (D:" +
                  DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ") >>\nendobj\n");
                for (int i = 0; i < n; i++)
                {
                    int pageObj = 4 + 3 * i, contentObj = pageObj + 1, imgObj = pageObj + 2;
                    var bmp = pages[i];
                    byte[] data = Zlib(Filtered(bmp));
                    offsets[pageObj] = fs.Position;
                    w(pageObj + " 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595.28 841.89] /Resources << /XObject << /Im0 " + imgObj +
                      " 0 R >> >> /Contents " + contentObj + " 0 R >>\nendobj\n");
                    const string content = "q\n595.28 0 0 841.89 0 0 cm\n/Im0 Do\nQ\n";
                    offsets[contentObj] = fs.Position;
                    w(contentObj + " 0 obj\n<< /Length " + content.Length + " >>\nstream\n" + content + "endstream\nendobj\n");
                    offsets[imgObj] = fs.Position;
                    w(imgObj + " 0 obj\n<< /Type /XObject /Subtype /Image /Width " + bmp.PixelWidth + " /Height " + bmp.PixelHeight +
                      " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns " +
                      bmp.PixelWidth + " >> /Length " + data.Length + " >>\nstream\n");
                    fs.Write(data, 0, data.Length);
                    w("\nendstream\nendobj\n");
                }
                long xref = fs.Position;
                w("xref\n0 " + (objCount + 1) + "\n0000000000 65535 f \n");
                for (int i = 1; i <= objCount; i++) w(offsets[i].ToString("D10") + " 00000 n \n");
                w("trailer\n<< /Size " + (objCount + 1) + " /Root 1 0 R /Info 3 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            }
        }

        static string Esc(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in s ?? "")
            {
                if (ch == '(' || ch == ')' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch >= 32 && ch < 127) sb.Append(ch);
                else if (ch == '·' || ch == '–' || ch == '—') sb.Append('-');
            }
            return sb.ToString();
        }

        // RGB rows, each with the PNG "Up" filter, which makes text pages compress much better.
        static byte[] Filtered(BitmapSource bmp)
        {
            int W = bmp.PixelWidth, H = bmp.PixelHeight, stride = W * 4;
            var px = new byte[stride * H];
            bmp.CopyPixels(px, stride, 0);
            var o = new byte[(W * 3 + 1) * H];
            int k = 0;
            for (int y = 0; y < H; y++)
            {
                o[k++] = 2;
                int row = y * stride, prev = row - stride;
                for (int x = 0; x < W; x++)
                {
                    int i = row + x * 4;
                    if (y == 0)
                    {
                        o[k++] = px[i + 2]; o[k++] = px[i + 1]; o[k++] = px[i];
                    }
                    else
                    {
                        int j = prev + x * 4;
                        o[k++] = (byte)(px[i + 2] - px[j + 2]);
                        o[k++] = (byte)(px[i + 1] - px[j + 1]);
                        o[k++] = (byte)(px[i] - px[j]);
                    }
                }
            }
            return o;
        }

        static byte[] Zlib(byte[] data)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0xDA);
                using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true)) ds.Write(data, 0, data.Length);
                uint a = 1, b = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    a = (a + data[i]) % 65521;
                    b = (b + a) % 65521;
                }
                uint adler = (b << 16) | a;
                ms.WriteByte((byte)(adler >> 24));
                ms.WriteByte((byte)(adler >> 16));
                ms.WriteByte((byte)(adler >> 8));
                ms.WriteByte((byte)adler);
                return ms.ToArray();
            }
        }
    }

    // ---------------------------------------------------------- Report page

    class ReportPage : Page
    {
        readonly StackPanel preview;
        readonly TextBlock info;
        bool building;

        public ReportPage() : base("report", "Report", "Device details and every test result, ready to share with a buyer.")
        {
            var pdf = Action("Save PDF", "BtnPrimary");
            pdf.Click += (s, e) => Save("pdf");
            var png = Action("Save image");
            png.Click += (s, e) => Save("png");
            var html = Action("Save web page");
            html.Click += (s, e) => Save("html");
            var print = Action("Print…");
            print.Click += (s, e) =>
            {
                try { ReportExport.Print(); }
                catch (Exception ex) { Ui.Message("Couldn't print", ex.Message); }
            };
            info = new TextBlock { FontSize = 12.5, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 8, 14) };
            Body.Children.Add(info);
            preview = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            Body.Children.Add(preview);
            // keep the preview current when a test finishes while the report is open
            var rebuild = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            rebuild.Tick += async (s, e) => { rebuild.Stop(); if (IsVisible) await Build(); };
            Results.Changed += t => { if (IsVisible) { rebuild.Stop(); rebuild.Start(); } };
        }

        public override async void OnShown()
        {
            await Build();
        }

        async Task Build()
        {
            if (building) return;
            building = true;
            try
            {
                preview.Children.Clear();
                info.Text = "Building the report…";
                await App.Main.Overview.EnsureLoaded();
                await Task.Delay(30);
                var pages = new ReportBuilder(SysInfo.Last).Pages();
                preview.Children.Clear();
                foreach (var p in pages)
                {
                    var frame = new Border
                    {
                        Child = p, Margin = new Thickness(0, 0, 0, 24),
                        Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 3, Opacity = 0.5, Color = Colors.Black }
                    };
                    preview.Children.Add(new Viewbox { Child = frame, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxWidth = 860 });
                }
                int todo = Results.NotDone;
                info.Text = "Preview: " + pages.Count + (pages.Count == 1 ? " page" : " pages") + " (A4). " +
                            (todo > 0 ? todo + " checks are not done yet; run them on the Full Test page for a complete report. " : "Every check has a result. ") +
                            "PDF = A4 pages for printing or sending.  Image = one long picture for chat apps.  Web page = opens in any browser.";
            }
            finally { building = false; }
        }

        // The exit prompt's "Save report…": the same as the Save PDF button.
        public async void AskSave()
        {
            await App.Main.Overview.EnsureLoaded();
            Save("pdf");
        }

        void Save(string kind)
        {
            var name = "Device-Report-" + App.SafeFileName(Facts.Model(SysInfo.Last)) + "-" + DateTime.Now.ToString("yyyy-MM-dd");
            var dlg = new SaveFileDialog
            {
                FileName = name + "." + kind,
                Filter = kind == "pdf" ? "PDF document (*.pdf)|*.pdf" : kind == "png" ? "PNG image (*.png)|*.png" : "Web page (*.html)|*.html",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };
            if (dlg.ShowDialog(App.Main) != true) return;
            try
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                if (kind == "pdf") ReportExport.SavePdf(dlg.FileName);
                else if (kind == "png") ReportExport.SavePng(dlg.FileName);
                else ReportExport.SaveHtml(dlg.FileName);
            }
            catch (Exception ex)
            {
                System.Windows.Input.Mouse.OverrideCursor = null;
                Ui.Message("Could not save", ex.Message);
                return;
            }
            finally { System.Windows.Input.Mouse.OverrideCursor = null; }
            int r = Ui.Ask("Report saved", dlg.FileName, "Open it", "Show in folder", "Close");
            if (r == 0) App.Open(dlg.FileName);
            else if (r == 1)
            {
                try { Process.Start("explorer.exe", "/select,\"" + dlg.FileName + "\""); } catch { }
            }
        }
    }

    // The same report as a web page.
    static class HtmlReport
    {
        static string E(string s) { return WebUtility.HtmlEncode(s ?? ""); }

        static string Hex(SolidColorBrush b)
        {
            return "#" + b.Color.R.ToString("X2") + b.Color.G.ToString("X2") + b.Color.B.ToString("X2");
        }

        public static string Build(List<Section> sections)
        {
            var sb = new StringBuilder();
            var model = Facts.Model(sections);
            var serial = Facts.Serial(sections);
            SolidColorBrush dark;
            var verdict = Results.Verdict(out dark);
            var vc = Hex(RT.FromDark(dark));
            int total = Results.Items.Count;

            sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Device test report - " + E(model) + "</title><style>");
            sb.Append("body{font-family:'Segoe UI',Arial,sans-serif;max-width:900px;margin:28px auto;padding:0 18px;color:#0F172A;background:#fff}");
            sb.Append(".hero{border-radius:14px;padding:24px 26px;color:#fff;background:linear-gradient(135deg,#4338CA,#6D28D9 60%,#0E7490)}");
            sb.Append(".hero small{letter-spacing:.08em;font-weight:700;color:#C7D2FE}.hero h1{margin:6px 0 4px;font-size:28px;font-weight:600}.hero p{margin:0;color:#E0E7FF;font-size:13px}");
            sb.Append(".card{border:1px solid #E2E8F0;border-radius:12px;padding:16px 20px;margin-top:14px;background:#F8FAFC}");
            sb.Append("h2{font-size:16px;margin:28px 0 10px}h2:after{content:'';display:block;width:34px;height:3px;background:#4F46E5;margin-top:6px;border-radius:2px}");
            sb.Append("table{border-collapse:collapse;width:100%}td,th{padding:8px 6px;border-bottom:1px solid #E2E8F0;text-align:left;vertical-align:top;font-size:13px}");
            sb.Append("th{font-size:11px;color:#94A3B8;letter-spacing:.05em}.k{color:#475569;width:190px}.pill{font-weight:700;font-size:11px;padding:2px 9px;border-radius:10px;white-space:nowrap}");
            sb.Append(".grid{display:grid;grid-template-columns:1fr 1fr;gap:12px}@media(max-width:700px){.grid{grid-template-columns:1fr}}h3{margin:0 0 6px;font-size:13px;color:#4F46E5}.muted{color:#94A3B8;font-size:12px}");
            sb.Append("@media print{.hero,.pill{-webkit-print-color-adjust:exact;print-color-adjust:exact}}</style></head><body>");

            sb.Append("<div class=\"hero\"><div style=\"float:right;text-align:right;font-size:11px;color:#E0E7FF;margin-left:16px\">" + Logo.Svg(40) +
                      "<div style=\"margin-top:4px\">" + E(App.Name) + "</div></div><small>DEVICE TEST REPORT</small><h1>" + E(model) + "</h1><p>" + (serial != "" ? "Serial number " + E(serial) + " &nbsp;·&nbsp; " : "") +
                      "Tested " + E(DateTime.Now.ToString("d MMMM yyyy, HH:mm")) + "</p></div>");
            sb.Append("<div class=\"card\"><div style=\"font-size:22px;font-weight:600;color:" + vc + "\">" + E(verdict) + "</div><div style=\"color:#475569;margin-top:6px\">" +
                      Results.Count(TestStatus.Pass) + " passed · " + Results.Count(TestStatus.Warn) + " warnings · " + Results.Count(TestStatus.Fail) + " failed · " +
                      Results.NotDone + " not tested · " + total + " checks in total</div>" +
                      (Results.LevelText != "" ? "<div class=\"muted\" style=\"margin-top:4px\">Automatic checks: " + E(Results.LevelText) + "</div>" : "") + "</div>");

            sb.Append("<h2>Device</h2><table>");
            Action<string, string> row = (k, v) => { if (!string.IsNullOrWhiteSpace(v)) sb.Append("<tr><td class=\"k\">" + E(k) + "</td><td>" + E(v) + "</td></tr>"); };
            row("Model", model);
            row("Serial number", serial);
            row("Processor", Facts.CpuName(sections) + " · " + Facts.CpuSub(sections));
            row("Memory", Facts.Ram(sections) + " · " + Facts.RamSub(sections));
            row("Graphics", Facts.GpuName(sections) + " · " + Facts.GpuSub(sections));
            row("Storage", Facts.Disk(sections) + " · " + Facts.DiskSub(sections));
            row("Display", Facts.Screen(sections) + " · " + Facts.ScreenSub(sections));
            row("Battery", Facts.Battery(sections) + " · " + Facts.BatterySub(sections));
            row("Windows", Facts.Windows(sections));
            sb.Append("</table>");

            sb.Append("<h2>Test results</h2><table><tr><th>#</th><th>CHECK</th><th>RESULT</th><th>DETAILS</th></tr>");
            int n = 0;
            foreach (var t in Results.Items)
            {
                n++;
                var c = Hex(RT.Status(t.Status));
                sb.Append("<tr><td class=\"muted\">" + n + "</td><td><b>" + E(t.Name) + "</b><br><span class=\"muted\">" + (t.Auto ? "Automatic" : "Manual") + "</span></td>");
                sb.Append("<td><span class=\"pill\" style=\"color:" + c + ";background:" + c + "22\">" + E(Ui.StatusText(t.Status)) + "</span></td>");
                sb.Append("<td style=\"color:#475569\">" + E(t.Detail) + "</td></tr>");
            }
            sb.Append("</table>");

            sb.Append("<h2>Hardware details</h2><div class=\"grid\">");
            foreach (var s in sections)
            {
                if (s.Items.Count == 0) continue;
                sb.Append("<div class=\"card\" style=\"margin:0\"><h3>" + E(s.Title) + "</h3><table>");
                foreach (var kv in s.Items) sb.Append("<tr><td class=\"k\" style=\"width:120px;font-size:12px\">" + E(kv.Key) + "</td><td style=\"font-size:12px\">" + E(kv.Value) + "</td></tr>");
                sb.Append("</table></div>");
            }
            sb.Append("</div><p class=\"muted\" style=\"margin-top:24px\">Automatic results were measured by the app on this computer. Manual results were judged by the person who ran the test. Created with " + E(App.Name) + ".</p>");
            sb.Append("</body></html>");
            return sb.ToString();
        }
    }
}
