using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RamReclaim
{
    internal sealed class InventoryVisuals
    {
        private const int DwmCaptionColour = 35;
        private const int DwmTextColour = 36;
        private const string AppearanceFile = "appearance.txt";
        private Color surface, content, bar, rule, controlBorder, ink, selected, selectedInk;
        private Color accent, accentInk, disabled, accentHover, accentPressed;
        private bool? darkPreference;

        internal bool DarkMode { get; private set; }
        internal InventoryPaletteFamily Family { get; private set; }

        internal InventoryVisuals(bool dark) : this(dark, InventoryPaletteFamily.Options[0])
        {
        }

        private InventoryVisuals(bool dark, InventoryPaletteFamily family)
        {
            DarkMode = dark;
            SetFamily(family);
        }

        internal void SetMode(bool dark)
        {
            DarkMode = dark;
            darkPreference = dark;
            ApplyFamilyColours();
        }

        internal void SetFamily(InventoryPaletteFamily family)
        {
            Family = family;
            ApplyFamilyColours();
        }

        private void ApplyFamilyColours()
        {
            InventoryPalette palette = DarkMode ? Family.Dark : Family.Light;
            surface = palette.Surface;
            content = palette.Content;
            bar = palette.Bar;
            rule = palette.Rule;
            controlBorder = palette.ControlBorder;
            ink = selectedInk = palette.Ink;
            selected = palette.Selected;
            accent = palette.Accent;
            accentInk = palette.AccentInk;
            disabled = palette.Disabled;
            accentHover = palette.AccentHover;
            accentPressed = palette.AccentPressed;
        }

        internal static InventoryVisuals LoadPreference(string directory, bool? forcedMode)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(Path.Combine(directory, AppearanceFile));
            }
            catch (IOException) { lines = new string[0]; }
            catch (UnauthorizedAccessException) { lines = new string[0]; }

            string mode = lines.Length > 0 ? lines[0].Trim() : null;
            bool? preferredDark = mode == "dark" ? true : mode == "light" ? false : (bool?)null;
            var family = InventoryPaletteFamily.FromId(lines.Length > 1 ? lines[1].Trim() : null);
            return new InventoryVisuals(forcedMode ?? preferredDark ?? WindowsUsesDarkApps(), family)
                { darkPreference = preferredDark };
        }

        internal void SavePreference(string directory)
        {
            string target = Path.Combine(directory, AppearanceFile);
            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                string mode = !darkPreference.HasValue ? "system" : darkPreference.Value ? "dark" : "light";
                File.WriteAllLines(temporary, new[] { mode, Family.Id });
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        internal static bool WindowsUsesDarkApps()
        {
            try
            {
                using (var theme = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return theme != null && Equals(theme.GetValue("AppsUseLightTheme"), 0);
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        internal void Apply(Control root)
        {
            if (SystemInformation.HighContrast) return;
            root.BackColor = surface;
            root.ForeColor = ink;
            var window = root as Form;
            if (window != null)
            {
                window.HandleCreated -= ApplyCaptionOnHandleCreated;
                window.HandleCreated += ApplyCaptionOnHandleCreated;
                if (window.IsHandleCreated) StyleCaption(window);
            }
            var grid = root as DataGridView;
            if (grid != null) StyleGrid(grid);
            var button = root as Button;
            if (button != null) StyleButton(button);
            var link = root as LinkLabel;
            if (link != null)
            {
                link.LinkColor = accent;
                link.ActiveLinkColor = ink;
                link.VisitedLinkColor = accent;
                link.DisabledLinkColor = disabled;
            }
            var tabs = root as InventoryTabs;
            if (tabs != null)
                tabs.SetColours(surface, bar, rule, ink, selected, selectedInk, accent);
            var field = root as TextBoxBase;
            if (field != null)
            {
                field.BackColor = content;
                field.BorderStyle = BorderStyle.FixedSingle;
            }
            var strip = root as StatusStrip;
            if (strip != null) strip.BackColor = bar;
            foreach (Control child in root.Controls) Apply(child);
        }

        private void ApplyCaptionOnHandleCreated(object sender, EventArgs args)
        {
            StyleCaption((Form)sender);
        }

        private void StyleCaption(Form window)
        {
            int background = ColorTranslator.ToWin32(bar);
            int foreground = ColorTranslator.ToWin32(ink);
            // Windows versions without caption colour support keep the system frame.
            if (DwmSetWindowAttribute(window.Handle, DwmCaptionColour, ref background, sizeof(int)) == 0)
                DwmSetWindowAttribute(window.Handle, DwmTextColour, ref foreground, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal void ApplyMenu(ContextMenuStrip menu)
        {
            if (SystemInformation.HighContrast) return;
            menu.ShowImageMargin = false;
            menu.BackColor = bar;
            menu.ForeColor = ink;
            menu.Renderer = new InventoryMenuRenderer(bar, controlBorder, ink, selected, selectedInk, disabled);
        }

        internal static Control RefreshToolbar(Control content, Button refresh)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = Padding.Empty,
                ColumnCount = 2, RowCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.Dock = DockStyle.Fill;
            content.Margin = Padding.Empty;
            refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refresh.Margin = new Padding(8, 0, 0, 0);
            layout.Controls.Add(content, 0, 0);
            layout.Controls.Add(refresh, 1, 0);
            return layout;
        }

        internal static string WindowsRamSummary(ulong available, ulong total)
        {
            const double GiB = 1073741824.0;
            return total > 0
                ? string.Format("Windows RAM · {0:F1} GiB available of {1:F1} GiB", available / GiB, total / GiB)
                : "Windows RAM unavailable";
        }

        internal static Control DetailPair(string selectionTitle, TextBox selection, string statusTitle, TextBox status,
            bool hideEmptyStatus = false)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var selectionPane = DetailSection(selectionTitle, selection, new Padding(0, 0, 6, 0));
            var statusPane = DetailSection(statusTitle, status, new Padding(6, 0, 0, 0));
            layout.Controls.Add(selectionPane, 0, 0);
            layout.Controls.Add(statusPane, 1, 0);
            if (hideEmptyStatus)
            {
                EventHandler resizeDetails = delegate
                {
                    bool showStatus = status.TextLength > 0;
                    statusPane.Visible = showStatus;
                    selectionPane.Margin = showStatus ? new Padding(0, 0, 6, 0) : Padding.Empty;
                    layout.ColumnStyles[0].Width = showStatus ? 56 : 100;
                    layout.ColumnStyles[1].Width = showStatus ? 44 : 0;
                };
                status.TextChanged += resizeDetails;
                resizeDetails(status, EventArgs.Empty);
            }
            return layout;
        }

        private static Control DetailSection(string title, TextBox details, Padding margin)
        {
            var font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold);
            var heading = new Label { Text = title, Font = font, AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
            heading.Disposed += delegate { font.Dispose(); };
            var section = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = margin, ColumnCount = 1, RowCount = 2 };
            section.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            details.Dock = DockStyle.Fill;
            details.Margin = Padding.Empty;
            section.Controls.Add(heading, 0, 0);
            section.Controls.Add(details, 0, 1);
            return section;
        }

        internal static void AlignValues(DataGridViewColumn column)
        {
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        }

        private void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = content;
            grid.GridColor = rule;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersDefaultCellStyle.BackColor = bar;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = ink;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = bar;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = ink;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(5, 3, 5, 3);
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            grid.DefaultCellStyle.BackColor = content;
            grid.DefaultCellStyle.ForeColor = ink;
            grid.DefaultCellStyle.SelectionBackColor = selected;
            grid.DefaultCellStyle.SelectionForeColor = selectedInk;
            grid.DefaultCellStyle.Padding = new Padding(5, 0, 5, 0);
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.RowTemplate.Height = Math.Max(grid.RowTemplate.Height, grid.Font.Height + 9);
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (!(column is DataGridViewCheckBoxColumn)) continue;
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
        }

        private void StyleButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = controlBorder;
            button.MinimumSize = new Size(button.MinimumSize.Width, 25);
            button.EnabledChanged -= ApplyEnabledButtonState;
            button.EnabledChanged += ApplyEnabledButtonState;
            button.Paint -= DrawButtonState;
            button.Paint += DrawButtonState;
            SetButtonColours(button);
        }

        private void ApplyEnabledButtonState(object sender, EventArgs args)
        {
            SetButtonColours((Button)sender);
        }

        private void DrawButtonState(object sender, PaintEventArgs args)
        {
            var button = (Button)sender;
            var label = Rectangle.Inflate(button.ClientRectangle, -2, -2);
            if (button.Enabled)
            {
                if (button.Focused)
                    ControlPaint.DrawFocusRectangle(args.Graphics, label, button.ForeColor, button.BackColor);
                return;
            }
            using (var background = new SolidBrush(bar))
                args.Graphics.FillRectangle(background, label);
            TextRenderer.DrawText(args.Graphics, button.Text, button.Font, label, disabled,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void SetButtonColours(Button button)
        {
            bool review = button.Text.StartsWith("Review and stop", StringComparison.Ordinal)
                || button.Text.StartsWith("Review and end", StringComparison.Ordinal)
                || button.Text.StartsWith("Review and close", StringComparison.Ordinal);
            button.BackColor = review && button.Enabled ? accent : bar;
            button.ForeColor = review && button.Enabled ? accentInk : button.Enabled ? ink : disabled;
            button.FlatAppearance.MouseOverBackColor = review ? accentHover : selected;
            button.FlatAppearance.MouseDownBackColor = review ? accentPressed : selected;
        }

        private sealed class InventoryMenuRenderer : ToolStripSystemRenderer
        {
            private readonly Color panel, border, text, highlight, highlightText, unavailable;

            internal InventoryMenuRenderer(Color panel, Color border, Color text, Color highlight, Color highlightText, Color unavailable)
            {
                this.panel = panel;
                this.border = border;
                this.text = text;
                this.highlight = highlight;
                this.highlightText = highlightText;
                this.unavailable = unavailable;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs args)
            {
                using (var brush = new SolidBrush(panel))
                    args.Graphics.FillRectangle(brush, args.AffectedBounds);
            }

            protected override void OnRenderImageMargin(ToolStripRenderEventArgs args)
            {
                using (var brush = new SolidBrush(panel))
                    args.Graphics.FillRectangle(brush, args.AffectedBounds);
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs args)
            {
                using (var pen = new Pen(border))
                    args.Graphics.DrawRectangle(pen, 0, 0, args.ToolStrip.Width - 1, args.ToolStrip.Height - 1);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs args)
            {
                using (var brush = new SolidBrush(args.Item.Selected ? highlight : panel))
                    args.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, args.Item.Size));
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs args)
            {
                Rectangle bounds = args.ImageRectangle;
                int x = bounds.Left + bounds.Width / 2;
                int y = bounds.Top + bounds.Height / 2;
                int halfWidth = Math.Max(3, bounds.Width / 4);
                Color colour = args.Item.Selected ? highlightText : text;
                using (var pen = new Pen(colour, Math.Max(1.5f, bounds.Width / 9f)))
                    args.Graphics.DrawLines(pen, new[]
                    {
                        new Point(x - halfWidth, y),
                        new Point(x - 1, y + halfWidth / 2),
                        new Point(x + halfWidth, y - halfWidth / 2)
                    });
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
            {
                args.TextColor = args.Item.Enabled ? args.Item.Selected ? highlightText : text : unavailable;
                base.OnRenderItemText(args);
            }
        }
    }

    internal sealed class InventoryTabs : TabControl
    {
        private Color surface, bar, separator, ink, selected, selectedInk, accent;

        internal void SetColours(Color surface, Color bar, Color separator, Color ink,
            Color selected, Color selectedInk, Color accent)
        {
            this.surface = surface;
            this.bar = bar;
            this.separator = separator;
            this.ink = ink;
            this.selected = selected;
            this.selectedInk = selectedInk;
            this.accent = accent;
            if (!GetStyle(ControlStyles.UserPaint))
            {
                Padding = new Point(12, 6);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SelectedIndexChanged += delegate { Invalidate(); };
                GotFocus += delegate { Invalidate(); };
                LostFocus += delegate { Invalidate(); };
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            var graphics = args.Graphics;
            graphics.Clear(surface);
            int tabBand = DisplayRectangle.Top;
            using (var background = new SolidBrush(bar))
                graphics.FillRectangle(background, 0, 0, Width, tabBand);
            using (var line = new Pen(separator))
                graphics.DrawLine(line, 0, tabBand - 1, Width, tabBand - 1);

            for (int index = 0; index < TabCount; index++)
            {
                bool active = index == SelectedIndex;
                Rectangle box = GetTabRect(index);
                if (active)
                {
                    using (var fill = new SolidBrush(selected))
                        graphics.FillRectangle(fill, box);
                    using (var indicator = new SolidBrush(accent))
                        graphics.FillRectangle(indicator, box.Left, box.Bottom - 2, box.Width, 2);
                }
                TextRenderer.DrawText(graphics, TabPages[index].Text, Font, box, active ? selectedInk : ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (active && Focused)
                    ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(box, -3, -4), selectedInk, selected);
            }
        }
    }
}
