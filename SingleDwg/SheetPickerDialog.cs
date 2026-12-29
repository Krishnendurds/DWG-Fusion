using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using Form = System.Windows.Forms.Form;
using Panel = System.Windows.Forms.Panel;
using TextBox = System.Windows.Forms.TextBox;

namespace SingleDwg
{
    /// <summary>Lets the user check which sheets to export. Only sheets are listed, no other view types.</summary>
    internal class SheetPickerDialog : Form
    {
        private readonly CheckedListBox list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };
        private readonly TextBox search = new TextBox { Dock = DockStyle.Fill };
        private readonly List<ViewSheet> sheets;
        private readonly Dictionary<ElementId, bool> isChecked;
        private List<ViewSheet> visible;

        public List<ViewSheet> Selected { get; private set; } = new List<ViewSheet>();

        public SheetPickerDialog(Document doc, IEnumerable<ViewSheet> preChecked)
        {
            var pre = new HashSet<ElementId>(preChecked.Select(s => s.Id));
            sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
                .Where(s => !s.IsTemplate).OrderBy(s => s.SheetNumber).ToList();
            isChecked = sheets.ToDictionary(s => s.Id, s => pre.Contains(s.Id));

            Text = "Select Sheets";
            Width = 420;
            Height = 480;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 80 };
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 80 };
            ok.Click += (s, e) => { SyncChecked(); Selected = sheets.Where(sheet => isChecked[sheet.Id]).ToList(); };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(8, 4, 8, 4) };
            var all = new Button { Text = "Check All", Width = 90 };
            var none = new Button { Text = "Check None", Width = 90 };
            all.Click += (s, e) => { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };
            none.Click += (s, e) => { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false); };
            top.Controls.Add(all);
            top.Controls.Add(none);

            search.TextChanged += (s, e) => RefreshList(search.Text);
            var searchLabel = new Label { Text = "Search:", AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 4, 6, 0) };
            var searchPanel = new Panel { Dock = DockStyle.Top, Height = 28, Padding = new Padding(8, 4, 8, 0) };
            searchPanel.Controls.Add(search);
            searchPanel.Controls.Add(searchLabel);

            // Among same-edge Dock.Top siblings, the one added last ends up closest to the edge (topmost);
            // adding searchPanel after "top" puts the search box above the Check All/Check None row.
            Controls.Add(list);
            Controls.Add(top);
            Controls.Add(searchPanel);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
            RefreshList("");
        }

        /// <summary>Saves the on-screen check state of whatever is currently visible before the list is rebuilt or accepted.</summary>
        private void SyncChecked()
        {
            for (int i = 0; i < visible.Count; i++) isChecked[visible[i].Id] = list.GetItemChecked(i);
        }

        private void RefreshList(string filter)
        {
            if (visible != null) SyncChecked();
            visible = sheets.Where(sheet => string.IsNullOrEmpty(filter)
                || (sheet.SheetNumber + " " + sheet.Name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            list.Items.Clear();
            foreach (ViewSheet sheet in visible) list.Items.Add(sheet.SheetNumber + " - " + sheet.Name, isChecked[sheet.Id]);
        }
    }
}
