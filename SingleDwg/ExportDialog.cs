using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using View = Autodesk.Revit.DB.View;
using Form = System.Windows.Forms.Form;
using ComboBox = System.Windows.Forms.ComboBox;
using TextBox = System.Windows.Forms.TextBox;
using Color = System.Drawing.Color;

namespace SingleDwg
{
    /// <summary>The export settings window: what to export, which DWG setup, how to name files, and where to save.</summary>
    internal class ExportDialog : Form
    {
        private readonly Document doc;
        private readonly UIDocument ui;
        private readonly List<(string Name, DWGExportOptions Options)> setups;

        private readonly RadioButton rbCurrent = new RadioButton { Text = "Current view/sheet", Checked = true, AutoSize = true, Left = 12, Top = 24 };
        private readonly RadioButton rbSelected = new RadioButton { Text = "Selected sheets...", AutoSize = true, Left = 12, Top = 52 };
        private readonly Button chooseSheets = new Button { Text = "Choose...", Width = 80, Left = 170, Top = 48 };
        private readonly Label selectedLabel = new Label { AutoSize = true, ForeColor = Color.DimGray, Left = 260, Top = 54 };
        private readonly ComboBox setupBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 400, Left = 12, Top = 22 };
        private readonly Label namingPreview = new Label { AutoSize = false, Width = 300, Height = 36, Left = 12, Top = 22, ForeColor = Color.DimGray };
        private readonly Button editNaming = new Button { Text = "Edit...", Width = 80, Left = 324, Top = 20 };
        private readonly TextBox folderBox = new TextBox { Width = 300, Left = 12, Top = 22 };
        private readonly Button browse = new Button { Text = "Browse...", Width = 80, Left = 324, Top = 20 };

        private List<ViewSheet> selectedSheets = new List<ViewSheet>();
        private List<(string Parameter, string Prefix, string Suffix, string Separator)> namingRule = NamingRuleDialog.LoadSaved() ?? NamingRuleDialog.Default;

        public List<View> SheetsToExport { get; private set; }
        public DWGExportOptions Options { get; private set; }
        public List<(string Parameter, string Prefix, string Suffix, string Separator)> NamingRule { get; private set; }
        public string Folder { get; private set; }

        public ExportDialog(UIDocument uiDoc)
        {
            ui = uiDoc;
            doc = uiDoc.Document;
            setups = LoadSetups(doc);
            setupBox.Items.AddRange(setups.Select(s => s.Name).Cast<object>().ToArray());
            setupBox.SelectedIndex = 0;

            selectedSheets = ui.Selection.GetElementIds().Select(doc.GetElement).OfType<ViewSheet>().ToList();
            if (selectedSheets.Count > 0) rbSelected.Checked = true;
            UpdateSelectedLabel();

            Text = "DWG Export";
            Width = 460;
            Height = 420;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            var range = new GroupBox { Text = "Export Range", Left = 12, Top = 12, Width = 420, Height = 88 };
            range.Controls.Add(rbCurrent);
            range.Controls.Add(rbSelected);
            range.Controls.Add(chooseSheets);
            range.Controls.Add(selectedLabel);

            var setup = new GroupBox { Text = "Export Setup", Left = 12, Top = 108, Width = 420, Height = 56 };
            setup.Controls.Add(setupBox);

            var naming = new GroupBox { Text = "File Naming Rule", Left = 12, Top = 172, Width = 420, Height = 76 };
            naming.Controls.Add(namingPreview);
            naming.Controls.Add(editNaming);

            var location = new GroupBox { Text = "File Location", Left = 12, Top = 256, Width = 420, Height = 56 };
            location.Controls.Add(folderBox);
            location.Controls.Add(browse);

            var export = new Button { Text = "Export", Left = 256, Top = 326, Width = 80, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", Left = 350, Top = 326, Width = 80, DialogResult = DialogResult.Cancel };

            chooseSheets.Click += (s, e) =>
            {
                using (var picker = new SheetPickerDialog(doc, selectedSheets))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK)
                    {
                        selectedSheets = picker.Selected;
                        rbSelected.Checked = true;
                        UpdateSelectedLabel();
                    }
                }
            };
            editNaming.Click += (s, e) =>
            {
                ViewSheet forPreview = SampleSheet();
                using (var dialog = new NamingRuleDialog(doc, forPreview, namingRule))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        namingRule = dialog.Rule;
                        UpdatePreview();
                    }
                }
            };
            browse.Click += (s, e) =>
            {
                using (var dialog = new FolderBrowserDialog { Description = "Choose where to save the DWG files:", ShowNewFolderButton = true })
                {
                    if (!string.IsNullOrEmpty(folderBox.Text)) dialog.SelectedPath = folderBox.Text;
                    if (dialog.ShowDialog(this) == DialogResult.OK) folderBox.Text = dialog.SelectedPath;
                }
            };
            export.Click += (s, e) =>
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(folderBox.Text))
                    {
                        MessageBox.Show(this, "Choose a folder to save to.", Text);
                        DialogResult = DialogResult.None;
                        return;
                    }
                    if (rbSelected.Checked && selectedSheets.Count == 0)
                    {
                        MessageBox.Show(this, "Choose at least one sheet.", Text);
                        DialogResult = DialogResult.None;
                        return;
                    }
                    if (!rbSelected.Checked && (ui.ActiveView == null || ui.ActiveView.IsTemplate))
                    {
                        MessageBox.Show(this, "No current view or sheet is open.", Text);
                        DialogResult = DialogResult.None;
                        return;
                    }
                    SheetsToExport = rbSelected.Checked ? selectedSheets.Cast<View>().ToList() : new List<View> { ui.ActiveView };
                    var options = new DWGExportOptions(setups[setupBox.SelectedIndex].Options) { MergedViews = true }; // this tool always produces one merged DWG, whichever setup is picked
                    Options = options;
                    NamingRule = namingRule;
                    Folder = folderBox.Text;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not start the export:\n" + ex, Text);
                    DialogResult = DialogResult.None;
                }
            };

            Controls.Add(range);
            Controls.Add(setup);
            Controls.Add(naming);
            Controls.Add(location);
            Controls.Add(export);
            Controls.Add(cancel);
            AcceptButton = export;
            CancelButton = cancel;
            UpdatePreview();
        }

        private ViewSheet SampleSheet() => selectedSheets.FirstOrDefault() ?? ui.ActiveView as ViewSheet
            ?? new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().FirstOrDefault();

        private void UpdateSelectedLabel() => selectedLabel.Text = selectedSheets.Count + " sheet(s) selected";

        private void UpdatePreview()
        {
            ViewSheet sample = SampleSheet();
            namingPreview.Text = sample != null ? "Preview: " + NamingRuleDialog.Evaluate(namingRule, sample) + ".dwg" : "(applies to sheets only)";
        }

        /// <summary>The fixed default plus every DWG export setup saved in this project (File > Export > CAD Formats > DWG).</summary>
        private static List<(string Name, DWGExportOptions Options)> LoadSetups(Document doc)
        {
            // PropOverrideMode.ByEntity writes one property override per object instead of per layer, which is much
            // slower on complex sheets; ByLayer (the default) is the fast option and still looks right for merged views.
            var list = new List<(string, DWGExportOptions)> { ("Default (merged views, true color)", new DWGExportOptions { MergedViews = true, Colors = ExportColorMode.TrueColorPerView }) };
            foreach (string name in ExportDWGSettings.ListNames(doc))
            {
                ExportDWGSettings settings = ExportDWGSettings.FindByName(doc, name);
                if (settings != null) list.Add((name, settings.GetDWGExportOptions()));
            }
            return list;
        }
    }
}
