using System;
using System.Drawing;
using System.Windows.Forms;

namespace RamReclaim
{
    internal sealed class HelpTips
    {
        private readonly ToolTip tips = new ToolTip { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 8000, ShowAlways = true };
        private readonly Timer focusDelay = new Timer { Interval = 550 };
        private Control pending;

        internal HelpTips(Control owner)
        {
            focusDelay.Tick += delegate
            {
                focusDelay.Stop();
                if (pending != null && pending.Focused && pending.Visible) Show(pending);
            };
            owner.Disposed += delegate
            {
                focusDelay.Dispose();
                tips.Dispose();
            };
        }

        internal void Set(Control control, string text)
        {
            tips.SetToolTip(control, text);
            if (string.IsNullOrEmpty(control.AccessibleDescription)) control.AccessibleDescription = text;
            control.GotFocus += delegate { Schedule(control); };
            control.LostFocus += delegate { Dismiss(control); };
            control.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.F1)
                {
                    focusDelay.Stop();
                    Show(control);
                    args.SuppressKeyPress = true;
                }
                else if (args.KeyCode == Keys.Escape) Dismiss(control);
            };
        }

        internal void Columns(DataGridView grid, params string[] headings)
        {
            for (int index = 0; index < headings.Length; index++)
                grid.Columns[index].HeaderCell.ToolTipText = headings[index];
            if (string.IsNullOrEmpty(tips.GetToolTip(grid)))
                Set(grid, "Use the arrow keys to move through the inventory. Press F1 for help with the selected cell.");
            grid.CellEnter += delegate { if (grid.ContainsFocus) Schedule(grid); };
        }

        private void Schedule(Control control)
        {
            pending = control;
            focusDelay.Stop();
            focusDelay.Start();
        }

        private void Show(Control control)
        {
            string text = tips.GetToolTip(control);
            var grid = control as DataGridView;
            if (grid != null && grid.CurrentCell != null)
            {
                var cell = grid.CurrentCell;
                text = string.IsNullOrEmpty(cell.ToolTipText) ? cell.OwningColumn.HeaderCell.ToolTipText : cell.ToolTipText;
            }
            if (!string.IsNullOrEmpty(text) && control.Visible)
            {
                Point location = new Point(12, control.Height + 2);
                if (grid != null && grid.CurrentCell != null)
                {
                    Rectangle cell = grid.GetCellDisplayRectangle(grid.CurrentCell.ColumnIndex, grid.CurrentCell.RowIndex, true);
                    location = new Point(cell.Left + 8, cell.Bottom + 2);
                }
                tips.Show(text, control, location, 4500);
            }
        }

        private void Dismiss(Control control)
        {
            if (pending == control)
            {
                focusDelay.Stop();
                pending = null;
            }
            tips.Hide(control);
        }
    }
}
