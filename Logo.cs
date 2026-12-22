// The PC Verdict logo: a violet tile with a screen and a heartbeat line. The app draws it in the sidebar and
// on the report; tools\make-icon.ps1 turns the same drawing into PCVerdict.ico and the PNG logos.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PCVerdict
{
    static class Logo
    {
        public static readonly Color Violet = Color.FromRgb(0x7C, 0x3A, 0xED);
        public static readonly Color Pulse = Color.FromRgb(0x67, 0xE8, 0xF9);

        // Drawn on a 110 x 110 grid. bold > 1 thickens the lines so they stay visible at small sizes.
        public static DrawingGroup Drawing(double bold = 1)
        {
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Violet), null, new RectangleGeometry(new Rect(0, 0, 110, 110), 24, 24)));
            var white = new Pen(Brushes.White, 5 * bold) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            g.Children.Add(new GeometryDrawing(null, white, new RectangleGeometry(new Rect(18, 22, 74, 50), 5, 5)));      // screen
            g.Children.Add(new GeometryDrawing(null, white, Geometry.Parse("M55,72 V84 M40,86 H70")));                    // stand
            var pulse = new Pen(new SolidColorBrush(Pulse), 4.5 * bold) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            g.Children.Add(new GeometryDrawing(null, pulse, Geometry.Parse("M26,48 H38 L45,34 L53,62 L61,40 L67,48 H84"))); // heartbeat
            g.Freeze();
            return g;
        }

        // The same logo as SVG markup, for the web page report.
        public static string Svg(int size)
        {
            return "<svg width=\"" + size + "\" height=\"" + size + "\" viewBox=\"0 0 110 110\" xmlns=\"http://www.w3.org/2000/svg\" role=\"img\" aria-label=\"PC Verdict\">" +
                   "<rect width=\"110\" height=\"110\" rx=\"24\" fill=\"#7C3AED\"/><g fill=\"none\" stroke-linecap=\"round\" stroke-linejoin=\"round\">" +
                   "<rect x=\"18\" y=\"22\" width=\"74\" height=\"50\" rx=\"5\" stroke=\"#fff\" stroke-width=\"5\"/>" +
                   "<path d=\"M55 72V84M40 86H70\" stroke=\"#fff\" stroke-width=\"5\"/>" +
                   "<path d=\"M26 48H38L45 34L53 62L61 40L67 48H84\" stroke=\"#67E8F9\" stroke-width=\"4.5\"/></g></svg>";
        }

        // The logo as an element of the given size (in pixels).
        public static FrameworkElement Element(double size)
        {
            var img = new DrawingImage(Drawing(size < 30 ? 1.3 : 1));
            img.Freeze();
            return new Image { Source = img, Width = size, Height = size, SnapsToDevicePixels = true };
        }
    }
}
