using System;
using System.Windows.Forms;

namespace RamReclaim
{
    internal static class InventoryColumns
    {
        internal static Button AddResetButton(DataGridView grid, params int[] widths)
        {
            if (widths.Length != grid.Columns.Count) throw new ArgumentException("Supply a width for every column.");
            grid.AllowUserToOrderColumns = true;
            grid.AllowUserToResizeColumns = true;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.ScrollBars = ScrollBars.Both;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                column.Resizable = DataGridViewTriState.True;
                column.MinimumWidth = 30;
            }

            Action reset = delegate
            {
                grid.SuspendLayout();
                try
                {
                    for (int index = 0; index < widths.Length; index++)
                    {
                        // DisplayIndex changes only the visual order, not cell indices or sort handlers.
                        var column = grid.Columns[index];
                        column.DisplayIndex = index;
                        column.Width = widths[index];
                    }
                    grid.HorizontalScrollingOffset = 0;
                }
                finally { grid.ResumeLayout(); }
            };
            reset();
            var button = new Button { Text = "Reset columns", AutoSize = true,
                AccessibleDescription = "Restore this table's default column order and widths." };
            button.Click += delegate { reset(); };
            return button;
        }
    }
}
