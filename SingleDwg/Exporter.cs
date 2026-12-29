using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Autodesk.Revit.DB;
using Bitmap = System.Drawing.Bitmap;
using Rectangle = System.Drawing.Rectangle;

namespace SingleDwg
{
    /// <summary>Saves one sheet as a single DWG with its views and images inside it.</summary>
    internal static class Exporter
    {
        public static void Export(Document doc, View sheet, string target, DWGExportOptions options, Func<dynamic> autocad)
        {
            string temp = Path.Combine(Path.GetTempPath(), "SingleDwg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                Log.Write("---- " + sheet.Name + " ----");
                Log.Time("Revit DWG export", () => doc.Export(temp, "sheet", new List<ElementId> { sheet.Id }, options));
                string[] drawings = Directory.GetFiles(temp, "*.dwg");
                if (drawings.Length != 1) throw new InvalidOperationException("Revit did not produce one DWG file.");

                // AutoCAD is needed only when the sheet has linked images or shaded views.
                bool linked = Directory.GetFiles(temp).Any(f => !new[] { ".dwg", ".pcp" }.Contains(Path.GetExtension(f).ToLowerInvariant()));
                var pictures = Log.Time("Shaded view photos", () => ShadedViews(doc, sheet, temp));
                if (linked || pictures.Count > 0)
                {
                    dynamic acad = Log.Time("AutoCAD start/connect", autocad);
                    // Not wrapped in Log.Time: a dynamic argument makes the C# compiler treat the whole call as
                    // dynamically-typed instead of void, which crashes trying to capture a return value that doesn't exist.
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    AutoCad.Embed(acad, drawings[0], linked, pictures);
                    Log.Write("AutoCAD embed: " + watch.Elapsed.TotalSeconds.ToString("F1") + "s");
                }

                // Right after AutoCAD closes the file, antivirus or the filesystem can briefly hold a lock on it.
                Log.Time("Copy to target", () =>
                {
                    for (int attempt = 0; ; attempt++)
                    {
                        try { File.Copy(drawings[0], target, true); return; }
                        catch (IOException) when (attempt < 10) { Thread.Sleep(300); }
                    }
                });
            }
            catch (Exception e)
            {
                Log.Write("FAILED: " + e);
                throw;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Revit's DWG export drops shading, so shaded views on a sheet are photographed from it.
        /// (A shaded view exported on its own, not on a sheet, keeps Revit's plain default: no shading in the DWG.)
        /// Returns (file, left, bottom, width) in inches on the sheet.</summary>
        private static List<(string File, double Left, double Bottom, double Width, double Height)> ShadedViews(Document doc, View view, string folder)
        {
            var result = new List<(string File, double Left, double Bottom, double Width, double Height)>();
            if (!(view is ViewSheet sheet)) return result;
            List<Viewport> shaded = sheet.GetAllViewports().Select(id => (Viewport)doc.GetElement(id)).Where(v => IsShaded((View)doc.GetElement(v.ViewId))).ToList();
            if (shaded.Count == 0) return result;

            BoundingBoxUV page = sheet.Outline;
            double width = page.Max.U - page.Min.U, height = page.Max.V - page.Min.V;
            var options = new ImageExportOptions
            {
                ExportRange = ExportRange.SetOfViews,
                FilePath = Path.Combine(folder, "picture"),
                HLRandWFViewsFileType = ImageFileType.PNG,
                ShadowViewsFileType = ImageFileType.PNG,
                ZoomType = ZoomFitType.FitToPage,
                FitDirection = width >= height ? FitDirectionType.Horizontal : FitDirectionType.Vertical,
                PixelSize = (int)Math.Min(5000, Math.Max(width, height) * 12 * 100)
            };
            options.SetViewsAndSheets(new List<ElementId> { sheet.Id });

            var app = doc.Application; // the picture uses the drawing-area colour, so make it white (paper)
            Color background = app.BackgroundColor;
            app.BackgroundColor = new Color(255, 255, 255);
            try { doc.ExportImage(options); }
            finally { app.BackgroundColor = background; }

            using (var picture = new Bitmap(Directory.GetFiles(folder, "picture*.png").Single()))
            {
                double scale = picture.Width / width;
                foreach (Viewport port in shaded)
                {
                    Outline box = port.GetBoxOutline();
                    double left = Math.Max(box.MinimumPoint.X, page.Min.U), right = Math.Min(box.MaximumPoint.X, page.Max.U);
                    double bottom = Math.Max(box.MinimumPoint.Y, page.Min.V), top = Math.Min(box.MaximumPoint.Y, page.Max.V);
                    Rectangle area = Rectangle.Intersect(new Rectangle(0, 0, picture.Width, picture.Height),
                        new Rectangle((int)((left - page.Min.U) * scale), (int)((page.Max.V - top) * scale), (int)((right - left) * scale), (int)((top - bottom) * scale)));
                    if (area.Width < 2 || area.Height < 2) continue;

                    string file = Path.Combine(folder, "view" + result.Count + ".png");
                    using (Bitmap crop = picture.Clone(area, picture.PixelFormat)) crop.Save(file, System.Drawing.Imaging.ImageFormat.Png);
                    result.Add((file, left * 12, bottom * 12, area.Width / scale * 12, area.Height / scale * 12));
                }
            }
            return result;
        }

        private static bool IsShaded(View view)
        {
            if (view.ViewType == ViewType.DraftingView || view.ViewType == ViewType.Legend || view.ViewType == ViewType.Rendering) return false;
            return view.DisplayStyle != DisplayStyle.Undefined && view.DisplayStyle != DisplayStyle.Wireframe && view.DisplayStyle != DisplayStyle.HLR;
        }
    }
}
