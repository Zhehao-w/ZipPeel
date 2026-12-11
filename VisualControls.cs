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
        internal static readonly Color Ink = Color.FromArgb(23, 43, 54);
        internal static readonly Color Muted = Color.FromArgb(113, 128, 150);
        internal static readonly Color Line = Color.FromArgb(227, 232, 237);
        internal static readonly Color Field = Color.FromArgb(250, 252, 252);
        internal static readonly Color Accent = Color.FromArgb(13, 132, 118);
        internal static readonly Color AccentHover = Color.FromArgb(8, 85, 76);
        internal static readonly Color Wash = Color.FromArgb(232, 246, 242);
        internal static readonly Color Track = Color.FromArgb(229, 237, 237);
        internal static readonly Color Green = Color.FromArgb(21, 118, 79);
        internal static readonly Color Amber = Color.FromArgb(150, 87, 13);
        internal static readonly Color Red = Color.FromArgb(220, 68, 68);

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
            Palette.Surface(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 12 * DeviceDpi / 96f, Color.White, Palette.Line);
        }
    }

    internal sealed class InputSurface : Panel
    {
        private readonly TextBox entry;
        private readonly PasswordToggle reveal = new PasswordToggle();

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr showOnFocus, string hint);

        internal InputSurface(TextBox entry)
        {
            this.entry = entry;
            BackColor = Palette.Canvas;
            DoubleBuffered = true;
            ResizeRedraw = true;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Padding = new Padding(41, 2, 45, 2);
            Cursor = Cursors.IBeam;
            entry.BackColor = Color.White;
            entry.HandleCreated += (sender, e) => SendMessage(entry.Handle, 0x1501, new IntPtr(1), entry.AccessibleName);
            reveal.CheckedChanged += (sender, e) =>
            {
                entry.UseSystemPasswordChar = !reveal.Checked;
                entry.Focus();
            };
            Controls.Add(reveal);
            entry.BorderStyle = BorderStyle.None;
            entry.AutoSize = false;
            entry.GotFocus += (sender, e) => Invalidate();
            entry.LostFocus += (sender, e) => Invalidate();
            Click += (sender, e) => entry.Focus();
            Controls.Add(entry);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (entry == null || entry.Parent != this)
                return;

            Rectangle area = DisplayRectangle;
            // A borderless edit can draw below WinForms' preferred single-line height.
            int extraHeight = (int)Math.Ceiling(4 * DeviceDpi / 96.0);
            int height = Math.Min(area.Height, entry.PreferredHeight + extraHeight);
            int top = area.Top + (area.Height - entry.PreferredHeight) / 2;
            reveal.SetBounds(area.Right, area.Top, Padding.Right - 4, area.Height);
            entry.SetBounds(area.Left, top, area.Width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            float radius = 8 * DeviceDpi / 96f;
            int thickness = Math.Max(1, (int)Math.Round(DeviceDpi / 96f));
            Rectangle inside = Rectangle.Inflate(ClientRectangle, -thickness, -thickness);
            using (var outline = Palette.Rounded(ClientRectangle, radius))
            using (var border = new SolidBrush(Palette.Line))
                e.Graphics.FillPath(border, outline);
            using (var face = Palette.Rounded(inside, radius - thickness))
            using (var background = new SolidBrush(entry.BackColor))
                e.Graphics.FillPath(background, face);

            var g = e.Graphics;
            float scale = DeviceDpi / 96f;
            g.TranslateTransform(13 * scale, Height / 2f - 9 * scale);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(entry.Focused ? Palette.Accent : Palette.Muted, 1.55f))
            using (var body = Palette.Rounded(new RectangleF(2, 7, 14, 10), 2))
            {
                g.DrawArc(pen, 5, 1, 8, 9, 180, 180);
                g.DrawLine(pen, 5, 5, 5, 7);
                g.DrawLine(pen, 13, 5, 13, 7);
                g.DrawPath(pen, body);
                g.DrawLine(pen, 9, 11, 9, 14);
            }
            g.ResetTransform();
            if (entry.Focused)
                using (var pen = new Pen(Palette.Accent, 2 * scale))
                    g.DrawLine(pen, radius, Height - scale, Width - radius, Height - scale);
        }
    }

    internal sealed class PasswordToggle : CheckBox
    {
        internal PasswordToggle()
        {
            AccessibleName = "显示密码";
            BackColor = Color.White;
            TabIndex = 1;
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
            var g = e.Graphics;
            g.TranslateTransform(Width / 2f, Height / 2f);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(Enabled && Checked ? Palette.Accent : Palette.Muted, 1.6f))
            {
                g.DrawBezier(pen, -10, 0, -5, -9, 5, -9, 10, 0);
                g.DrawBezier(pen, -10, 0, -5, 9, 5, 9, 10, 0);
                g.DrawEllipse(pen, -3, -3, 6, 6);
                if (!Checked)
                    g.DrawLine(pen, -9, -9, 9, 9);
            }
            g.ResetTransform();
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
            Color fill = !Enabled ? Palette.Field :
                primary ? (hovered ? Palette.AccentHover : Palette.Accent) : (hovered ? Palette.Wash : Color.White);
            Color border = primary ? Color.Empty : Palette.Line;
            Palette.Surface(e.Graphics, new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * DeviceDpi / 96f, fill, border);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, !Enabled ? Palette.Muted : primary ? Color.White : ForeColor,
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
        private readonly Timer transition = new Timer { Interval = 16 };
        private int intensity;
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
            AccessibleDescription = "点击多选或拖入文件，支持 ZIP、RAR 和 7z";
            AllowDrop = true;
            transition.Tick += (sender, e) =>
            {
                int target = Enabled && (highlighted || hovered) ? 8 : 0;
                intensity += Math.Sign(target - intensity);
                transition.Enabled = intensity != target;
                Invalidate();
            };
            EnabledChanged += (sender, e) => transition.Start();
        }

        internal void Highlight(bool value)
        {
            highlighted = value;
            transition.Start();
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
            Color tint = Color.FromArgb(232 - intensity * 3, 246 - intensity, 242 - intensity * 2);
            Color edge = Color.FromArgb(169 - intensity * 16, 205 - intensity * 8, 195 - intensity * 8);
            using (var frame = Palette.Rounded(bounds, 12 * scale))
            using (var background = new LinearGradientBrush(bounds, Color.FromArgb(243, 251, 249), tint, 12f))
            using (var border = new Pen(edge, 1.2f * scale) { DashPattern = new[] { 4f, 4f } })
            {
                e.Graphics.FillPath(background, frame);
                e.Graphics.DrawPath(border, frame);
            }

            int iconSize = (int)(46 * scale);
            int left = (int)(22 * scale);
            int top = (Height - iconSize) / 2;
            var tile = new Rectangle(left, top, iconSize, iconSize);
            Palette.Surface(e.Graphics, tile, 10 * scale, Color.White, Color.Empty);
            int inset = (int)(5 * scale);
            e.Graphics.DrawIcon(archiveIcon, Rectangle.Inflate(tile, -inset, -inset));

            int textX = left + iconSize + (int)(17 * scale);
            int textWidth = Math.Max(1, Width - textX - (int)(64 * scale));
            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, AccessibleName, heading,
                new Rectangle(textX, Height / 2 - (int)(26 * scale), textWidth, (int)(28 * scale)), Enabled ? Palette.Ink : Palette.Muted, flags);
            TextRenderer.DrawText(e.Graphics, "点击多选或拖入  ·  ZIP / RAR / 7z", Font,
                new Rectangle(textX, Height / 2 + (int)(3 * scale), textWidth, (int)(23 * scale)), Palette.Muted, flags);
            var g = e.Graphics;
            g.TranslateTransform(Width - 39 * scale, Height / 2f);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(Enabled ? Palette.Accent : Palette.Muted, 1.7f)
                { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLines(pen, new[] { new Point(-11, 8), new Point(-11, -9), new Point(-4, -9),
                    new Point(-1, -6), new Point(11, -6), new Point(11, 8), new Point(-11, 8) });
                g.DrawLine(pen, -3, 1, 3, 1);
                g.DrawLine(pen, 0, -2, 0, 4);
            }
            g.ResetTransform();
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5));
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            transition.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            transition.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                heading.Dispose();
                archiveIcon.Dispose();
                transition.Dispose();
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
            int inset = (int)Math.Round(DeviceDpi / 96f);
            int height = Math.Min(Height - 2 * inset, (int)Math.Round(6 * DeviceDpi / 96f));
            inset = (Height - height) / 2;
            if (Width == 0 || height <= 0)
                return;

            var bounds = new RectangleF(0, inset, Width, height);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using (var bar = Palette.Rounded(bounds, height / 2f))
            using (var track = new SolidBrush(percent == 100 ? fillColor : Palette.Track))
                e.Graphics.FillPath(track, bar);

            if (percent == 0 || percent == 100)
                return;

            float length = percent.HasValue ? Width * percent.Value / 100f : Width * 0.24f;
            float start = percent.HasValue ? 0 : (Width + length) * frame / 54f - length;
            float end = Math.Min(Width, start + length);
            start = Math.Max(0, start);
            float width = end - start;
            if (width <= 0)
                return;

            float segmentHeight = Math.Min(height, width);
            var segment = new RectangleF(start, inset + (height - segmentHeight) / 2f, width, segmentHeight);
            using (var shape = Palette.Rounded(segment, segmentHeight / 2f))
            using (var fill = new SolidBrush(fillColor))
                e.Graphics.FillPath(fill, shape);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                animation.Dispose();
            base.Dispose(disposing);
        }
    }
}
