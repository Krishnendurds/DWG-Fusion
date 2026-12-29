using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SingleDwg
{
    /// <summary>Puts the linked images of a DWG inside the file, using AutoCAD 2021 or newer through COM.</summary>
    internal static class AutoCad
    {
        private const int Dpi = 200, MinPixels = 1000, MaxPixels = 2500; // size of the embedded pictures
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // Sorts the background pictures below everything else and hides view borders, as in Revit.
        // Used when the sheet has no linked images, so the (slow, whole-drawing) image search below can be skipped.
        private const string PreparePictures = """
            (progn (vl-load-com)
            (setq d (vla-get-ActiveDocument (vlax-get-acad-object)))
            (if pictures (vlax-invoke (vla-AddObject (vla-GetExtensionDictionary (vla-get-PaperSpace d))
             "ACAD_SORTENTS" "AcDbSortentsTable") 'MoveToBottom pictures))
            (setq l (vla-Add (vla-get-Layers d) "Viewport borders")) (vla-put-LayerOn l :vlax-false)
            (if (setq s (ssget "_X" '((0 . "VIEWPORT") (-4 . "/=") (69 . 1)))) (repeat (setq i (sslength s))
             (vla-put-Layer (vlax-ename->vla-object (ssname s (setq i (1- i)))) "Viewport borders")))
            (setvar "OLEFRAME" 0) (setvar "USERS5" "done") (princ))
            """;

        // Pictures cannot live inside blocks, so blocks that contain images (e.g. title blocks) are exploded.
        // Then view borders are hidden, as in Revit, and every image is listed:
        // handle|file|origin|u vector|v vector|size in pixels|lower left|upper right
        private const string Prepare = """
            (progn (vl-load-com)
            (setq d (vla-get-ActiveDocument (vlax-get-acad-object)) go T)
            (while go (setq go nil names nil more T)
             (while more (setq more nil b (tblnext "BLOCK" T))
              (while b (setq n (cdr (assoc 2 b)) e (cdr (assoc -2 b)))
               (if (not (member n names)) (progn
                (while (and e (setq g (entget e)) (/= "IMAGE" (cdr (assoc 0 g)))
                 (not (and (= "INSERT" (cdr (assoc 0 g))) (member (cdr (assoc 2 g)) names)))) (setq e (entnext e)))
                (if e (setq names (cons n names) more T))))
               (setq b (tblnext "BLOCK"))))
             (if (and names (setq s (ssget "_X" '((0 . "INSERT"))))) (repeat (setq i (sslength s))
              (setq e (ssname s (setq i (1- i))))
              (if (member (cdr (assoc 2 (entget e))) names) (progn
               (setq o (vlax-ename->vla-object e) p (vlax-invoke o 'Explode) go T
                x (vla-GetExtensionDictionary (vla-ObjectIDToObject d (vla-get-OwnerID o))))
               (vlax-invoke (vla-AddObject x "ACAD_SORTENTS" "AcDbSortentsTable") 'MoveToBottom p)
               (entdel e))))))
            (if pictures (vlax-invoke (vla-AddObject (vla-GetExtensionDictionary (vla-get-PaperSpace d))
             "ACAD_SORTENTS" "AcDbSortentsTable") 'MoveToBottom pictures))
            (setq l (vla-Add (vla-get-Layers d) "Viewport borders")) (vla-put-LayerOn l :vlax-false)
            (if (setq s (ssget "_X" '((0 . "VIEWPORT") (-4 . "/=") (69 . 1)))) (repeat (setq i (sslength s))
             (vla-put-Layer (vlax-ename->vla-object (ssname s (setq i (1- i)))) "Viewport borders")))
            (setq f (open "@LIST@" "w" "utf8"))
            (if (setq s (ssget "_X" '((0 . "IMAGE")))) (repeat (setq i (sslength s))
             (setq e (ssname s (setq i (1- i))) g (entget e))
             (vla-GetBoundingBox (vlax-ename->vla-object e) 'lo 'hi)
             (write-line (strcat (cdr (assoc 5 g)) "|" (cdr (assoc 1 (entget (cdr (assoc 340 g))))) (apply 'strcat (mapcar
              '(lambda (v) (strcat "|" (rtos (car v) 2 12) "|" (rtos (cadr v) 2 12)))
              (list (cdr (assoc 10 g)) (cdr (assoc 11 g)) (cdr (assoc 12 g)) (cdr (assoc 13 g))
               (vlax-safearray->list lo) (vlax-safearray->list hi))))) f)))
            (close f) (setvar "OLEFRAME" 0) (setvar "USERS5" "done") (princ))
            """;

        // Pastes a background picture (already sized and cropped) directly as an OLE2Frame, below everything else.
        // Pasting at the right size from the start avoids AcDbRasterImage.AddRaster, whose scale argument AutoCAD ignores.
        private const string Background = """
            (progn (vl-load-com) (command "_.PASTECLIP" "0,0") (setq n (entlast))
            (if (= "OLE2FRAME" (cdr (assoc 0 (entget n)))) (progn (setq o (vlax-ename->vla-object n))
             (vla-put-LockAspectRatio o :vlax-false) (vla-put-Width o {0:F12}) (vla-put-Height o {1:F12})
             (vla-put-InsertionPoint o (vlax-3d-point {2:F12} {3:F12} 0.0)) (vla-put-Layer o "0")
             (setq pictures (cons o pictures)) (setvar "USERS5" "done"))) (princ))
            """;

        // Pastes the clipboard over one image (same place, size and draw order) and deletes that image.
        private const string Replace = """
            (progn (setq e (handent "{0}") tab (getvar "CTAB")) (setvar "CTAB" (cdr (assoc 410 (entget e))))
            (if (and (= 0 (getvar "TILEMODE")) (/= 1 (getvar "CVPORT"))) (command "_.PSPACE"))
            (command "_.PASTECLIP" "0,0") (setq n (entlast))
            (if (= "OLE2FRAME" (cdr (assoc 0 (entget n)))) (progn (setq o (vlax-ename->vla-object n) i (vlax-ename->vla-object e))
             (vla-put-LockAspectRatio o :vlax-false) (vla-put-Width o {1:F12}) (vla-put-Height o {2:F12})
             (vla-put-InsertionPoint o (vlax-3d-point {3:F12} {4:F12} 0.0)) (vla-put-Layer o "0")
             (setq x (vla-GetExtensionDictionary (vla-ObjectIDToObject d (vla-get-OwnerID o))))
             (vlax-invoke (vla-AddObject x "ACAD_SORTENTS" "AcDbSortentsTable") 'MoveBelow (list o) i)
             (entdel e) (setvar "CTAB" tab) (setvar "USERS5" "done"))) (princ))
            """;

        // Deleting an IMAGE entity above leaves its image definition behind, still pointing at the original (often
        // temporary) file; AutoCAD then reports it as an unresolved reference when the saved DWG is reopened. This
        // removes every image definition no longer used by any IMAGE entity.
        private const string PurgeImages = """
            (progn (if (setq dict (dictsearch (namedobjdict) "ACAD_IMAGE_DICT"))
             (foreach item (cdr dict) (if (= 350 (car item))
              (if (not (ssget "_X" (list '(0 . "IMAGE") (cons 340 (cdr item))))) (entdel (cdr item))))))
            (setvar "USERS5" "done") (princ))
            """;

        /// <summary>AutoCAD rejects calls while it is busy, so a rejected call is tried again for up to a minute.</summary>
        public static object Retry(Func<object> action)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return action(); }
                catch (COMException e) when (attempt < 240 && ((uint)e.HResult == 0x80010001 || (uint)e.HResult == 0x8001010A)) { Thread.Sleep(250); }
            }
        }

        /// <summary>Starts the newest full AutoCAD. (DWG TrueView registers under the same name and the same acad.exe
        /// filename, just inside its own "DWG TrueView" folder, and can even sort as a newer version, so that folder
        /// name is also checked to tell them apart.)</summary>
        public static dynamic Start()
        {
            const string prefix = "AutoCAD.Application.";
            double Version(string id) => double.TryParse(id.Substring(prefix.Length), NumberStyles.Float, Inv, out double v) ? v : 0;
            foreach (string id in Registry.ClassesRoot.GetSubKeyNames().Where(n => n.StartsWith(prefix)).OrderByDescending(Version))
            {
                string clsid = (string)Registry.ClassesRoot.OpenSubKey(id + "\\CLSID")?.GetValue("");
                string server = (string)Registry.ClassesRoot.OpenSubKey("CLSID\\" + clsid + "\\LocalServer32")?.GetValue("");
                if (server == null || server.IndexOf("acad.exe", StringComparison.OrdinalIgnoreCase) < 0
                    || server.IndexOf("trueview", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                dynamic acad = Activator.CreateInstance(Type.GetTypeFromProgID(id));
                Retry(() => acad.Visible = false); // hide before it finishes loading, so it never flashes on screen
                Retry(() => acad.Documents.Count); // wait until it is ready
                return acad;
            }
            throw new InvalidOperationException("AutoCAD is not installed. It is needed to put the images inside the DWG.");
        }

        /// <summary>Adds the pictures (file, left, bottom, width, height in inches), embeds every linked image (if any) and saves the DWG.</summary>
        public static void Embed(dynamic acad, string dwg, bool linked, IEnumerable<(string File, double Left, double Bottom, double Width, double Height)> pictures)
        {
            string list = dwg + ".txt";
            dynamic doc = Retry(() => acad.Documents.Open(dwg));
            try
            {
                int units = Convert.ToInt32(Retry(() => doc.GetVariable("INSUNITS")));
                double unitsPerInch = units == 2 ? 1 / 12.0 : units == 4 ? 25.4 : units == 5 ? 2.54 : units == 6 ? 0.0254 : 1;
                Log.Time("  pictures (" + pictures.Count() + ")", () =>
                {
                    foreach (var p in pictures)
                    {
                        using (Bitmap picture = new Bitmap(p.File)) Clipboard.SetImage(picture);
                        Run(doc, string.Format(Inv, Background, p.Width * unitsPerInch, p.Height * unitsPerInch, p.Left * unitsPerInch, p.Bottom * unitsPerInch));
                    }
                });

                // Searching the whole drawing for images inside blocks is slow, so skip it when Revit exported no linked images.
                // Each Run(doc, ...) call is wrapped in braces (not a bare expression): doc is dynamic, so a bare
                // expression lambda would be inferred as Func<T> instead of Action and crash trying to read Run's (void) result.
                if (!linked) Log.Time("  prepare (no linked images)", () => { Run(doc, PreparePictures); });
                else
                {
                    Log.Time("  prepare (block/image search)", () => { Run(doc, Prepare.Replace("@LIST@", list.Replace('\\', '/'))); });
                    string[] lines = File.ReadLines(list).Where(l => l.Trim().Length > 0).ToArray();
                    Log.Time("  linked images (" + lines.Length + ")", () =>
                    {
                        foreach (string line in lines)
                        {
                            string[] part = line.Split('|');
                            double[] n = part.Skip(2).Select(v => double.Parse(v, Inv)).ToArray();
                            double left = n[8], bottom = n[9], right = n[10], top = n[11];
                            string path = File.Exists(part[1]) ? part[1] : Path.Combine(Path.GetDirectoryName(dwg), Path.GetFileName(part[1]));
                            using (Bitmap picture = Draw(path, left, bottom, right, top, unitsPerInch)) Clipboard.SetImage(picture);
                            Run(doc, string.Format(Inv, Replace, part[0], right - left, top - bottom, left, bottom));
                        }
                    });
                    Run(doc, PurgeImages);
                }
                Log.Time("  save", () => Retry(() => doc.Save()));
            }
            finally { Retry(() => doc.Close(false)); }
        }

        // SendCommand queues the command and returns immediately; it does not wait for AutoCAD to finish running it.
        // So completion has to be polled for (via a sentinel variable the command sets when done), not checked once.
        private static void Run(dynamic doc, string lisp)
        {
            Retry(() => doc.SetVariable("USERS5", ""));
            Retry(() => doc.SendCommand(lisp + "\n"));
            for (int attempt = 0; (string)Retry(() => doc.GetVariable("USERS5")) != "done"; attempt++)
            {
                if (attempt >= 120) throw new InvalidOperationException("AutoCAD could not embed the images.");
                Thread.Sleep(250);
            }
        }

        /// <summary>Draws an image filling its (axis-aligned) bounding box on the sheet, at a sensible resolution.</summary>
        private static Bitmap Draw(string path, double left, double bottom, double right, double top, double unitsPerInch)
        {
            double width = right - left, height = top - bottom;
            double longest = Math.Max(width, height);
            using (var source = new Bitmap(path))
            {
                double pixels = Math.Min(MaxPixels, Math.Max(MinPixels, longest / unitsPerInch * Dpi));
                double scale = pixels / longest;
                // 32bpp (not 24bpp): every scanline is naturally 4-byte aligned, which avoids a row-padding mismatch
                // that otherwise corrupts the image into static-like noise once it round-trips through the clipboard.
                // Rgb, not Argb: an alpha channel makes AutoCAD's paste treat the picture as transparent/invisible.
                var canvas = new Bitmap(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)), PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, 0, 0, canvas.Width, canvas.Height);
                }
                return canvas;
            }
        }
    }
}
