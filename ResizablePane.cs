using System;
using System.Drawing;
using System.Windows.Forms;

namespace RamReclaim
{
    internal sealed class ResizablePane : SplitContainer
    {
        internal ResizablePane(string accessibleName, Control upper, Control lower, int initialLowerHeight,
            int upperMinimum = 52, int lowerMinimum = 49)
        {
            AccessibleName = accessibleName;
            AccessibleDescription = "Drag the divider, or focus it and press Up or Down to resize.";
            Orientation = Orientation.Horizontal;
            Dock = DockStyle.Fill;
            TabStop = true;
            Margin = Padding.Empty;
            SplitterWidth = 9;
            SplitterIncrement = 5;
            Height = Math.Max(initialLowerHeight, lowerMinimum) + upperMinimum + SplitterWidth;
            Panel1MinSize = upperMinimum;
            Panel2MinSize = lowerMinimum;
            FixedPanel = FixedPanel.Panel2;
            SplitterDistance = upperMinimum;
            upper.Dock = DockStyle.Fill;
            lower.Dock = DockStyle.Fill;
            Panel1.Controls.Add(upper);
            Panel2.Controls.Add(lower);
            new HelpTips(this).Set(this, AccessibleDescription);
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            Rectangle divider = SplitterRectangle;
            int x = divider.Left + divider.Width / 2;
            int y = divider.Top + divider.Height / 2;
            args.Graphics.DrawLine(SystemPens.ControlDark, x - 17, y, x - 7, y);
            args.Graphics.DrawLine(SystemPens.ControlDark, x + 7, y, x + 17, y);
            for (int offset = -4; offset <= 4; offset += 4)
                args.Graphics.FillEllipse(SystemBrushes.ControlDarkDark, x + offset - 1, y - 1, 3, 3);
        }
    }
}
