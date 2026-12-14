using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace RamReclaim
{
    internal sealed class KeepColumnSort
    {
        private readonly DataGridView grid;
        private SortOrder order;
        private bool applying;

        internal KeepColumnSort(DataGridView grid)
        {
            this.grid = grid;
            grid.Columns[0].SortMode = DataGridViewColumnSortMode.Programmatic;
            grid.ColumnHeaderMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs args)
            {
                if (args.ColumnIndex == 0 && args.Button == MouseButtons.Left) Toggle();
            };
            grid.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyData != (Keys.Control | Keys.K)) return;
                Toggle();
                args.SuppressKeyPress = true;
            };
            grid.Sorted += delegate
            {
                if (!applying) order = SortOrder.None;
            };
        }

        internal void Apply()
        {
            if (order == SortOrder.None || applying) return;
            applying = true;
            try
            {
                if (grid.Rows.Count > 1) grid.Sort(new RowOrder(grid.Rows, order));
                grid.Columns[0].HeaderCell.SortGlyphDirection = order;
            }
            finally { applying = false; }
        }

        private void Toggle()
        {
            order = order == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
            Apply();
        }

        private sealed class RowOrder : IComparer
        {
            private readonly Dictionary<DataGridViewRow, int> displayed;
            private readonly bool keptFirst;

            internal RowOrder(DataGridViewRowCollection rows, SortOrder order)
            {
                displayed = rows.Cast<DataGridViewRow>().ToDictionary(row => row, row => row.Index);
                keptFirst = order == SortOrder.Descending;
            }

            public int Compare(object x, object y)
            {
                var left = (DataGridViewRow)x;
                var right = (DataGridViewRow)y;
                int order = Rank(left).CompareTo(Rank(right));
                return order != 0 ? order : displayed[left].CompareTo(displayed[right]);
            }

            private int Rank(DataGridViewRow row)
            {
                object value = row.Cells[0].Value;
                return value is bool ? (bool)value == keptFirst ? 0 : 1 : 2;
            }
        }
    }
}
