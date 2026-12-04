using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZipPeel
{
    internal sealed class MainForm : Form
    {
        private readonly Icon windowIcon = AppIcon.Load(SystemInformation.IconSize.Width);
        private readonly Font titleFont = new Font("Segoe UI", 22F, FontStyle.Bold);
        private readonly Font headingFont = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold);
        private readonly Font sectionFont = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
        private readonly DropArea drop;
        private readonly TextBox password;
        private readonly Control passwordField;
        private readonly Label phase;
        private readonly Label phaseDot;
        private readonly Label metric;
        private readonly ProgressTrack progress;
        private readonly RowStyle statusRow;
        private readonly TextBox detail;
        private readonly LayerHistory history;
        private readonly TextBox result;
        private bool busy;

        internal MainForm()
        {
            Text = "ZipPeel";
            Icon = windowIcon;
            Font = new Font("Microsoft YaHei UI", 10F);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(704, 616);
            MinimumSize = new Size(540, 616);
            BackColor = Palette.Canvas;
            ForeColor = Palette.Ink;

            var layout = Rows(50, 115, 78, -1, 76);
            layout.Padding = new Padding(24, 14, 24, 18);
            layout.BackColor = Palette.Canvas;

            var title = Caption("ZipPeel");
            title.Font = titleFont;
            var formats = Caption("ZIP  ·  RAR  ·  7z");
            formats.ForeColor = Palette.Muted;
            formats.TextAlign = ContentAlignment.MiddleRight;
            var masthead = Line(Palette.Canvas, 0, 132);
            masthead.Margin = new Padding(0, 0, 0, 6);
            masthead.Controls.Add(title, 0, 0);
            masthead.Controls.Add(formats, 1, 0);
            layout.Controls.Add(masthead, 0, 0);

            drop = new DropArea { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14) };
            drop.Click += OnPickFile;
            drop.DragEnter += OnDragEnter;
            drop.DragLeave += (sender, e) => drop.Highlight(false);
            drop.DragDrop += OnDrop;
            layout.Controls.Add(drop, 0, 1);

            password = Input("初始密码");
            passwordField = PasswordField(password, Palette.Canvas);
            var initial = Rows(25, -1);
            initial.BackColor = Palette.Canvas;
            initial.Margin = new Padding(0, 0, 0, 17);
            initial.Controls.Add(Heading("初始密码（可选）"), 0, 0);
            initial.Controls.Add(passwordField, 0, 1);
            layout.Controls.Add(initial, 0, 2);

            phase = Caption("等待文件");
            phase.Font = sectionFont;
            phase.AutoEllipsis = true;
            phaseDot = Caption("●");
            phaseDot.ForeColor = Palette.Muted;
            phaseDot.AccessibleRole = AccessibleRole.None;
            metric = Caption(string.Empty);
            metric.AutoSize = true;
            metric.TextAlign = ContentAlignment.MiddleRight;
            metric.ForeColor = Palette.Accent;
            var heading = Line(Color.White, 20, 0, -1);
            heading.Controls.Add(phaseDot, 0, 0);
            heading.Controls.Add(phase, 1, 0);
            heading.Controls.Add(metric, 2, 0);
            progress = new ProgressTrack { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 3) };
            detail = new TextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
                BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Palette.Muted,
                AccessibleName = "处理详情", Margin = new Padding(0, 5, 0, 0)
            };
            history = new LayerHistory { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var workspace = Rows(31, 13, 30, 1, 36, -1);
            statusRow = workspace.RowStyles[2];
            workspace.Controls.Add(heading, 0, 0);
            workspace.Controls.Add(progress, 0, 1);
            workspace.Controls.Add(detail, 0, 2);
            workspace.Controls.Add(new Panel { BackColor = Palette.Line, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 3);
            workspace.Controls.Add(Heading("逐层记录"), 0, 4);
            workspace.Controls.Add(history, 0, 5);
            var card = new Card { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(17, 10, 17, 12) };
            card.Controls.Add(workspace);
            layout.Controls.Add(card, 0, 3);

            result = Input("结果路径");
            result.ReadOnly = true;
            var destination = Rows(23, -1);
            destination.BackColor = Palette.Canvas;
            destination.Margin = new Padding(0, 14, 0, 2);
            destination.Controls.Add(Heading("结果路径"), 0, 0);
            destination.Controls.Add(new InputSurface(result), 0, 1);
            layout.Controls.Add(destination, 0, 4);
            Controls.Add(layout);
            FormClosing += (sender, e) => { if (busy) e.Cancel = true; };
        }

        private static TableLayoutPanel Rows(params int[] heights)
        {
            var rows = new TableLayoutPanel { ColumnCount = 1, RowCount = heights.Length, Dock = DockStyle.Fill, BackColor = Color.White, Margin = Padding.Empty };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in heights)
                rows.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            return rows;
        }

        private static Label Caption(string text)
        {
            return new Label
            {
                Text = text, ForeColor = Palette.Ink, Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
            };
        }

        private Label Heading(string text)
        {
            var label = Caption(text);
            label.Font = sectionFont;
            return label;
        }

        private static TableLayoutPanel Line(Color background, params int[] widths)
        {
            var row = new TableLayoutPanel { ColumnCount = widths.Length, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = background };
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (int width in widths)
                row.ColumnStyles.Add(width == 0 ? new ColumnStyle(SizeType.Percent, 100) :
                    width < 0 ? new ColumnStyle(SizeType.AutoSize) : new ColumnStyle(SizeType.Absolute, width));
            return row;
        }

        private static TextBox Input(string accessibleName)
        {
            return new TextBox
            {
                Dock = DockStyle.Top, Margin = Padding.Empty, AccessibleName = accessibleName,
                BackColor = Palette.Field, ForeColor = Palette.Ink
            };
        }

        private static TableLayoutPanel PasswordField(TextBox entry, Color background)
        {
            var reveal = new PasswordToggle
            {
                Dock = DockStyle.Fill, Margin = new Padding(10, 0, 0, 0), TabIndex = 1
            };
            entry.UseSystemPasswordChar = !reveal.Checked;
            reveal.CheckedChanged += (sender, e) => entry.UseSystemPasswordChar = !reveal.Checked;

            var field = Line(background, 0, 114);
            field.Controls.Add(new InputSurface(entry) { BackColor = background }, 0, 0);
            field.Controls.Add(reveal, 1, 0);
            return field;
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            bool accepted = !busy && paths != null && paths.Length == 1;
            e.Effect = accepted ? DragDropEffects.Copy : DragDropEffects.None;
            drop.Highlight(accepted);
        }

        private async void OnDrop(object sender, DragEventArgs e)
        {
            drop.Highlight(false);
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null && paths.Length == 1)
                await ProcessFileAsync(paths[0]);
        }

        private async void OnPickFile(object sender, EventArgs e)
        {
            if (busy)
                return;
            string path;
            using (var dialog = new OpenFileDialog
            {
                Title = "选择压缩包或分卷", Filter = "所有文件 (*.*)|*.*",
                CheckFileExists = true, Multiselect = false, RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                path = dialog.FileName;
            }
            await ProcessFileAsync(path);
        }

        private async Task ProcessFileAsync(string path)
        {
            if (busy)
                return;
            if (!File.Exists(path))
            {
                detail.Text = "请选择或拖入一个可读取的文件。";
                return;
            }

            busy = true;
            drop.Enabled = false;
            passwordField.Enabled = false;
            string initialPassword = password.Text;
            password.Clear();
            history.Clear();
            try
            {
                string folder = await Task.Run(() => Peeler.Run(path, initialPassword,
                    update => Invoke(new Action(() => ShowUpdate(update))),
                    (bytes, total) => Invoke(new Action(() => ShowProgress(bytes, total))),
                    (layer, archive) => (string)Invoke(new Func<string>(() => AskPassword(layer, archive)))));
                if (folder != null)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
                    }
                    catch (Exception ex)
                    {
                        detail.Text = "无法打开结果文件夹。" + ex.Message;
                    }
                }
            }
            catch (Exception ex)
            {
                ShowUpdate(new PeelUpdate(0, path, PeelStage.Failed, result.Text, ex.Message));
            }
            finally
            {
                passwordField.Enabled = true;
                busy = false;
                drop.Enabled = true;
            }
        }

        private void ShowUpdate(PeelUpdate update)
        {
            string name = Path.GetFileName(update.Archive);
            string status;
            Color color;
            int? percent = 0;
            switch (update.Stage)
            {
                case PeelStage.Recognizing: status = "正在识别"; color = Palette.Accent; percent = null; break;
                case PeelStage.Unsupported: status = "无需解压"; color = Palette.Muted; break;
                case PeelStage.AwaitingPassword: status = "等待密码"; color = Palette.Amber; break;
                case PeelStage.Cancelled: status = "已取消"; color = Palette.Amber; break;
                case PeelStage.Extracting: status = "正在解压"; color = Palette.Accent; percent = null; break;
                case PeelStage.Extracted: status = "已解压"; color = Palette.Green; percent = 100; break;
                case PeelStage.Finished: status = "已解压 " + update.Layer + " 层"; color = Palette.Green; percent = 100; break;
                default: status = "处理失败"; color = Palette.Red; break;
            }

            bool jobFinished = update.Stage == PeelStage.Finished;
            phase.Text = update.Layer == 0 || jobFinished ? status : "第 " + update.Layer + " 层 · " + status;
            phase.ForeColor = color;
            phaseDot.ForeColor = color;
            metric.ForeColor = color;
            metric.Text = percent == 100 ? "100%" : string.Empty;
            progress.Display(percent, color);
            bool failed = update.Stage == PeelStage.Failed;
            statusRow.Height = (failed ? 62 : 30) * DeviceDpi / 96f;
            detail.ScrollBars = failed ? ScrollBars.Vertical : ScrollBars.None;
            detail.Text = update.Stage == PeelStage.Unsupported ? "所选文件不是可剥离的 ZIP、RAR 或 7z 压缩包。" : update.Detail ?? name;
            result.Text = update.ResultPath ?? string.Empty;
            if (update.Layer > 0 && !jobFinished)
                history.Record(update, name, status, color);
        }

        private void ShowProgress(ulong written, long? total)
        {
            if (total.GetValueOrDefault() > 0)
            {
                int percent = (int)Math.Min(99, 100.0 * written / total.Value);
                metric.Text = "约 " + percent + "%";
                progress.Display(percent, Palette.Accent);
            }
            else
            {
                metric.Text = "写入 " + (written >= 1024 * 1024 ? (written / (1024.0 * 1024)).ToString("0.0") + " MB" : (written / 1024) + " KB");
            }
        }

        private string AskPassword(int layer, string archive)
        {
            TextBox entry;
            using (var dialog = CreatePasswordDialog(layer, archive, out entry))
                return dialog.ShowDialog(this) == DialogResult.OK ? entry.Text : null;
        }

        private Form CreatePasswordDialog(int layer, string archive, out TextBox entry)
        {
            var dialog = new Form
            {
                Text = "ZipPeel", Icon = windowIcon, Font = Font, AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
                BackColor = Color.White, ForeColor = Palette.Ink, FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, ClientSize = new Size(446, 213)
            };
            var content = Rows(34, 33, 53, -1);
            content.Padding = new Padding(22, 15, 22, 20);
            var title = Caption("输入解压密码");
            title.Font = headingFont;
            var info = Caption("第 " + layer + " 层 · " + Path.GetFileName(archive));
            info.AutoEllipsis = true;
            info.ForeColor = Palette.Muted;
            entry = Input("当前层密码");
            var field = PasswordField(entry, Color.White);
            field.Margin = new Padding(0, 3, 0, 12);
            var cancel = new DialogButton(false) { Text = "取消", DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill, Margin = Padding.Empty };
            var confirm = new DialogButton(true) { Text = "重试解压", DialogResult = DialogResult.OK, Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0) };
            var actions = Line(Color.White, 0, 82, 107);
            actions.Margin = new Padding(0, 16, 0, 0);
            actions.Controls.Add(cancel, 1, 0);
            actions.Controls.Add(confirm, 2, 0);
            content.Controls.Add(title, 0, 0);
            content.Controls.Add(info, 0, 1);
            content.Controls.Add(field, 0, 2);
            content.Controls.Add(actions, 0, 3);
            dialog.Controls.Add(content);
            dialog.AcceptButton = confirm;
            dialog.CancelButton = cancel;
            dialog.ActiveControl = entry;
            return dialog;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                windowIcon.Dispose();
                titleFont.Dispose();
                headingFont.Dispose();
                sectionFont.Dispose();
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
