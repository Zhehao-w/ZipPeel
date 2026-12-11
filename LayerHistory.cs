using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ZipPeel
{
    internal sealed class LayerHistory : Panel
    {
        private readonly Panel viewport;
        private readonly TableLayoutPanel rows;
        private Marker last;
        private readonly Label empty;
        private readonly Dictionary<int, HistoryRow> layers = new Dictionary<int, HistoryRow>();
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 10000 };

        internal LayerHistory()
        {
            AccessibleName = "逐层解压记录";
            BackColor = Color.White;
            viewport = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, TabStop = true };
            rows = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
                Dock = DockStyle.Top, Margin = Padding.Empty
            };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            empty = new Label
            {
                Text = "暂无解压记录", Dock = DockStyle.Fill, ForeColor = Palette.Muted, TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.White, Margin = Padding.Empty
            };
            viewport.Controls.Add(empty);
            viewport.Controls.Add(rows);
            Controls.Add(viewport);
        }

        internal void Clear()
        {
            tips.RemoveAll();
            rows.SuspendLayout();
            while (rows.Controls.Count > 0)
                rows.Controls[0].Dispose();
            rows.RowStyles.Clear();
            rows.RowCount = 0;
            layers.Clear();
            rows.ResumeLayout();
            viewport.AutoScrollPosition = Point.Empty;
            empty.Visible = true;
            last = null;
        }

        internal void Record(PeelUpdate update, string name, string status, Color color)
        {
            HistoryRow row;
            if (!layers.TryGetValue(update.Layer, out row))
            {
                empty.Visible = false;
                var panel = MakeRow(update.Layer, name, status, DeviceDpi / 96f);
                row = new HistoryRow(panel);
                layers.Add(update.Layer, row);
                int index = rows.RowCount++;
                rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 36 * DeviceDpi / 96f));
                rows.Controls.Add(panel, 0, index);
                viewport.ScrollControlIntoView(panel);
                if (last != null)
                {
                    last.HasNext = true;
                    last.Invalidate();
                }
                last = row.Node;
            }

            if (update.Stage == PeelStage.AwaitingPassword)
                row.Prompts++;
            row.Node.Stage = update.Stage;
            row.Node.Invalidate();
            row.Archive.Text = name;
            tips.SetToolTip(row.Archive, update.Archive);
            row.Status.Text = row.Prompts == 0 ? status : status + " · 密码提示 " + row.Prompts + " 次";
            row.Status.ForeColor = color;
            tips.SetToolTip(row.Status, update.Detail ?? row.Status.Text);
        }

        private sealed class Marker : Control
        {
            internal bool HasPrevious;
            internal bool HasNext;
            internal PeelStage Stage;

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float scale = DeviceDpi / 96f;
                float x = Width / 2f;
                float y = Height / 2f;
                using (var pen = new Pen(Palette.Line, 1.5f * scale))
                {
                    if (HasPrevious)
                        g.DrawLine(pen, x, 0, x, y);
                    if (HasNext)
                        g.DrawLine(pen, x, y, x, Height);
                }
                Color color = PeelJobView.ColorFor(Stage);
                float radius = 10 * scale;
                g.FillEllipse(Brushes.White, x - radius, y - radius, 2 * radius, 2 * radius);
                using (var brush = new SolidBrush(Color.FromArgb(26, color)))
                    g.FillEllipse(brush, x - radius, y - radius, 2 * radius, 2 * radius);
                TaskGlyph.Status(g, Stage, color, x, y, scale);
            }
        }

        private static TableLayoutPanel MakeRow(int layer, string archive, string status, float scale)
        {
            var row = new TableLayoutPanel
            {
                ColumnCount = 4, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.White
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28 * scale));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88 * scale));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.Controls.Add(new Marker { HasPrevious = layer > 1, Margin = Padding.Empty, Dock = DockStyle.Fill }, 0, 0);
            var number = Cell("第 " + layer + " 层");
            number.ForeColor = Palette.Muted;
            row.Controls.Add(number, 1, 0);
            row.Controls.Add(Cell(archive), 2, 0);
            var state = Cell(status);
            state.AutoSize = true;
            state.TextAlign = ContentAlignment.MiddleRight;
            row.Controls.Add(state, 3, 0);
            return row;
        }

        private static Label Cell(string value)
        {
            return new Label
            {
                Text = value, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(7, 0, 4, 0),
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                tips.Dispose();
            base.Dispose(disposing);
        }

        private sealed class HistoryRow
        {
            internal readonly Marker Node;
            internal readonly Label Archive;
            internal readonly Label Status;
            internal int Prompts;

            internal HistoryRow(TableLayoutPanel row)
            {
                Node = (Marker)row.GetControlFromPosition(0, 0);
                Archive = (Label)row.GetControlFromPosition(2, 0);
                Status = (Label)row.GetControlFromPosition(3, 0);
            }
        }
    }
}
