using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SingleDwg
{
    /// <summary>Draws the button icon: a plain black-and-white page with a folded corner and "DWG" on it.</summary>
    internal static class Icons
    {
        public static BitmapSource Create(int size, Color accent, string label = "DWG")
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                double u = size / 32.0;
                var outline = new Pen(Brushes.Black, 1.5 * u);
                const double left = 5, top = 2, right = 27, bottom = 30, fold = 8;

                var page = new StreamGeometry();
                using (StreamGeometryContext g = page.Open())
                {
                    g.BeginFigure(new Point(left * u, top * u), true, true);
                    g.LineTo(new Point((right - fold) * u, top * u), true, false);
                    g.LineTo(new Point(right * u, (top + fold) * u), true, false);
                    g.LineTo(new Point(right * u, bottom * u), true, false);
                    g.LineTo(new Point(left * u, bottom * u), true, false);
                }
                dc.DrawGeometry(Brushes.White, outline, page);

                var flap = new StreamGeometry();
                using (StreamGeometryContext g = flap.Open())
                {
                    g.BeginFigure(new Point((right - fold) * u, top * u), true, true);
                    g.LineTo(new Point(right * u, (top + fold) * u), true, false);
                    g.LineTo(new Point((right - fold) * u, (top + fold) * u), true, false);
                }
                dc.DrawGeometry(Brushes.White, outline, flap);

                var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
                double fontSize = (label.Length <= 3 ? 8 : 6) * u;
                var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.Black, 1.0);
                dc.DrawText(text, new Point((left + right) / 2 * u - text.Width / 2, (top + fold + bottom) / 2 * u - text.Height / 2));
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
