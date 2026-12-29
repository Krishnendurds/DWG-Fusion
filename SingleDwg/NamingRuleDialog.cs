using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using Form = System.Windows.Forms.Form;

namespace SingleDwg
{
    /// <summary>Builds a DWG filename from one or more sheet parameters, each with its own prefix/suffix, joined by separators.</summary>
    internal class NamingRuleDialog : Form
    {
        public static readonly List<(string Parameter, string Prefix, string Suffix, string Separator)> Default =
            new List<(string, string, string, string)> { ("Sheet Number", "", "", " - "), ("Sheet Name", "", "", "") };

        private static readonly string StorePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SingleDwg", "naming-rule.txt");

        /// <summary>The naming rule saved from a previous session, or null if none was ever saved.</summary>
        public static List<(string Parameter, string Prefix, string Suffix, string Separator)> LoadSaved()
        {
            try
            {
                return File.ReadAllLines(StorePath).Select(l => l.Split('|')).Where(p => p.Length == 4)
                    .Select(p => (p[0], p[1], p[2], p[3])).ToList();
            }
            catch (IOException) { return null; }
        }

        private readonly ListBox available = new ListBox { Dock = DockStyle.Fill };
        private readonly DataGridView grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EditMode = DataGridViewEditMode.EditOnEnter // a single click starts editing the cell right away
        };
        private readonly Label preview = new Label { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8), TextAlign = ContentAlignment.MiddleLeft };
        private readonly ViewSheet sample;

        public List<(string Parameter, string Prefix, string Suffix, string Separator)> Rule { get; private set; }

        public NamingRuleDialog(Document doc, ViewSheet sampleSheet, List<(string Parameter, string Prefix, string Suffix, string Separator)> current)
        {
            sample = sampleSheet;
            Text = "File Naming Rule";
            Width = 760;
            Height = 480;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            List<string> names = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(s => !s.IsTemplate)
                .SelectMany(s => s.Parameters.Cast<Parameter>().Select(p => p.Definition.Name))
                .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().OrderBy(n => n).ToList();
            available.Items.AddRange(names.Cast<object>().ToArray());

            grid.Columns.Add("Name", "Name");
            grid.Columns.Add("Prefix", "Prefix");
            grid.Columns.Add("Sample", "Sample Value");
            grid.Columns.Add("Suffix", "Suffix");
            grid.Columns.Add("Separator", "Separator");
            grid.Columns["Name"].ReadOnly = true;
            grid.Columns["Sample"].ReadOnly = true;
            grid.Columns["Name"].FillWeight = 140;
            grid.Columns["Sample"].FillWeight = 140;
            grid.Columns["Prefix"].FillWeight = 70;
            grid.Columns["Suffix"].FillWeight = 70;
            grid.Columns["Separator"].FillWeight = 70;
            foreach (var f in current) AddRow(f.Parameter, f.Prefix, f.Suffix, f.Separator);
            grid.CellEndEdit += (s, e) => UpdatePreview();

            var add = new Button { Text = "Add \u2192", Width = 90 };
            add.Click += (s, e) => { if (available.SelectedItem is string n) AddRow(n, "", "", ""); };
            var remove = new Button { Text = "\u2190 Remove", Width = 90 };
            remove.Click += (s, e) => { if (grid.CurrentRow != null) { grid.Rows.Remove(grid.CurrentRow); UpdatePreview(); } };
            var middle = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 110, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8, 40, 8, 0) };
            middle.Controls.Add(add);
            middle.Controls.Add(remove);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 80 };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 80 };
            var save = new Button { Text = "Save", Width = 80 };
            ok.Click += (s, e) => { Rule = CurrentRule(); Persist(Rule); };
            save.Click += (s, e) => Persist(CurrentRule());
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);
            buttons.Controls.Add(save);

            var up = new Button { Text = "\u25B2", Width = 28, Height = 28 };
            var down = new Button { Text = "\u25BC", Width = 28, Height = 28 };
            up.Click += (s, e) => MoveRow(-1);
            down.Click += (s, e) => MoveRow(1);
            var reorder = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 40, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(4, 28, 4, 0) };
            reorder.Controls.Add(up);
            reorder.Controls.Add(down);

            var left = new GroupBox { Text = "Available Fields", Dock = DockStyle.Left, Width = 220, Padding = new Padding(6) };
            left.Controls.Add(available);
            var right = new GroupBox { Text = "Name Parameters (in order)", Dock = DockStyle.Fill, Padding = new Padding(6) };
            right.Controls.Add(grid);
            right.Controls.Add(reorder);

            Controls.Add(right);
            Controls.Add(middle);
            Controls.Add(left);
            Controls.Add(preview);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
            UpdatePreview();
        }

        private List<(string Parameter, string Prefix, string Suffix, string Separator)> CurrentRule() => grid.Rows.Cast<DataGridViewRow>()
            .Select(r => ((string)r.Cells["Name"].Value, (string)r.Cells["Prefix"].Value ?? "", (string)r.Cells["Suffix"].Value ?? "", (string)r.Cells["Separator"].Value ?? ""))
            .ToList();

        private static void Persist(List<(string Parameter, string Prefix, string Suffix, string Separator)> rule)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StorePath));
                File.WriteAllLines(StorePath, rule.Select(r => r.Parameter + "|" + r.Prefix + "|" + r.Suffix + "|" + r.Separator));
            }
            catch (IOException) { }
        }

        private void AddRow(string parameter, string prefix, string suffix, string separator)
        {
            grid.Rows.Add(parameter, prefix, SampleValue(parameter), suffix, separator);
            UpdatePreview();
        }

        private string SampleValue(string parameter) => sample?.LookupParameter(parameter) is Parameter p ? (p.AsValueString() ?? p.AsString() ?? "") : "";

        private void MoveRow(int direction)
        {
            int i = grid.CurrentCell?.RowIndex ?? -1;
            int j = i + direction;
            if (i < 0 || j < 0 || j >= grid.Rows.Count) return;
            object[] a = grid.Rows[i].Cells.Cast<DataGridViewCell>().Select(c => c.Value).ToArray();
            object[] b = grid.Rows[j].Cells.Cast<DataGridViewCell>().Select(c => c.Value).ToArray();
            for (int k = 0; k < a.Length; k++) { grid.Rows[i].Cells[k].Value = b[k]; grid.Rows[j].Cells[k].Value = a[k]; }
            grid.CurrentCell = grid.Rows[j].Cells[0];
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            var rows = grid.Rows.Cast<DataGridViewRow>().ToList();
            var text = new StringBuilder("Preview of value: ");
            for (int i = 0; i < rows.Count; i++)
            {
                text.Append((string)rows[i].Cells["Prefix"].Value ?? "").Append((string)rows[i].Cells["Sample"].Value ?? "").Append((string)rows[i].Cells["Suffix"].Value ?? "");
                if (i < rows.Count - 1) text.Append((string)rows[i].Cells["Separator"].Value ?? "");
            }
            preview.Text = text.ToString();
        }

        /// <summary>Builds the filename (without extension) for one sheet from a naming rule.</summary>
        public static string Evaluate(List<(string Parameter, string Prefix, string Suffix, string Separator)> rule, ViewSheet sheet)
        {
            var text = new StringBuilder();
            for (int i = 0; i < rule.Count; i++)
            {
                string value = sheet.LookupParameter(rule[i].Parameter) is Parameter p ? (p.AsValueString() ?? p.AsString() ?? "") : "";
                text.Append(rule[i].Prefix).Append(value).Append(rule[i].Suffix);
                if (i < rule.Count - 1) text.Append(rule[i].Separator);
            }
            return text.ToString();
        }
    }
}
