using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using View = Autodesk.Revit.DB.View;

namespace SingleDwg
{
    /// <summary>Adds a new top-level "RDS Tool" ribbon tab, with the Export command inside it.
    /// Revit only lets add-ins place ribbon content on the Add-Ins tab or on a tab they create themselves;
    /// there is no API to add buttons onto Revit's own Manage or View tabs.</summary>
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            var color = System.Windows.Media.Color.FromRgb(0, 120, 212);
            try { application.CreateRibbonTab("RDS Tool"); } catch (Exception) { } // already exists

            RibbonPanel panel = application.CreateRibbonPanel("RDS Tool", "Export");
            panel.AddItem(new PushButtonData("SingleDwg", "DWG", Assembly.GetExecutingAssembly().Location, typeof(ExportCommand).FullName)
            {
                ToolTip = "Opens export settings, then saves the chosen sheets or views as DWG files, one file each.",
                LargeImage = Icons.Create(32, color),
                Image = Icons.Create(16, color),
                AvailabilityClassName = typeof(RequiresDocument).FullName
            });

            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }

    [Transaction(TransactionMode.ReadOnly)]
    public class ExportCommand : IExternalCommand
    {
        private const string Title = "DWG Export";

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            Document doc = ui.Document;

            List<View> sheets;
            DWGExportOptions options;
            List<(string Parameter, string Prefix, string Suffix, string Separator)> namingRule;
            string folder;
            try
            {
                using (var dialog = new ExportDialog(ui))
                {
                    if (dialog.ShowDialog() != DialogResult.OK) return Result.Cancelled;
                    sheets = dialog.SheetsToExport;
                    options = dialog.Options;
                    namingRule = dialog.NamingRule;
                    folder = dialog.Folder;
                }
            }
            catch (Exception e)
            {
                TaskDialog.Show(Title, "Could not open the export window:\n" + e);
                return Result.Failed;
            }

            var failed = new List<string>();
            dynamic acad = null; // AutoCAD is started only if a sheet needs it, and only once
            TaskDialogResult? remembered = null; // Replace/Ignore choice, once "Do this for all remaining files" is checked
            try
            {
                foreach (View sheet in sheets)
                {
                    // The naming rule only applies to sheets (it is built from sheet parameters); a plain view just uses its own name.
                    string label = sheet is ViewSheet vs ? NamingRuleDialog.Evaluate(namingRule, vs) : sheet.Name;
                    string name = string.Concat(label.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    string target = Path.Combine(folder, name + ".dwg");
                    if (File.Exists(target))
                    {
                        TaskDialogResult result;
                        if (remembered.HasValue) result = remembered.Value;
                        else
                        {
                            var choice = new TaskDialog(Title) { MainInstruction = name + ".dwg already exists in this folder.", AllowCancellation = true };
                            choice.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Replace All", "Overwrite this, and every other file that already exists.");
                            choice.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Ignore All", "Save this, and every other conflicting export, as new, separate files.");
                            result = choice.Show();
                            if (result == TaskDialogResult.CommandLink1 || result == TaskDialogResult.CommandLink2) remembered = result;
                        }
                        if (result == TaskDialogResult.CommandLink2) target = UniquePath(target);
                        else if (result != TaskDialogResult.CommandLink1) continue; // cancelled/closed: skip this sheet
                    }
                    try { Exporter.Export(doc, sheet, target, options, () => acad ?? (acad = AutoCad.Start())); }
                    catch (Exception e) { failed.Add(label + ": " + e.Message); }
                }
            }
            finally
            {
                if (acad != null) try { AutoCad.Retry(() => acad.Quit()); } catch (Exception) { }
            }

            // Export is silent on success; a failure is still worth interrupting the user for.
            if (failed.Count > 0) TaskDialog.Show(Title, "Not saved:\n" + string.Join("\n", failed));
            return Result.Succeeded;
        }

        /// <summary>Returns path unchanged if free, otherwise the same name with " (1)", " (2)", etc. appended.</summary>
        private static string UniquePath(string path)
        {
            string folder = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);
            for (int i = 1; File.Exists(path); i++) path = Path.Combine(folder, name + " (" + i + ")" + extension);
            return path;
        }
    }

    /// <summary>Greys out a button while no project is open, instead of letting it crash on a null document.</summary>
    public class RequiresDocument : IExternalCommandAvailability
    {
        public bool IsCommandAvailable(UIApplication app, CategorySet selectedCategories) => app.ActiveUIDocument != null;
    }
}
