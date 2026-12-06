using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZipPeel
{
    internal sealed class ToolPicker : Button
    {
        private const string Caption = "解压工具";
        private static readonly Color HoverFill = Color.FromArgb(247, 252, 250);
        private static readonly Color MenuHoverFill = Color.FromArgb(233, 244, 240);
        private static readonly Color FocusBorder = Color.FromArgb(131, 172, 163);
        private readonly ToolStripDropDown menu;
        private bool hovered;
        private bool pressed;

        internal ExtractionTool Selection { get; private set; }

        internal ToolPicker(IEnumerable<ExtractionTool> choices)
        {
            BackColor = Palette.Canvas;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            DoubleBuffered = true;
            ResizeRedraw = true;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ButtonDropDown;
            AccessibleDescription = "自动选择时优先使用 Bandizip";

            menu = new ToolStripDropDown
            {
                AutoSize = false, DropShadowEnabled = false, BackColor = Color.White, ForeColor = Palette.Ink,
                LayoutStyle = ToolStripLayoutStyle.Flow, Renderer = new MenuRenderer()
            };
            var layout = (FlowLayoutSettings)menu.LayoutSettings;
            layout.FlowDirection = FlowDirection.TopDown;
            layout.WrapContents = false;
            menu.Opened += (sender, e) => Invalidate();
            menu.Closed += (sender, e) => Invalidate();
            foreach (ExtractionTool choice in choices)
            {
                var item = new ToolStripMenuItem(ArchiveTools.Name(choice)) { Tag = choice, AutoSize = false, Margin = Padding.Empty };
                item.Click += (sender, e) => SelectTool((ExtractionTool)((ToolStripMenuItem)sender).Tag);
                menu.Items.Add(item);
            }
            SelectTool(ExtractionTool.Automatic);
        }

        private void SelectTool(ExtractionTool tool)
        {
            Selection = tool;
            Text = ArchiveTools.Name(tool);
            AccessibleName = Caption + "，" + Text;
            foreach (ToolStripMenuItem item in menu.Items)
                item.Checked = (ExtractionTool)item.Tag == tool;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (menu.Visible)
            {
                menu.Close();
                return;
            }
            LayoutMenu();
            menu.Show(this, new Point(0, Height + 6 * DeviceDpi / 96));
        }

        private void LayoutMenu()
        {
            float scale = DeviceDpi / 96f;
            int inset = (int)Math.Round(5 * scale);
            int rowHeight = Math.Max((int)Math.Round(32 * scale), Font.Height + inset * 2);
            int width = Width;
            menu.Font = Font;
            menu.SuspendLayout();
            menu.Padding = new Padding(inset);
            foreach (ToolStripItem item in menu.Items)
                item.Size = new Size(width - inset * 2, rowHeight);
            menu.Size = new Size(width, rowHeight * menu.Items.Count + inset * 2);
            var oldRegion = menu.Region;
            using (var shape = Palette.Rounded(new Rectangle(Point.Empty, menu.Size), 11 * scale))
                menu.Region = new Region(shape);
            if (oldRegion != null)
                oldRegion.Dispose();
            menu.ResumeLayout();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
                SetPressed(true);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
                SetPressed(false);
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
                SetPressed(false);
        }

        private void SetPressed(bool value)
        {
            pressed = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            bool open = menu.Visible;
            bool pushing = Enabled && pressed && hovered;
            var face = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            float radius = 9 * scale;
            Color fill = Color.White;
            if (!Enabled)
                fill = Palette.Field;
            else if (pushing)
                fill = MenuHoverFill;
            else if (hovered || open)
                fill = HoverFill;

            Color border = Focused && ShowFocusCues ? FocusBorder : Color.Empty;
            Palette.Surface(e.Graphics, face, radius, fill, border);
            int inset = (int)Math.Round(12 * scale);
            var text = new Rectangle(inset, (int)Math.Round(face.Top), Math.Max(0, Width - (int)Math.Round(40 * scale)),
                (int)Math.Round(face.Height));
            TextRenderer.DrawText(e.Graphics, Text, Font, text, Enabled ? Palette.Ink : Palette.Muted,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            float x = Width - 16 * scale;
            float y = face.Top + face.Height / 2;
            float direction = open ? -2 * scale : 2 * scale;
            Color arrow = Enabled && (open || hovered) ? Palette.Accent : Palette.Muted;
            using (var pen = new Pen(arrow, 1.2f * scale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                e.Graphics.DrawLines(pen, new[] { new PointF(x - 4 * scale, y - direction), new PointF(x, y + direction),
                    new PointF(x + 4 * scale, y - direction) });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                menu.Dispose();
            base.Dispose(disposing);
        }

        private sealed class MenuRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var size = e.ToolStrip.ClientSize;
                Palette.Surface(e.Graphics, new RectangleF(0.5f, 0.5f, size.Width - 1, size.Height - 1),
                    11 * e.ToolStrip.DeviceDpi / 96f, Color.White, Palette.Line);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                var item = (ToolStripMenuItem)e.Item;
                float scale = e.ToolStrip.DeviceDpi / 96f;
                Rectangle bounds = new Rectangle(Point.Empty, item.Size);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (item.Checked || item.Selected)
                {
                    Color fill = item.Selected ? MenuHoverFill : Palette.Wash;
                    Palette.Surface(e.Graphics, bounds, 7 * scale, fill, Color.Empty);
                }

                int inset = (int)(9 * scale);
                var text = new Rectangle(inset, 0, Math.Max(0, bounds.Width - inset * 5), bounds.Height);
                TextRenderer.DrawText(e.Graphics, item.Text, item.Font, text, item.Checked ? Palette.Accent : Palette.Ink,
                    TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform);
                if (!item.Checked)
                    return;

                float x = bounds.Width - 16 * scale;
                float y = bounds.Height / 2f;
                using (var circle = new SolidBrush(Palette.Accent))
                    e.Graphics.FillEllipse(circle, x - 7 * scale, y - 7 * scale, 14 * scale, 14 * scale);
                using (var check = new Pen(Color.White, 1.35f * scale) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    e.Graphics.DrawLines(check, new[] { new PointF(x - 3 * scale, y), new PointF(x - scale, y + 2 * scale),
                        new PointF(x + 3 * scale, y - 2 * scale) });
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) { }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
        }
    }
}
