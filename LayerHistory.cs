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
        private readonly TableLayoutPanel header;
        private readonly Label empty;
        private readonly Dictionary<int, HistoryRow> layers = new Dictionary<int, HistoryRow>();
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 10000 };

        internal LayerHistory()
        {
            AccessibleName = "逐层解压记录";
            BackColor = Color.White;
            var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            header = MakeRow("层", "压缩包", "状态", Palette.Field);
            header.ForeColor = Palette.Muted;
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
            viewport.Layout += (sender, e) => AlignHeader();
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(viewport, 0, 1);
            Controls.Add(layout);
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
            AlignHeader();
        }

        internal void Record(PeelUpdate update, string name, string status, Color color)
        {
            HistoryRow row;
            if (!layers.TryGetValue(update.Layer, out row))
            {
                empty.Visible = false;
                var panel = MakeRow(update.Layer.ToString(), name, status, Color.White, DeviceDpi / 96f);
                row = new HistoryRow(panel);
                layers.Add(update.Layer, row);
                int index = rows.RowCount++;
                rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 32 * DeviceDpi / 96f));
                rows.Controls.Add(panel, 0, index);
                viewport.ScrollControlIntoView(panel);
                AlignHeader();
            }

            if (update.Stage == PeelStage.AwaitingPassword)
                row.Prompts++;
            row.Archive.Text = name;
            tips.SetToolTip(row.Archive, update.Archive);
            row.Status.Text = row.Prompts == 0 ? status : status + " · 密码提示 " + row.Prompts + " 次";
            row.Status.ForeColor = color;
            tips.SetToolTip(row.Status, update.Detail ?? row.Status.Text);
        }

        private void AlignHeader()
        {
            int width = viewport.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
            if (header.Padding.Right != width)
                header.Padding = new Padding(0, 0, width, 0);
        }

        private static TableLayoutPanel MakeRow(string layer, string archive, string status, Color color, float scale = 1)
        {
            var row = new TableLayoutPanel
            {
                ColumnCount = 3, RowCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = color
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 53 * scale));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 167 * scale));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            row.RowStyles.Add(new RowStyle(SizeType.Absolute, scale));
            row.Controls.Add(Cell(layer), 0, 0);
            row.Controls.Add(Cell(archive), 1, 0);
            row.Controls.Add(Cell(status), 2, 0);
            var separator = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Palette.Line };
            row.Controls.Add(separator, 0, 1);
            row.SetColumnSpan(separator, 3);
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
            internal readonly Label Archive;
            internal readonly Label Status;
            internal int Prompts;

            internal HistoryRow(TableLayoutPanel row)
            {
                Archive = (Label)row.GetControlFromPosition(1, 0);
                Status = (Label)row.GetControlFromPosition(2, 0);
            }
        }
    }
}
