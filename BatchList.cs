using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ZipPeel
{
    internal static class TaskGlyph
    {
        internal static void Check(Graphics g, Rectangle box, CheckState state, float scale)
        {
            bool marked = state != CheckState.Unchecked;
            Palette.Surface(g, box, 4 * scale, marked ? Palette.Accent : Color.White, marked ? Color.Empty : Palette.Muted);
            if (!marked)
                return;
            using (var pen = new Pen(Color.White, 1.7f * scale) { LineJoin = LineJoin.Round })
            {
                float x = box.Left + box.Width / 2f;
                float y = box.Top + box.Height / 2f;
                g.DrawLines(pen, new[] { new PointF(x - 4 * scale, y),
                    new PointF(x - scale, y + (state == CheckState.Checked ? 3 * scale : 0)),
                    new PointF(x + 4 * scale, y - (state == CheckState.Checked ? 3 * scale : 0)) });
            }
        }

        internal static void Status(Graphics g, PeelStage? stage, Color color, float x, float y, float scale)
        {
            var saved = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (stage == PeelStage.Finished || stage == PeelStage.Extracted)
                    g.DrawLines(pen, new[] { new Point(-5, 0), new Point(-2, 3), new Point(5, -4) });
                else if (stage == PeelStage.Failed || stage == PeelStage.Cancelled || stage == PeelStage.Stopped)
                {
                    g.DrawLine(pen, -3, -3, 3, 3);
                    g.DrawLine(pen, -3, 3, 3, -3);
                }
                else if (stage == PeelStage.Extracting || stage == PeelStage.Recognizing)
                    g.DrawArc(pen, -5, -5, 10, 10, -75, 275);
                else
                {
                    g.DrawEllipse(pen, -5, -5, 10, 10);
                    g.DrawLine(pen, 0, -2, 0, 0);
                    g.DrawLine(pen, 0, 0, 2, 1);
                }
            }
            g.Restore(saved);
        }
    }

    internal sealed class SelectAllBox : CheckBox
    {
        internal SelectAllBox()
        {
            AutoCheck = false;
            AccessibleName = "全选或取消全选已完成的源文件";
            Margin = Padding.Empty;
            Dock = DockStyle.Fill;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            int side = (int)Math.Round(15 * scale);
            var box = new Rectangle((int)(9 * scale), (Height - side) / 2, side, side);
            TaskGlyph.Check(e.Graphics, box, CheckState, scale);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(box, 3, 3));
        }
    }

    internal sealed class BatchList : ListBox
    {
        private readonly ToolTip pathTip = new ToolTip { AutoPopDelay = 10000 };
        private int hovered = -1;

        internal event EventHandler DeleteSelectionChanged;

        internal BatchList()
        {
            AccessibleName = "批量解压文件";
            AccessibleDescription = "成功解压的文件默认勾选。按空格键可切换当前文件的勾选。";
            BorderStyle = BorderStyle.None;
            BackColor = Color.White;
            ForeColor = Palette.Ink;
            DrawMode = DrawMode.OwnerDrawFixed;
            IntegralHeight = false;
            ItemHeight = 32;
            DpiChangedAfterParent += (sender, e) => SetItemHeight();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            SetItemHeight();
        }

        private void SetItemHeight()
        {
            ItemHeight = Math.Max(Font.Height + 8, 32 * DeviceDpi / 96);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0)
                return;

            var job = (PeelJobView)Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(BackColor))
                e.Graphics.FillRectangle(fill, e.Bounds);

            float scale = DeviceDpi / 96f;
            Rectangle row = Rectangle.Inflate(e.Bounds, -1, -1);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool active = job.Stage == PeelStage.Extracting;
            if (selected || active)
                Palette.Surface(e.Graphics, row, 6 * scale, Palette.Wash, selected && !active ? Palette.Line : Color.Empty);

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            Color statusColor = PeelJobView.ColorFor(job.Stage);
            const string largestStatus = "正在解压";
            int inset = (int)(9 * scale);
            int height = (int)(21 * scale);
            int width = TextRenderer.MeasureText(e.Graphics, largestStatus, Font).Width + 2 * inset + (int)(17 * scale);
            var badge = new Rectangle(row.Right - width - inset, row.Top + (row.Height - height) / 2, width, height);
            Color tint = Color.FromArgb(22, statusColor);
            Palette.Surface(e.Graphics, badge, height / 2f, tint, Color.Empty);
            TaskGlyph.Status(e.Graphics, job.Stage, statusColor, badge.Left + 14 * scale, badge.Top + badge.Height / 2f, scale);
            var label = Rectangle.FromLTRB(badge.Left + (int)(23 * scale), badge.Top, badge.Right - (int)(3 * scale), badge.Bottom);
            TextRenderer.DrawText(e.Graphics, PeelJobView.StatusFor(job.Stage), Font, label, statusColor, flags);
            Rectangle checkbox = CheckboxBounds(row);
            if (job.CanDelete)
                TaskGlyph.Check(e.Graphics, checkbox, job.DeleteSelected ? CheckState.Checked : CheckState.Unchecked, scale);
            int iconX = checkbox.Right + inset;
            DrawArchive(e.Graphics, iconX, row.Top + row.Height / 2, scale, job.Format);
            int textLeft = iconX + (int)(23 * scale);
            var filename = Rectangle.FromLTRB(textLeft, row.Top, Math.Max(textLeft, badge.Left - inset), row.Bottom);
            TextRenderer.DrawText(e.Graphics, job.Name, Font, filename, Palette.Ink, flags);

            if ((e.State & DrawItemState.Focus) != 0)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(row, -2, -2), Palette.Accent, Palette.Wash);
        }

        private static void DrawArchive(Graphics g, int x, int y, float scale, string format)
        {
            Color color = format == ".7z" ? Color.FromArgb(103, 86, 190) :
                format == ".rar" ? Color.FromArgb(55, 112, 180) : format == ".zip" ? Palette.Amber : Palette.Muted;
            var saved = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(scale, scale);
            using (var pen = new Pen(color, 1.4f) { LineJoin = LineJoin.Round })
            {
                g.DrawPolygon(pen, new[] { new Point(2, -8), new Point(11, -8), new Point(15, -4),
                    new Point(15, 8), new Point(2, 8) });
                g.DrawLines(pen, new[] { new Point(10, -8), new Point(10, -3), new Point(15, -3) });
                for (int i = 0; i < 4; i++)
                    g.DrawLine(pen, 6, -6 + 2 * i, 7 + i % 2, -6 + 2 * i);
                g.DrawRectangle(pen, 5, 2, 3, 3);
            }
            g.Restore(saved);
        }

        private Rectangle CheckboxBounds(Rectangle item)
        {
            float scale = DeviceDpi / 96f;
            int size = (int)Math.Round(15 * scale);
            return new Rectangle(item.Left + (int)(9 * scale), item.Top + (item.Height - size) / 2, size, size);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int index = IndexFromPoint(e.Location);
            if (e.Button != MouseButtons.Left || index < 0)
                return;
            Rectangle row = GetItemRectangle(index);
            if (e.X < CheckboxBounds(row).Right + 5 * DeviceDpi / 96)
                ToggleDelete(index);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && SelectedIndex >= 0)
            {
                ToggleDelete(SelectedIndex);
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        private void ToggleDelete(int index)
        {
            var job = (PeelJobView)Items[index];
            if (!job.CanDelete)
                return;
            job.DeleteSelected = !job.DeleteSelected;
            Invalidate(GetItemRectangle(index));
            if (DeleteSelectionChanged != null)
                DeleteSelectionChanged(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexFromPoint(e.Location);
            if (index == hovered)
                return;
            hovered = index;
            pathTip.SetToolTip(this, index < 0 ? null : ((PeelJobView)Items[index]).Path);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = -1;
            pathTip.SetToolTip(this, null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                pathTip.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class PeelJobView
    {
        internal readonly string Path;
        internal readonly string Name;
        internal readonly List<PeelUpdate> LayerUpdates = new List<PeelUpdate>();
        internal PeelUpdate Latest;
        internal string Format;
        internal string Transfer = string.Empty;
        internal long SampleTime;
        internal ulong SampleBytes;
        internal string Metric = string.Empty;
        internal int? Percent = 0;
        internal SourceArchiveFile[] Sources;
        internal bool DeleteSelected;
        internal string Notice;

        internal PeelJobView(string path)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path);
            Format = System.IO.Path.GetExtension(Name).ToLowerInvariant();
            if (string.IsNullOrEmpty(Name))
                Name = path;
        }

        internal PeelStage? Stage { get { return Latest == null ? (PeelStage?)null : Latest.Stage; } }
        internal bool CanDelete { get { return Stage == PeelStage.Finished && Sources != null && Sources.Length > 0; } }
        internal bool Done { get { return Stage == PeelStage.Finished || Stage == PeelStage.Failed ||
            Stage == PeelStage.Cancelled || Stage == PeelStage.Stopped; } }

        internal static string StatusFor(PeelStage? stage)
        {
            switch (stage)
            {
                case PeelStage.Recognizing: return "正在识别";
                case PeelStage.AwaitingPassword: return "等待密码";
                case PeelStage.Extracting: return "正在解压";
                case PeelStage.Extracted: return "已解压";
                case PeelStage.Finished: return "已完成";
                case PeelStage.Failed: return "处理失败";
                case PeelStage.Cancelled: return "已取消";
                case PeelStage.Stopped: return "已停止";
                case PeelStage.NotStarted: return "未处理";
                default: return "等待解压";
            }
        }

        internal static Color ColorFor(PeelStage? stage)
        {
            switch (stage)
            {
                case PeelStage.Recognizing:
                case PeelStage.Extracting: return Palette.Accent;
                case PeelStage.AwaitingPassword:
                case PeelStage.Stopped:
                case PeelStage.Cancelled: return Palette.Amber;
                case PeelStage.Extracted:
                case PeelStage.Finished: return Palette.Green;
                case PeelStage.Failed: return Palette.Red;
                default: return Palette.Muted;
            }
        }

        public override string ToString()
        {
            return Name;
        }
    }
}
