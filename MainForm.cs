using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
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
        private readonly ArchiveTools archiveTools;
        private readonly ToolPicker toolPicker;
        private readonly TextBox password;
        private readonly Control passwordField;
        private readonly Label phase;
        private readonly Label phaseDot;
        private readonly Label metric;
        private readonly Label transfer;
        private readonly Label activity;
        private readonly SelectAllBox selectAll;
        private readonly Font metricFont = new Font("Segoe UI", 12, FontStyle.Bold);
        private int completed;
        private readonly ProgressTrack progress;
        private readonly Button stopExtraction;
        private readonly RowStyle statusRow;
        private readonly TextBox detail;
        private readonly LayerHistory history;
        private readonly RowStyle dropRow;
        private readonly RowStyle passwordRow;
        private readonly RowStyle batchRow;
        private readonly Card batchCard;
        private readonly BatchList batchList;
        private readonly Label batchSummary;
        private readonly Label result;
        private readonly Button openResult;
        private readonly Button copyResult;
        private readonly Button deleteSource;
        private readonly ToolTip resultTip = new ToolTip { AutoPopDelay = 10000 };
        private readonly PasswordMemory passwords = new PasswordMemory();
        private PeelJobView[] jobs = new PeelJobView[0];
        private PeelJobView selectedJob;
        private CancellationTokenSource stopRequest;
        private int activeIndex = -1;
        private bool batchVisible;
        private bool busy;

        internal MainForm()
        {
            Text = "ZipPeel";
            Icon = windowIcon;
            Font = new Font("Microsoft YaHei UI", 10F);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(704, 610);
            MinimumSize = new Size(540, 616);
            BackColor = Palette.Canvas;
            ForeColor = Palette.Ink;

            var layout = Rows(56, 112, 60, 0, -1, 76);
            dropRow = layout.RowStyles[1];
            passwordRow = layout.RowStyles[2];
            batchRow = layout.RowStyles[3];
            layout.Padding = new Padding(24, 14, 24, 18);
            layout.BackColor = Palette.Canvas;

            var title = Caption("ZipPeel");
            title.Font = titleFont;
            title.AutoSize = true;
            var version = Caption("v" + typeof(MainForm).Assembly.GetName().Version.ToString(3));
            version.ForeColor = Palette.Muted;
            version.Margin = new Padding(10, 4, 0, 0);
            archiveTools = ArchiveTools.Discover();
            toolPicker = new ToolPicker(archiveTools.Choices()) { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) };
            var toolLabel = Caption("解压工具");
            toolLabel.AutoSize = true;
            toolLabel.Dock = DockStyle.None;
            toolLabel.Anchor = AnchorStyles.Right;
            toolLabel.ForeColor = Palette.Muted;
            toolLabel.TextAlign = ContentAlignment.MiddleRight;
            toolLabel.Margin = new Padding(0, 0, 12, 0);
            var masthead = Line(Palette.Canvas, 43, -1, 0, -1, 156);
            var logo = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            logo.Paint += (sender, e) =>
            {
                int size = 34 * DeviceDpi / 96;
                e.Graphics.DrawIcon(windowIcon, new Rectangle(0, (logo.Height - size) / 2, size, size));
            };
            masthead.Controls.Add(logo, 0, 0);
            masthead.Margin = new Padding(0, 0, 0, 6);
            masthead.Controls.Add(title, 1, 0);
            masthead.Controls.Add(version, 2, 0);
            masthead.Controls.Add(toolLabel, 3, 0);
            masthead.Controls.Add(toolPicker, 4, 0);
            layout.Controls.Add(masthead, 0, 0);

            drop = new DropArea { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14) };
            drop.Click += OnPickFile;
            drop.DragEnter += OnDragEnter;
            drop.DragLeave += (sender, e) => drop.Highlight(false);
            drop.DragDrop += OnDrop;
            layout.Controls.Add(drop, 0, 1);

            password = Input("初始密码（可选）");
            passwordField = new InputSurface(password) { Margin = new Padding(0, 0, 0, 16) };
            layout.Controls.Add(passwordField, 0, 2);

            batchSummary = Caption(string.Empty);
            batchSummary.AutoEllipsis = true;
            batchSummary.TextAlign = ContentAlignment.MiddleRight;
            batchSummary.ForeColor = Palette.Muted;
            batchSummary.TextChanged += (sender, e) => resultTip.SetToolTip(batchSummary, batchSummary.Text);
            var batchTitle = Heading("批量任务");
            batchTitle.AutoSize = true;
            var batchHeader = Line(Color.White, 34, -1, 0);
            selectAll = new SelectAllBox();
            selectAll.Click += (sender, e) =>
            {
                bool check = selectAll.CheckState != CheckState.Checked;
                foreach (var job in jobs)
                    job.DeleteSelected = check && job.CanDelete;
                batchList.Invalidate();
                UpdateDeleteAction();
            };
            batchHeader.Controls.Add(selectAll, 0, 0);
            batchHeader.Controls.Add(batchTitle, 1, 0);
            batchHeader.Controls.Add(batchSummary, 2, 0);
            batchList = new BatchList { Dock = DockStyle.Fill, Margin = new Padding(0, 1, 0, 0) };
            batchList.SelectedIndexChanged += (sender, e) => SelectJob(batchList.SelectedItem as PeelJobView);
            batchList.DeleteSelectionChanged += (sender, e) => UpdateDeleteAction();
            var batchLayout = Rows(30, -1);
            batchLayout.Controls.Add(batchHeader, 0, 0);
            batchLayout.Controls.Add(batchList, 0, 1);
            batchCard = new Card
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(14, 7, 14, 7), Visible = false
            };
            batchCard.Controls.Add(batchLayout);
            layout.Controls.Add(batchCard, 0, 3);

            phase = Caption("等待文件");
            phase.Font = sectionFont;
            phase.AutoEllipsis = true;
            phaseDot = Caption("●");
            phaseDot.ForeColor = Palette.Muted;
            phaseDot.AccessibleRole = AccessibleRole.None;
            metric = Caption(string.Empty);
            metric.AutoSize = true;
            metric.Font = metricFont;
            metric.TextAlign = ContentAlignment.MiddleRight;
            metric.ForeColor = Palette.Accent;
            stopExtraction = new DialogButton(false)
            {
                Text = "停止", AccessibleName = "停止解压", ForeColor = Palette.Red, Visible = false,
                AutoSize = true, Dock = DockStyle.Fill, MinimumSize = new Size(59, 0), Margin = new Padding(8, 1, 0, 2)
            };
            stopExtraction.Click += (sender, e) => RequestStop();
            var heading = Line(Color.White, 20, 0, -1, -1);
            heading.Controls.Add(phaseDot, 0, 0);
            heading.Controls.Add(phase, 1, 0);
            heading.Controls.Add(metric, 2, 0);
            heading.Controls.Add(stopExtraction, 3, 0);
            progress = new ProgressTrack { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 3) };
            detail = new TextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
                BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Palette.Muted,
                AccessibleName = "处理详情", Margin = new Padding(0, 5, 0, 0)
            };
            history = new LayerHistory { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var workspace = Rows(31, 15, 30, 1, 36, -1);
            statusRow = workspace.RowStyles[2];
            workspace.Controls.Add(heading, 0, 0);
            workspace.Controls.Add(progress, 0, 1);
            var details = Line(Color.White, 0, -1);
            transfer = Caption(string.Empty);
            transfer.AutoSize = true;
            transfer.ForeColor = Palette.Muted;
            transfer.Margin = new Padding(8, 0, 0, 0);
            activity = Caption(string.Empty);
            activity.AutoEllipsis = true;
            activity.ForeColor = Palette.Muted;
            details.Controls.Add(activity, 0, 0);
            details.Controls.Add(transfer, 1, 0);
            var infoPanel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            detail.Visible = false;
            infoPanel.Controls.Add(detail);
            infoPanel.Controls.Add(details);
            workspace.Controls.Add(infoPanel, 0, 2);
            workspace.Controls.Add(new Panel { BackColor = Palette.Line, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 3);
            workspace.Controls.Add(Heading("逐层记录"), 0, 4);
            workspace.Controls.Add(history, 0, 5);
            var card = new Card { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(17, 10, 17, 12) };
            card.Controls.Add(workspace);
            layout.Controls.Add(card, 0, 4);

            result = Caption(string.Empty);
            result.AutoEllipsis = true;
            openResult = new DialogButton(false)
            {
                Text = "打开", AccessibleName = "打开结果文件夹", Visible = false, Dock = DockStyle.Fill,
                AutoSize = true, MinimumSize = new Size(62, 0), Margin = new Padding(10, 3, 0, 3)
            };
            openResult.Click += OnOpenResult;
            copyResult = new DialogButton(false)
            {
                Text = "复制", AccessibleName = "复制结果路径", Visible = false, Dock = DockStyle.Fill,
                AutoSize = true, MinimumSize = new Size(68, 0), Margin = new Padding(8, 3, 0, 3)
            };
            copyResult.Click += OnCopyResult;
            deleteSource = new DialogButton(false)
            {
                Text = "删除源文件", ForeColor = Palette.Red, Visible = false, Dock = DockStyle.Fill,
                AutoSize = true, MinimumSize = new Size(100, 0), Margin = new Padding(8, 3, 0, 3)
            };
            deleteSource.Click += OnDeleteSource;
            var resultRow = Line(Palette.Canvas, 0, -1, -1, -1);
            resultRow.Controls.Add(result, 0, 0);
            resultRow.Controls.Add(openResult, 1, 0);
            resultRow.Controls.Add(copyResult, 2, 0);
            resultRow.Controls.Add(deleteSource, 3, 0);
            var destination = Rows(23, -1);
            destination.BackColor = Palette.Canvas;
            destination.Margin = new Padding(0, 14, 0, 2);
            destination.Controls.Add(Heading("结果路径"), 0, 0);
            destination.Controls.Add(resultRow, 0, 1);
            layout.Controls.Add(destination, 0, 5);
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
                Margin = Padding.Empty, AccessibleName = accessibleName,
                BackColor = Palette.Field, ForeColor = Palette.Ink
            };
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            bool accepted = !busy && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effect = accepted ? DragDropEffects.Copy : DragDropEffects.None;
            drop.Highlight(accepted);
        }

        private async void OnDrop(object sender, DragEventArgs e)
        {
            drop.Highlight(false);
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null && paths.Length > 0)
                await ProcessFilesAsync(paths);
        }

        private async void OnPickFile(object sender, EventArgs e)
        {
            if (busy)
                return;
            string[] paths;
            using (var dialog = new OpenFileDialog
            {
                Title = "选择压缩包或分卷", Filter = "所有文件 (*.*)|*.*",
                CheckFileExists = true, Multiselect = true, RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                paths = dialog.FileNames;
            }
            await ProcessFilesAsync(paths);
        }

        private async Task ProcessFilesAsync(string[] paths)
        {
            if (busy || paths.Length == 0)
                return;
            stopRequest = new CancellationTokenSource();
            CancellationToken cancellation = stopRequest.Token;
            SetBusy(true);
            stopExtraction.Text = "停止";
            stopExtraction.Enabled = true;
            stopExtraction.Visible = true;
            ExtractionTool selected = toolPicker.Selection;
            string initialPassword = password.Text;
            try
            {
                BeginIdentification();
                string[] inputs = await Task.Run(() => PeelBatch.CollectInputs(paths, cancellation));
                cancellation.ThrowIfCancellationRequested();
                StartBatch(inputs);
                await Task.Run(() => PeelBatch.Run(inputs, initialPassword, passwords,
                    (index, update) => Invoke(new Action(() => ApplyUpdate(index, update))),
                    (index, bytes, total) => Invoke(new Action(() => ApplyProgress(index, bytes, total))),
                    (index, layer, archive, hint) => (string)Invoke(new Func<string>(() => AskPassword(index, layer, archive, hint))),
                    archiveTools, selected, cancellation));
                if (batchVisible)
                    FinishBatchSummary();
            }
            catch (OperationCanceledException)
            {
                RenderIdentification(PeelStage.Stopped, "已停止识别。所选文件尚未开始解压。");
            }
            catch (Exception ex)
            {
                RenderIdentification(PeelStage.Failed, ex.Message);
            }
            finally
            {
                stopExtraction.Visible = false;
                stopRequest.Dispose();
                stopRequest = null;
                SetBusy(false);
            }
        }

        private void RequestStop()
        {
            if (stopRequest == null || stopRequest.IsCancellationRequested)
                return;
            stopExtraction.Text = "正在停止…";
            stopExtraction.Enabled = false;
            stopRequest.Cancel();
        }

        private void SetBusy(bool value)
        {
            busy = value;
            drop.Enabled = !value;
            passwordField.Enabled = !value;
            toolPicker.Enabled = !value;
            openResult.Enabled = !value;
            UpdateDeleteAction();
        }

        private void RenderIdentification(PeelStage stage, string message)
        {
            if (stage != PeelStage.Recognizing)
                SetBatchLayout(false);
            RenderJob(new PeelJobView(string.Empty) { Latest = new PeelUpdate(0, string.Empty, stage, null, message) });
        }

        private void BeginIdentification()
        {
            jobs = new PeelJobView[0];
            activeIndex = -1;
            completed = 0;
            selectedJob = null;
            batchList.Items.Clear();
            batchSummary.Text = string.Empty;
            history.Clear();
            UpdateDeleteAction();
            RenderIdentification(PeelStage.Recognizing, "正在识别所选文件和分卷…");
        }

        private void StartBatch(string[] inputs)
        {
            jobs = inputs.Select(path => new PeelJobView(path)).ToArray();
            SetBatchLayout(jobs.Length > 1);
            batchList.BeginUpdate();
            try
            {
                if (batchVisible)
                {
                    batchSummary.Text = "共 " + jobs.Length + " 项";
                    batchList.Items.AddRange(jobs);
                    batchList.SelectedIndex = 0;
                }
            }
            finally { batchList.EndUpdate(); }
            SelectJob(jobs[0]);
        }

        private void SetBatchLayout(bool visible)
        {
            if (batchVisible == visible)
                return;

            batchVisible = visible;
            float scale = DeviceDpi / 96f;
            dropRow.Height = (visible ? 90 : 112) * scale;
            passwordRow.Height = (visible ? 56 : 60) * scale;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int listHeight = area.Height < 740 * scale ? 124 : 188;
            batchRow.Height = visible ? listHeight * scale : 0;
            batchCard.Visible = visible;
            int minimumHeight = (int)(616 * scale);
            if (visible)
                minimumHeight = Math.Max(minimumHeight, Math.Min((int)(740 * scale), area.Height));
            MinimumSize = new Size(MinimumSize.Width, minimumHeight);
            if (visible)
            {
                int nextHeight = Math.Max(Height, Math.Min((int)(786 * scale), area.Height));
                if (WindowState == FormWindowState.Normal && nextHeight <= area.Height)
                    Bounds = new Rectangle(Left, Math.Max(area.Top, Math.Min(Top, area.Bottom - nextHeight)), Width, nextHeight);
            }
        }

        private void SelectJob(PeelJobView job)
        {
            if (job == null || job == selectedJob)
                return;
            selectedJob = job;
            history.Clear();
            foreach (PeelUpdate update in job.LayerUpdates)
                RecordLayer(update);
            copyResult.Text = "复制";
            RenderJob(job);
            UpdateDeleteAction();
        }

        private void ApplyUpdate(int index, PeelUpdate update)
        {
            PeelJobView job = jobs[index];
            job.Latest = update;
            if (update.Stage == PeelStage.Finished)
            {
                completed++;
                job.Sources = update.SourceFiles;
                job.DeleteSelected = job.CanDelete;
                UpdateDeleteAction();
            }
            if (update.Stage == PeelStage.Extracting)
            {
                job.SampleTime = Stopwatch.GetTimestamp();
                job.SampleBytes = 0;
                if (update.Layer == 1)
                    job.Format = Path.GetExtension(update.Archive).ToLowerInvariant();
            }
            job.Transfer = string.Empty;
            if (batchVisible && (update.Stage == PeelStage.Recognizing || update.Stage == PeelStage.Finished))
                batchSummary.Text = "已完成 " + completed + " / " + jobs.Length;
            job.Percent = update.Stage == PeelStage.Extracted || update.Stage == PeelStage.Finished ? 100 :
                update.Stage == PeelStage.Recognizing || update.Stage == PeelStage.Extracting ? (int?)null : 0;
            job.Metric = job.Percent == 100 ? "100%" : string.Empty;
            bool recordLayer = update.Layer > 0 && update.Stage != PeelStage.Finished;
            if (recordLayer)
                job.LayerUpdates.Add(update);

            if (update.Stage != PeelStage.NotStarted && index != activeIndex)
            {
                bool follow = activeIndex < 0 || selectedJob == jobs[activeIndex];
                activeIndex = index;
                if (follow && selectedJob != job)
                {
                    batchList.SelectedIndex = index;
                    return;
                }
            }
            if (batchVisible)
                batchList.Invalidate();
            if (selectedJob != job)
                return;
            if (recordLayer)
                RecordLayer(update);
            RenderJob(job);
        }

        private void RecordLayer(PeelUpdate update)
        {
            history.Record(update, Path.GetFileName(update.Archive), PeelJobView.StatusFor(update.Stage), PeelJobView.ColorFor(update.Stage));
        }

        private void RenderJob(PeelJobView job)
        {
            PeelUpdate update = job.Latest;
            string status = PeelJobView.StatusFor(job.Stage);
            Color color = PeelJobView.ColorFor(job.Stage);
            if (job.Stage == PeelStage.Finished)
                phase.Text = "已解压 " + update.Layer + " 层";
            else if (update != null && update.Layer > 0)
                phase.Text = "第 " + update.Layer + " 层 · " + status;
            else
                phase.Text = status;
            phase.ForeColor = color;
            phaseDot.ForeColor = color;
            metric.ForeColor = color;
            ShowProgress(job);
            bool failed = job.Stage == PeelStage.Failed;
            detail.Visible = failed;
            activity.Parent.Visible = !failed;
            statusRow.Height = (failed ? (batchVisible ? 45 : 62) : 30) * DeviceDpi / 96f;
            detail.ScrollBars = failed ? ScrollBars.Vertical : ScrollBars.None;
            string message = job.Notice ?? (update == null ? job.Name : update.Detail ?? Path.GetFileName(update.Archive));
            if (failed)
                detail.Text = message;
            else
            {
                activity.Text = message;
                resultTip.SetToolTip(activity, message);
            }
            string path = update == null ? string.Empty : update.ResultPath ?? string.Empty;
            if (result.Text != path)
            {
                result.Text = path;
                resultTip.SetToolTip(result, path.Length == 0 ? null : path);
                copyResult.Text = "复制";
            }
            openResult.Visible = path.Length > 0 && job.Done;
            copyResult.Visible = path.Length > 0;
        }

        private void FinishBatchSummary()
        {
            var counts = new[]
            {
                new { Count = jobs.Count(job => job.Stage == PeelStage.Failed), Label = "失败" },
                new { Count = jobs.Count(job => job.Stage == PeelStage.Cancelled), Label = "取消" },
                new { Count = jobs.Count(job => job.Stage == PeelStage.Stopped), Label = "停止" },
                new { Count = jobs.Count(job => job.Stage == PeelStage.NotStarted), Label = "未处理" }
            };
            string remaining = string.Join("  ·  ", counts.Where(item => item.Count > 0).Select(item => item.Count + " 项" + item.Label));
            batchSummary.Text = "已完成 " + completed + " / " + jobs.Length + (remaining.Length == 0 ? "" : "  ·  " + remaining);
        }

        private void OnOpenResult(object sender, EventArgs e)
        {
            PeelJobView job = selectedJob;
            if (busy || job == null || !job.Done)
                return;
            string path = job.Latest.ResultPath;
            if (string.IsNullOrEmpty(path))
                return;
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                job.Notice = "无法打开结果文件夹。" + ex.Message;
                RenderJob(job);
            }
        }

        private void OnCopyResult(object sender, EventArgs e)
        {
            if (result.Text.Length == 0)
                return;

            try
            {
                Clipboard.SetDataObject(result.Text, true, 3, 60);
                copyResult.Text = "已复制";
            }
            catch (ExternalException)
            {
                copyResult.Text = "重试复制";
            }
        }

        private void OnDeleteSource(object sender, EventArgs e)
        {
            if (busy)
                return;

            PeelJobView[] targets = DeletionTargets();
            if (targets.Length == 0)
                return;
            SourceArchiveFile[] sourceFiles = targets.SelectMany(job => job.Sources).ToArray();
            string newline = Environment.NewLine;
            string summary = string.Join(newline, sourceFiles.Take(5).Select(source => source.Path));
            if (sourceFiles.Length > 5)
                summary += newline + "…";
            string prompt = batchVisible
                ? "将勾选的 " + targets.Length + " 项（共 " + sourceFiles.Length + " 个源文件）移到回收站？"
                : "将 " + sourceFiles.Length + " 个源文件移到回收站？";
            if (MessageBox.Show(this, prompt + newline + newline + summary, "删除源文件",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                return;

            SetBusy(true);
            try
            {
                RecycleBin.Move(sourceFiles, Handle);
                foreach (PeelJobView job in targets)
                    job.Notice = "已将源文件移到回收站。";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "未能删除源文件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                foreach (PeelJobView job in targets)
                    job.Sources = job.Sources.Where(source => File.Exists(source.Path)).ToArray();
                batchList.Invalidate();
                SetBusy(false);
                if (selectedJob != null)
                    RenderJob(selectedJob);
            }
        }

        private PeelJobView[] DeletionTargets()
        {
            if (batchVisible)
                return jobs.Where(job => job.CanDelete && job.DeleteSelected).ToArray();
            return selectedJob != null && selectedJob.CanDelete ? new[] { selectedJob } : new PeelJobView[0];
        }

        private void UpdateDeleteAction()
        {
            int count = batchVisible ? jobs.Count(job => job.CanDelete && job.DeleteSelected) : DeletionTargets().Length;
            int available = batchVisible ? jobs.Count(job => job.CanDelete) : 0;
            selectAll.Enabled = available > 0;
            selectAll.CheckState = count == 0 ? CheckState.Unchecked :
                count == available ? CheckState.Checked : CheckState.Indeterminate;
            deleteSource.Text = batchVisible && count > 0 ? "删除源文件 (" + count + ")" : "删除源文件";
            deleteSource.AccessibleName = batchVisible ? "删除勾选的源文件" : null;
            deleteSource.Enabled = !busy && count > 0;
            deleteSource.Visible = count > 0 || available > 0;
        }

        private void ApplyProgress(int index, ulong written, long? total)
        {
            PeelJobView job = jobs[index];
            if (total.GetValueOrDefault() > 0)
            {
                job.Percent = (int)Math.Min(99, 100.0 * written / total.Value);
                job.Metric = "约 " + job.Percent + "%";
            }
            else
            {
                job.Percent = null;
                job.Metric = string.Empty;
            }
            long now = Stopwatch.GetTimestamp();
            double seconds = (now - job.SampleTime) / (double)Stopwatch.Frequency;
            if (written > 0 && (seconds >= 0.5 || job.Transfer.Length == 0))
            {
                job.Transfer = "已写入 " + FormatSize(written);
                if (seconds >= 0.15 && written >= job.SampleBytes)
                {
                    job.Transfer += "  ·  " + FormatSize((written - job.SampleBytes) / seconds) + "/s";
                    job.SampleBytes = written;
                    job.SampleTime = now;
                }
            }
            if (job == selectedJob)
                ShowProgress(job);
        }

        private static string FormatSize(double bytes)
        {
            if (bytes >= 1073741824)
                return (bytes / 1073741824).ToString("0.00") + " GB";
            if (bytes >= 1048576)
                return (bytes / 1048576).ToString("0.0") + " MB";
            return (bytes / 1024).ToString("0") + " KB";
        }

        private void ShowProgress(PeelJobView job)
        {
            metric.Text = job.Metric;
            transfer.Text = job.Transfer;
            progress.Display(job.Percent, PeelJobView.ColorFor(job.Stage));
        }

        private string AskPassword(int index, int layer, string archive, string retryHint)
        {
            if (stopRequest != null && stopRequest.IsCancellationRequested)
                return null;
            string context = batchVisible ? "第 " + (index + 1) + " / " + jobs.Length + " 项 · " + jobs[index].Name : null;
            TextBox entry;
            using (var dialog = CreatePasswordDialog(layer, archive, retryHint, context, out entry))
            {
                DialogResult response = dialog.ShowDialog(this);
                if (response == DialogResult.Abort)
                    RequestStop();
                return response == DialogResult.OK ? entry.Text : null;
            }
        }

        private Form CreatePasswordDialog(int layer, string archive, string retryHint, string batchContext, out TextBox entry)
        {
            bool ambiguous = retryHint != null;
            bool inBatch = batchContext != null;
            int contextHeight = inBatch ? 26 : 0;
            var dialog = new Form
            {
                Text = "ZipPeel", Icon = windowIcon, Font = Font, AutoScaleDimensions = new SizeF(96, 96), AutoScaleMode = AutoScaleMode.Dpi,
                BackColor = Color.White, ForeColor = Palette.Ink, FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, ClientSize = new Size(446, (ambiguous ? 257 : 213) + contextHeight)
            };
            var content = Rows(34, contextHeight, 33, ambiguous ? 44 : 0, 53, -1);
            content.Padding = new Padding(22, 15, 22, 20);
            var title = Caption(ambiguous ? "重试解压密码" : "输入解压密码");
            title.Font = headingFont;
            var info = Caption("第 " + layer + " 层 · " + Path.GetFileName(archive));
            info.AutoEllipsis = true;
            info.ForeColor = Palette.Muted;
            entry = Input("当前层密码");
            var field = new InputSurface(entry) { BackColor = Color.White };
            field.Margin = new Padding(0, 3, 0, 12);
            var cancel = new DialogButton(false)
            {
                Text = inBatch ? "跳过此包" : "取消", DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill, Margin = Padding.Empty
            };
            var confirm = new DialogButton(true) { Text = "重试解压", DialogResult = DialogResult.OK, Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0) };
            var actions = Line(Color.White, 0, inBatch ? 99 : -1, 82, 107);
            actions.Margin = new Padding(0, 16, 0, 0);
            if (inBatch)
            {
                var stopBatch = new DialogButton(false)
                {
                    Text = "停止全部", ForeColor = Palette.Red, DialogResult = DialogResult.Abort,
                    Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0)
                };
                actions.Controls.Add(stopBatch, 1, 0);
            }
            actions.Controls.Add(cancel, 2, 0);
            actions.Controls.Add(confirm, 3, 0);
            content.Controls.Add(title, 0, 0);
            if (inBatch)
            {
                var batchInfo = Caption(batchContext);
                batchInfo.AutoEllipsis = true;
                batchInfo.ForeColor = Palette.Muted;
                content.Controls.Add(batchInfo, 0, 1);
            }
            content.Controls.Add(info, 0, 2);
            if (ambiguous)
            {
                var hint = Caption(retryHint + Environment.NewLine + "原因可能是密码不对或包损坏。");
                hint.ForeColor = Palette.Muted;
                content.Controls.Add(hint, 0, 3);
            }
            content.Controls.Add(field, 0, 4);
            content.Controls.Add(actions, 0, 5);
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
                resultTip.Dispose();
                windowIcon.Dispose();
                titleFont.Dispose();
                headingFont.Dispose();
                metricFont.Dispose();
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
