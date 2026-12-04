using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace ZipPeel
{
    internal static class AppIcon
    {
        internal static Icon Load(int size)
        {
            using (var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("ZipPeel.AppIcon.ico"))
                return new Icon(resource, size, size);
        }
    }

    internal static class Palette
    {
        internal static readonly Color Canvas = Color.FromArgb(245, 247, 249);
        internal static readonly Color Ink = Color.FromArgb(20, 37, 41);
        internal static readonly Color Muted = Color.FromArgb(86, 106, 111);
        internal static readonly Color Line = Color.FromArgb(217, 227, 229);
        internal static readonly Color Field = Color.FromArgb(250, 252, 252);
        internal static readonly Color Accent = Color.FromArgb(13, 106, 95);
        internal static readonly Color AccentHover = Color.FromArgb(8, 85, 76);
        internal static readonly Color Wash = Color.FromArgb(231, 246, 241);
        internal static readonly Color Track = Color.FromArgb(229, 237, 237);
        internal static readonly Color Green = Color.FromArgb(21, 118, 79);
        internal static readonly Color Amber = Color.FromArgb(150, 87, 13);
        internal static readonly Color Red = Color.FromArgb(176, 44, 57);

        internal static GraphicsPath Rounded(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float diameter = Math.Min(radius * 2, Math.Min(bounds.Height, bounds.Width));
            if (diameter <= 0)
                return path;
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Surface(Graphics graphics, RectangleF bounds, float radius, Color background, Color border)
        {
            using (var shape = Rounded(bounds, radius))
            using (var fill = new SolidBrush(background))
            using (var line = new Pen(border))
            {
                graphics.FillPath(fill, shape);
                if (!border.IsEmpty)
                    graphics.DrawPath(line, shape);
            }
        }
    }

    internal sealed class Card : Panel
    {
        internal Card()
        {
            BackColor = Palette.Canvas;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Palette.Surface(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 16 * DeviceDpi / 96f, Color.White, Palette.Line);
        }
    }

    internal sealed class InputSurface : Panel
    {
        private readonly TextBox entry;

        internal InputSurface(TextBox entry)
        {
            this.entry = entry;
            BackColor = Palette.Canvas;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Padding = new Padding(12, 8, 12, 7);
            Cursor = Cursors.IBeam;
            entry.BackColor = Palette.Field;
            entry.BorderStyle = BorderStyle.None;
            entry.Enter += (sender, e) => Invalidate();
            entry.Leave += (sender, e) => Invalidate();
            Click += (sender, e) => entry.Focus();
            Controls.Add(entry);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Palette.Surface(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * DeviceDpi / 96f,
                Palette.Field, entry.Focused ? Palette.Accent : Palette.Line);
        }
    }

    internal sealed class PasswordToggle : CheckBox
    {
        internal PasswordToggle()
        {
            Text = "显示密码";
            Checked = true;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            float y = (Height - 17 * scale) / 2f;
            Color track = !Enabled ? Palette.Line : Checked ? Palette.Accent : Color.FromArgb(154, 175, 178);
            Palette.Surface(e.Graphics, new RectangleF(scale, y, 30 * scale, 17 * scale), 8.5f * scale, track, Color.Empty);
            float knob = (Checked ? 17 : 4) * scale;
            e.Graphics.FillEllipse(Brushes.White, knob, y + 3 * scale, 11 * scale, 11 * scale);
            int textX = (int)(39 * scale);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(textX, 0, Width - textX, Height),
                Enabled ? Palette.Ink : Palette.Muted, TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -3));
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }
    }

    internal sealed class DialogButton : Button
    {
        private readonly bool primary;
        private bool hovered;

        internal DialogButton(bool primary)
        {
            this.primary = primary;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = primary ? (hovered ? Palette.AccentHover : Palette.Accent) : (hovered ? Palette.Wash : Color.White);
            Color border = primary ? Color.Empty : Palette.Line;
            Palette.Surface(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * DeviceDpi / 96f, fill, border);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, primary ? Color.White : Palette.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), primary ? Color.White : Palette.Accent, fill);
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
    }

    internal sealed class DropArea : Button
    {
        private readonly Font heading = new Font("Microsoft YaHei UI", 15, FontStyle.Bold);
        private readonly Icon archiveIcon = AppIcon.Load(64);
        private bool highlighted;
        private bool hovered;

        internal DropArea()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            BackColor = Palette.Canvas;
            Cursor = Cursors.Hand;
            AccessibleName = "添加压缩包";
            AccessibleDescription = "支持 ZIP、RAR 和 7z";
            AllowDrop = true;
        }

        internal void Highlight(bool value)
        {
            highlighted = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 16 || Height < 16)
                return;
            e.Graphics.Clear(Palette.Canvas);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            var bounds = new Rectangle(1, 1, Width - 2, Height - 2);
            bool active = Enabled && (highlighted || hovered || Focused);
            using (var frame = Palette.Rounded(bounds, 16 * scale))
            using (var background = new LinearGradientBrush(bounds, Color.FromArgb(239, 249, 246),
                active ? Color.FromArgb(211, 238, 229) : Color.FromArgb(227, 244, 239), 12f))
            using (var border = new Pen(active ? Palette.Accent : Color.FromArgb(134, 181, 170), 1.2f) { DashPattern = new[] { 4f, 4f } })
            {
                e.Graphics.FillPath(background, frame);
                e.Graphics.DrawPath(border, frame);
            }

            int iconSize = (int)(56 * scale);
            int left = (int)(22 * scale);
            int top = (Height - iconSize) / 2;
            var tile = new Rectangle(left, top, iconSize, iconSize);
            Palette.Surface(e.Graphics, tile, 12 * scale, Color.White, Palette.Line);
            int inset = (int)(7 * scale);
            e.Graphics.DrawIcon(archiveIcon, Rectangle.Inflate(tile, -inset, -inset));

            int textX = left + iconSize + (int)(17 * scale);
            int textWidth = Math.Max(1, Width - textX - (int)(64 * scale));
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, AccessibleName, heading,
                new Rectangle(textX, Height / 2 - (int)(26 * scale), textWidth, (int)(28 * scale)), Enabled ? Palette.Ink : Palette.Muted, flags);
            TextRenderer.DrawText(e.Graphics, "点击选择文件，或拖到这里", Font,
                new Rectangle(textX, Height / 2 + (int)(3 * scale), textWidth, (int)(23 * scale)), Palette.Muted, flags);
            float arrow = Width - 38 * scale;
            float mid = Height / 2f;
            using (var pen = new Pen(Enabled ? Palette.Accent : Palette.Muted, 1.5f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                e.Graphics.DrawLine(pen, arrow - 6 * scale, mid, arrow + 6 * scale, mid);
                e.Graphics.DrawLines(pen, new[] { new PointF(arrow + scale, mid - 5 * scale),
                    new PointF(arrow + 6 * scale, mid), new PointF(arrow + scale, mid + 5 * scale) });
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5));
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                heading.Dispose();
                archiveIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ProgressTrack : Control
    {
        private readonly Timer animation = new Timer { Interval = 30 };
        private int? percent = 0;
        private int frame;
        private Color fillColor = Palette.Accent;

        internal ProgressTrack()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = "当前层进度";
            animation.Tick += (sender, e) => { frame = (frame + 1) % 55; Invalidate(); };
        }

        internal void Display(int? value, Color color)
        {
            if (!value.HasValue && percent.HasValue)
                frame = 0;
            percent = value;
            fillColor = color;
            animation.Enabled = !percent.HasValue;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bar = Palette.Rounded(ClientRectangle, Height / 2f))
            using (var track = new SolidBrush(Palette.Track))
            using (var fill = new SolidBrush(fillColor))
            {
                e.Graphics.FillPath(track, bar);
                if (percent.HasValue && percent.Value == 0)
                    return;
                float width = percent.HasValue ? Width * percent.Value / 100f : Width * 0.24f;
                float start = percent.HasValue ? 0 : (Width + width) * frame / 54f - width;
                var state = e.Graphics.Save();
                e.Graphics.SetClip(bar);
                using (var segment = Palette.Rounded(new RectangleF(start, 0, width, Height), Height / 2f))
                    e.Graphics.FillPath(fill, segment);
                e.Graphics.Restore(state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animation.Dispose();
            base.Dispose(disposing);
        }
    }
}
