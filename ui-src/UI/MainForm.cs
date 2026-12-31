using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using MusicUnlock.Core;

namespace MusicUnlock.UI
{
    public sealed class MainForm : Form
    {
        // ---------- 控件 ----------
        private Panel _header;
        private Label _lblTitle;
        private Label _lblSubtitle;
        private CardPanel _toolbarCard;
        private Button _btnAddFiles, _btnAddFolder, _btnClear;
        private Label _lblHint;
        private CardPanel _listCard;
        private FileListView _list;
        private EmptyStatePanel _emptyPanel;
        private int _headerHeight = 32;
        private ColumnHeader _colFile, _colFmt, _colSize, _colStatus, _colDetail;
        private ContextMenuStrip _menu;
        private ToolStripMenuItem _miOpenOut, _miOpenSrc, _miRemove, _miClear;
        private CardPanel _bottomCard;
        private Label _lblCurrent, _lblMemory, _lblSummary;
        private SlimProgressBar _progress;
        private Panel _optPanel;
        private RadioButton _rbSame, _rbCustom;
        private TextBox _txtOutDir;
        private Button _btnBrowseOut;
        private CheckBox _chkTags;
        private Label _lblFormat;
        private ComboBox _cmbFormat;
        private Button _btnKeys;
        private Panel _actionPanel;
        private FlowLayoutPanel _actions;
        private Button _btnStart, _btnCancel, _btnOpenOut;

        // ---------- 状态 ----------
        private readonly List<BatchJob> _jobs = new List<BatchJob>();
        private readonly Dictionary<BatchJob, ListViewItem> _items = new Dictionary<BatchJob, ListViewItem>();
        private AppSettings _settings;
        private Thread _worker;
        private PythonBackend _backend;
        private volatile bool _cancel;
        private bool _running;
        private int _runTotal;
        private int _runDone;
        private BatchJob _activeJob;
        private Process _selfProc;
        private System.Windows.Forms.Timer _memTimer;
        private readonly string[] _startupFiles;
        private bool _dragOver;
        private int _memTick;
        private int _lastIdleTrimTick = -2;

        public MainForm(string[] startupFiles)
        {
            _startupFiles = startupFiles ?? new string[0];
            _settings = AppSettings.Load();

            InitializeUi();
            ApplySettingsToUi();
            BindEvents();
            WireDrag(this);
            UpdateSummaryStatic();
            UpdateEmptyState();
            UpdateMemoryLabel();
            UpdateBackendStatus();

            _memTimer = new System.Windows.Forms.Timer();
            _memTimer.Interval = 1000;
            _memTimer.Tick += (s, e) => OnMemTimerTick();
            _memTimer.Start();

            Shown += (s, e) =>
            {
                UpdateListColumns();
                LayoutBottomCard();
                MeasureHeaderHeight();
                UpdateEmptyState();
                UpdateMemoryLabel();
                if (_startupFiles.Length > 0) AddPaths(_startupFiles, true);
                BeginInvoke((Action)(() => TrimWorkingSet()));
            };
        }

        // =====================================================================
        // 界面搭建
        // =====================================================================
        private void InitializeUi()
        {
            Text = "音乐解密工具";
            Font = Theme.UiFont(9f);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            ClientSize = Theme.Sz(1000, 720);
            MinimumSize = Theme.Sz(880, 660);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            AllowDrop = true;
            AutoScaleMode = AutoScaleMode.None;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _header = new HeaderPanel();
            _header.Dock = DockStyle.Top;
            _header.Height = Theme.S(78);
            _header.BackColor = Color.White;
            _header.Paint += HeaderPaint;
            _header.Resize += (s, e) => _header.Invalidate();

            _lblTitle = new Label();
            _lblTitle.Text = "音乐解密工具";
            _lblTitle.Font = Theme.UiFont(17f, FontStyle.Bold);
            _lblTitle.ForeColor = Color.FromArgb(17, 24, 39);
            _lblTitle.AutoSize = true;
            _lblTitle.Location = Theme.Pt(24, 12);
            _header.Controls.Add(_lblTitle);

            _lblSubtitle = new Label();
            _lblSubtitle.Text = "网易云 NCM  ·  QQ 音乐 QMC  ·  酷狗 KGM / KGG  ·  酷我 KWM     纯界面控制 · 调用外部 Python 源码 · 原格式无损";
            _lblSubtitle.Font = Theme.UiFont(9f);
            _lblSubtitle.ForeColor = Theme.Muted;
            _lblSubtitle.AutoSize = true;
            _lblSubtitle.Location = Theme.Pt(26, 48);
            _header.Controls.Add(_lblSubtitle);

            var body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Bg;
            body.Padding = Theme.Pad(20, 14, 20, 12);
            body.ColumnCount = 1;
            body.RowCount = 3;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(56)));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(170)));

            // ---- 工具栏卡片 ----
            _toolbarCard = new CardPanel();
            _toolbarCard.Dock = DockStyle.Fill;
            _toolbarCard.Margin = Theme.Pad(0, 0, 0, 10);
            _toolbarCard.Padding = Theme.Pad(10, 7, 12, 7);

            var tools = new FlowLayoutPanel();
            tools.Dock = DockStyle.Left;
            tools.AutoSize = true;
            tools.WrapContents = false;
            tools.BackColor = Color.White;
            tools.Padding = Theme.Pad(0, 0, 0, 0);

            _btnAddFiles = Theme.MakeButton("添加文件", 92, false);
            _btnAddFiles.Margin = Theme.Pad(0, 0, 8, 0);
            _btnAddFolder = Theme.MakeButton("添加文件夹", 104, false);
            _btnAddFolder.Margin = Theme.Pad(0, 0, 8, 0);
            _btnClear = Theme.MakeButton("清空列表", 88, false);
            _btnClear.Margin = Theme.Pad(0, 0, 0, 0);
            tools.Controls.Add(_btnAddFiles);
            tools.Controls.Add(_btnAddFolder);
            tools.Controls.Add(_btnClear);

            _lblHint = new Label();
            _lblHint.Text = "也可以把加密歌曲或文件夹直接拖进窗口";
            _lblHint.Dock = DockStyle.Fill;
            _lblHint.TextAlign = ContentAlignment.MiddleRight;
            _lblHint.ForeColor = Theme.Muted;
            _lblHint.Font = Theme.UiFont(9f);
            _lblHint.AutoEllipsis = true;

            _toolbarCard.Controls.Add(_lblHint);
            _toolbarCard.Controls.Add(tools);

            // ---- 文件列表卡片 ----
            _listCard = new CardPanel();
            _listCard.Dock = DockStyle.Fill;
            _listCard.Margin = Theme.Pad(0, 0, 0, 10);
            _listCard.Padding = new Padding(Theme.S(1));

            _list = new FileListView();
            _list.Dock = DockStyle.Fill;
            _colFile = new ColumnHeader(); _colFile.Text = "文件名"; _colFile.Width = Theme.S(300);
            _colFmt = new ColumnHeader(); _colFmt.Text = "格式"; _colFmt.Width = Theme.S(92);
            _colSize = new ColumnHeader(); _colSize.Text = "大小"; _colSize.Width = Theme.S(84);
            _colStatus = new ColumnHeader(); _colStatus.Text = "状态"; _colStatus.Width = Theme.S(96);
            _colDetail = new ColumnHeader(); _colDetail.Text = "输出 / 说明"; _colDetail.Width = Theme.S(380);
            _list.Columns.AddRange(new ColumnHeader[] { _colFile, _colFmt, _colSize, _colStatus, _colDetail });
            _list.DrawColumnHeader += ListDrawColumnHeader;
            _list.DrawItem += ListDrawItem;
            _list.EmptyPaint += ListEmptyPaint;
            _list.Resize += (s, e) => UpdateListColumns();

            _menu = new ContextMenuStrip();
            _menu.Font = Theme.UiFont(9f);
            _miOpenOut = new ToolStripMenuItem("打开输出文件位置");
            _miOpenSrc = new ToolStripMenuItem("打开源文件位置");
            _miRemove = new ToolStripMenuItem("移除选中");
            _miClear = new ToolStripMenuItem("清空列表");
            _menu.Items.Add(_miOpenOut);
            _menu.Items.Add(_miOpenSrc);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miRemove);
            _menu.Items.Add(_miClear);
            _list.ContextMenuStrip = _menu;

            _listCard.Controls.Add(_list);
            _emptyPanel = new EmptyStatePanel();
            _emptyPanel.Dock = DockStyle.Fill;
            _emptyPanel.List = _list;
            _listCard.Controls.Add(_emptyPanel);
            _emptyPanel.BringToFront();

            // ---- 底部卡片 ----
            _bottomCard = new CardPanel();
            _bottomCard.Dock = DockStyle.Fill;
            _bottomCard.Margin = new Padding(0);
            _bottomCard.Padding = Theme.Pad(16, 10, 16, 10);
            _bottomCard.Resize += (s, e) => LayoutBottomCard();

            _lblCurrent = new Label();
            _lblCurrent.AutoSize = false;
            _lblCurrent.AutoEllipsis = true;
            _lblCurrent.ForeColor = Theme.Muted;
            _lblCurrent.Font = Theme.UiFont(9f);
            _lblCurrent.Text = "就绪";
            _lblCurrent.TextAlign = ContentAlignment.MiddleLeft;
            _lblCurrent.Location = Theme.Pt(16, 10);
            _lblCurrent.Height = Theme.S(20);

            _lblMemory = new Label();
            _lblMemory.AutoSize = true;
            _lblMemory.ForeColor = Theme.Faint;
            _lblMemory.Font = Theme.UiFont(8.6f);
            _lblMemory.Text = "界面内存 — MB";
            _lblMemory.TextAlign = ContentAlignment.MiddleRight;
            _bottomCard.Controls.Add(_lblCurrent);
            _bottomCard.Controls.Add(_lblMemory);

            _progress = new SlimProgressBar();
            _progress.Location = Theme.Pt(16, 34);
            _progress.Height = Theme.S(8);
            _progress.Value1000 = 0;
            _bottomCard.Controls.Add(_progress);

            _optPanel = new Panel();
            _optPanel.BackColor = Color.White;
            _optPanel.Location = Theme.Pt(16, 54);
            _optPanel.Height = Theme.S(32);
            _bottomCard.Controls.Add(_optPanel);

            _rbSame = new RadioButton();
            _rbSame.Text = "输出到源文件所在目录";
            _rbSame.AutoSize = true;
            _rbSame.Checked = true;
            _rbSame.ForeColor = Theme.Text;
            _rbSame.Font = Theme.UiFont(9f);
            _rbSame.Location = Theme.Pt(0, 6);
            _rbSame.CheckedChanged += (s, e) => ApplyOutputUi();

            _rbCustom = new RadioButton();
            _rbCustom.Text = "指定目录";
            _rbCustom.AutoSize = true;
            _rbCustom.ForeColor = Theme.Text;
            _rbCustom.Font = Theme.UiFont(9f);
            _rbCustom.Location = Theme.Pt(168, 6);
            _rbCustom.CheckedChanged += (s, e) => ApplyOutputUi();

            _txtOutDir = new TextBox();
            _txtOutDir.Font = Theme.UiFont(9f);
            _txtOutDir.BorderStyle = BorderStyle.FixedSingle;
            _txtOutDir.Location = Theme.Pt(250, 3);
            _txtOutDir.Height = Theme.S(26);

            _btnBrowseOut = Theme.MakeButton("浏览…", 64, false);
            _btnBrowseOut.Height = Theme.S(28);

            _optPanel.Controls.Add(_rbSame);
            _optPanel.Controls.Add(_rbCustom);
            _optPanel.Controls.Add(_txtOutDir);
            _optPanel.Controls.Add(_btnBrowseOut);

            _chkTags = new CheckBox();
            _chkTags.Text = "写入网易云标签与封面（只改元数据，不重新编码）";
            _chkTags.AutoSize = true;
            _chkTags.Checked = true;
            _chkTags.ForeColor = Theme.Text;
            _chkTags.Font = Theme.UiFont(9f);
            _chkTags.Location = Theme.Pt(16, 92);
            _bottomCard.Controls.Add(_chkTags);

            _lblFormat = new Label();
            _lblFormat.Text = "解密后格式";
            _lblFormat.AutoSize = true;
            _lblFormat.ForeColor = Theme.Text;
            _lblFormat.Font = Theme.UiFont(9f);
            _lblFormat.Location = Theme.Pt(372, 94);
            _bottomCard.Controls.Add(_lblFormat);

            _cmbFormat = new ComboBox();
            _cmbFormat.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbFormat.FlatStyle = FlatStyle.Flat;
            _cmbFormat.Font = Theme.UiFont(9f);
            _cmbFormat.Location = Theme.Pt(456, 90);
            _cmbFormat.Width = Theme.S(196);
            _cmbFormat.Items.Add(new FormatItem(OutputFormat.Original, "保持原格式（无损）"));
            _cmbFormat.Items.Add(new FormatItem(OutputFormat.Flac, "FLAC（无损）"));
            _cmbFormat.Items.Add(new FormatItem(OutputFormat.Wav, "WAV（无损 PCM）"));
            _cmbFormat.Items.Add(new FormatItem(OutputFormat.Mp3, "MP3（320k 有损）"));
            _cmbFormat.Items.Add(new FormatItem(OutputFormat.M4a, "M4A（AAC 256k 有损）"));
            _cmbFormat.Items.Add(new FormatItem(OutputFormat.Ogg, "OGG（q6 有损）"));
            _cmbFormat.SelectedIndex = 0;
            _bottomCard.Controls.Add(_cmbFormat);

            _btnKeys = Theme.MakeButton("设置…", 84, false);
            _btnKeys.Height = Theme.S(30);
            _btnKeys.Location = Theme.Pt(860, 88);
            _bottomCard.Controls.Add(_btnKeys);

            _actionPanel = new Panel();
            _actionPanel.BackColor = Color.White;
            _actionPanel.Location = Theme.Pt(16, 126);
            _actionPanel.Height = Theme.S(34);
            _bottomCard.Controls.Add(_actionPanel);

            _lblSummary = new Label();
            _lblSummary.Dock = DockStyle.Fill;
            _lblSummary.TextAlign = ContentAlignment.MiddleLeft;
            _lblSummary.ForeColor = Theme.Muted;
            _lblSummary.Font = Theme.UiFont(9f);
            _lblSummary.AutoEllipsis = true;
            _lblSummary.Text = "尚未添加文件";

            _actions = new FlowLayoutPanel();
            _actions.Dock = DockStyle.Right;
            _actions.AutoSize = true;
            _actions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _actions.WrapContents = false;
            _actions.BackColor = Color.White;
            _actions.FlowDirection = FlowDirection.RightToLeft;
            _actions.Padding = Theme.Pad(0, 0, 0, 0);

            _btnStart = Theme.MakeButton("开始解密", 110, true);
            _btnStart.Height = Theme.S(32);
            _btnStart.Margin = new Padding(0);
            _btnCancel = Theme.MakeButton("取消", 76, false);
            _btnCancel.Height = Theme.S(32);
            _btnCancel.Margin = Theme.Pad(8, 0, 0, 0);
            _btnCancel.Enabled = false;
            _btnOpenOut = Theme.MakeButton("打开输出位置", 112, false);
            _btnOpenOut.Height = Theme.S(32);
            _btnOpenOut.Margin = Theme.Pad(8, 0, 0, 0);
            _btnOpenOut.Enabled = false;
            _actions.Controls.Add(_btnStart);
            _actions.Controls.Add(_btnCancel);
            _actions.Controls.Add(_btnOpenOut);

            _actionPanel.Controls.Add(_lblSummary);
            _actionPanel.Controls.Add(_actions);

            body.Controls.Add(_toolbarCard, 0, 0);
            body.Controls.Add(_listCard, 0, 1);
            body.Controls.Add(_bottomCard, 0, 2);
            Controls.Add(body);
            Controls.Add(_header);

            LayoutBottomCard();
            ApplyOutputUi();
            UpdateStartButton();
        }

        private void HeaderPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var pen = new Pen(Color.FromArgb(229, 231, 235)))
                g.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);

            string pill = "纯界面 · 调用本机 Python";
            using (var f = Theme.UiFont(8.6f))
            {
                Size sz = TextRenderer.MeasureText(g, pill, f, new Size(300, 40), TextFormatFlags.NoPrefix);
                int w = sz.Width + Theme.S(22);
                int h = Theme.S(26);
                var rect = new RectangleF(_header.Width - w - Theme.S(24), (_header.Height - h) / 2f - Theme.SF(1), w, h);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var path = Theme.RoundRect(rect, h / 2f))
                using (var bg = new SolidBrush(Color.FromArgb(236, 253, 245)))
                    g.FillPath(bg, path);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                TextRenderer.DrawText(g, pill, f, Rectangle.Round(rect), Color.FromArgb(4, 120, 87),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private void LayoutBottomCard()
        {
            int padX = Theme.S(16);
            int w = _bottomCard.ClientSize.Width - padX * 2;
            if (w < Theme.S(100)) return;
            _lblCurrent.Location = Theme.Pt(16, 10);
            _lblCurrent.Width = Math.Max(Theme.S(60), _bottomCard.ClientSize.Width - padX * 2 - _lblMemory.Width - Theme.S(12));
            _lblMemory.Location = new Point(_bottomCard.ClientSize.Width - padX - _lblMemory.Width, Theme.S(11));
            _progress.Width = w;
            _optPanel.Width = w;
            _btnKeys.Location = new Point(_bottomCard.ClientSize.Width - padX - _btnKeys.Width, Theme.S(88));

            int x = _txtOutDir.Left;
            int browseW = _btnBrowseOut.Width;
            int txtW = _optPanel.Width - x - browseW - Theme.S(8);
            if (txtW < Theme.S(80)) txtW = Theme.S(80);
            _txtOutDir.Width = txtW;
            _btnBrowseOut.Location = new Point(x + txtW + Theme.S(8), Theme.S(2));

            _actionPanel.Width = w;
            _lblSummary.Location = new Point(0, 0);
            _lblSummary.Size = new Size(Math.Max(Theme.S(10), w - _actions.PreferredSize.Width - Theme.S(8)), _actionPanel.Height);
        }

        private void UpdateListColumns()
        {
            if (_list == null) return;
            int fixedW = Theme.S(300) + Theme.S(92) + Theme.S(84) + Theme.S(96) + Theme.S(2);
            int rest = _list.ClientSize.Width - fixedW;
            if (rest < Theme.S(160)) rest = Theme.S(160);
            _colDetail.Width = rest;
            if (_list != null) _list.Invalidate();
            if (_emptyPanel != null) _emptyPanel.Invalidate();
        }

        private void UpdateEmptyState()
        {
            if (_emptyPanel == null) return;
            bool empty = _jobs.Count == 0;
            _emptyPanel.Visible = empty;
            _list.HeaderStyle = empty ? ColumnHeaderStyle.None : ColumnHeaderStyle.Nonclickable;
            if (empty)
            {
                _emptyPanel.BringToFront();
                _emptyPanel.Invalidate();
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr min, IntPtr max);

        private void MeasureHeaderHeight()
        {
            try
            {
                _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
                IntPtr hdr = SendMessage(_list.Handle, 0x101F, IntPtr.Zero, IntPtr.Zero); // LVM_GETHEADER
                RECT r;
                if (hdr != IntPtr.Zero && GetWindowRect(hdr, out r) && r.Bottom > r.Top)
                {
                    _headerHeight = r.Bottom - r.Top;
                    _emptyPanel.HeaderHeight = _headerHeight;
                    _emptyPanel.Invalidate();
                }
            }
            catch { }
        }

        private void OnMemTimerTick()
        {
            UpdateMemoryLabel();
            _memTick++;
            if (_dragOver) return;
            try
            {
                double ws = _selfProc == null ? 0 : _selfProc.WorkingSet64 / 1048576.0;
                // 界面只做调度，运行期间也可以安全回收工作集（耗时的解密在 Python 子进程中）
                double threshold = _running ? 9.0 : 8.0;
                int gap = _running ? 1 : 4;
                if (ws > threshold && _memTick - _lastIdleTrimTick >= gap)
                {
                    _lastIdleTrimTick = _memTick;
                    TrimWorkingSet();
                }
            }
            catch { }
        }

        private void TrimWorkingSet()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                if (_selfProc == null) _selfProc = Process.GetCurrentProcess();
                SetProcessWorkingSetSize(_selfProc.Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
            UpdateMemoryLabel();
        }

        // =====================================================================
        // 事件绑定
        // =====================================================================
        private void BindEvents()
        {
            _btnAddFiles.Click += (s, e) => ChooseFiles();
            _btnAddFolder.Click += (s, e) => ChooseFolder();
            _btnClear.Click += (s, e) => ClearAll();

            _btnBrowseOut.Click += (s, e) => ChooseOutputDir();
            _btnKeys.Click += (s, e) => OpenSettings();
            _btnStart.Click += (s, e) => StartRun();
            _btnCancel.Click += (s, e) => RequestCancel();
            _btnOpenOut.Click += (s, e) => OpenAnyOutput();

            _rbSame.CheckedChanged += (s, e) => ApplyOutputUi();
            _rbCustom.CheckedChanged += (s, e) => ApplyOutputUi();
            _cmbFormat.SelectedIndexChanged += (s, e) => OnFormatChanged();
            _chkTags.CheckedChanged += (s, e) => { };

            _list.MouseDoubleClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var info = _list.HitTest(e.Location);
                if (info.Item == null) return;
                var job = info.Item.Tag as BatchJob;
                if (job == null) return;
                if (job.Status == JobStatus.Done) OpenJobOutput(job);
                else if (job.Status == JobStatus.Failed) MessageBox.Show(this, job.Message, "解密失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            };
            _list.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Right) return;
                var info = _list.HitTest(e.Location);
                if (info.Item != null)
                {
                    _list.SelectedItems.Clear();
                    info.Item.Selected = true;
                    info.Item.Focused = true;
                }
            };
            _list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete && !_running) RemoveSelected();
                else if (e.KeyCode == Keys.A && e.Control && !_running)
                {
                    foreach (ListViewItem it in _list.Items) it.Selected = true;
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    var job = SelectedJob();
                    if (job != null && job.Status == JobStatus.Done) OpenJobOutput(job);
                }
            };

            _miOpenOut.Click += (s, e) => { var j = SelectedDoneJob(); if (j != null) OpenJobOutput(j); };
            _miOpenSrc.Click += (s, e) => { var j = SelectedJob(); if (j != null) OpenJobSource(j); };
            _miRemove.Click += (s, e) => RemoveSelected();
            _miClear.Click += (s, e) => ClearAll();
            _menu.Opening += (s, e) =>
            {
                var sel = SelectedJob();
                _miOpenOut.Enabled = !_running && sel != null && sel.Status == JobStatus.Done;
                _miOpenSrc.Enabled = !_running && sel != null;
                _miRemove.Enabled = !_running && _list.SelectedItems.Count > 0;
                _miClear.Enabled = !_running && _jobs.Count > 0;
            };

            Deactivate += (s, e) => { if (!_running) BeginInvoke((Action)TrimWorkingSet); };
            FormClosing += (s, e) =>
            {
                if (_running)
                {
                    var r = MessageBox.Show(this, "正在解密，确定要退出吗？未完成的文件会保留原状。", "退出确认",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r != DialogResult.Yes) { e.Cancel = true; return; }
                    _cancel = true;
                    Thread w = _worker;
                    if (w != null)
                    {
                        try { w.Join(1500); } catch { }
                    }
                }
                PersistSettings();
                _settings.Save();
            };
        }

        // =====================================================================
        // 拖拽支持（所有子控件都转发到同一套处理）
        // =====================================================================
        private void WireDrag(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += DragEnterHandler;
            c.DragLeave += DragLeaveHandler;
            c.DragDrop += DragDropHandler;
            foreach (Control child in c.Controls) WireDrag(child);
        }

        private void DragEnterHandler(object sender, DragEventArgs e)
        {
            if (_running) { e.Effect = DragDropEffects.None; return; }
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                if (!_dragOver)
                {
                    _dragOver = true;
                    if (_emptyPanel != null) { _emptyPanel.IsDragOver = true; _emptyPanel.Invalidate(); }
                }
            }
        }

        private void DragLeaveHandler(object sender, EventArgs e)
        {
            if (_dragOver)
            {
                _dragOver = false;
                if (_emptyPanel != null) { _emptyPanel.IsDragOver = false; _emptyPanel.Invalidate(); }
            }
        }

        private void DragDropHandler(object sender, DragEventArgs e)
        {
            _dragOver = false;
            if (_emptyPanel != null) { _emptyPanel.IsDragOver = false; _emptyPanel.Invalidate(); }
            if (_running) return;
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null && paths.Length > 0) AddPaths(paths, true);
        }

        // =====================================================================
        // 设置
        // =====================================================================
        private void ApplySettingsToUi()
        {
            _chkTags.Checked = _settings.EmbedTags;
            _rbCustom.Checked = _settings.CustomOutput;
            _rbSame.Checked = !_settings.CustomOutput;
            _txtOutDir.Text = _settings.OutputDirectory ?? "";
            SelectFormat(_settings.OutputFormat);
        }

        private OutputFormat GetSelectedFormat()
        {
            var fi = _cmbFormat == null ? null : _cmbFormat.SelectedItem as FormatItem;
            return fi == null ? OutputFormat.Original : fi.Value;
        }

        private void SelectFormat(OutputFormat f)
        {
            for (int i = 0; i < _cmbFormat.Items.Count; i++)
            {
                var fi = _cmbFormat.Items[i] as FormatItem;
                if (fi != null && fi.Value == f) { _cmbFormat.SelectedIndex = i; return; }
            }
            _cmbFormat.SelectedIndex = 0;
        }

        private void OnFormatChanged()
        {
            OutputFormat f = GetSelectedFormat();
            _settings.OutputFormat = f;
            bool changed = false;
            foreach (var j in _jobs)
            {
                if (j.Status != JobStatus.Pending) continue;
                if (j.TargetFormat != f) { j.TargetFormat = f; changed = true; }
                UpdateRow(j);
            }
            if (changed) _list.Invalidate();
        }

        private void PersistSettings()
        {
            _settings.EmbedTags = _chkTags.Checked;
            _settings.CustomOutput = _rbCustom.Checked;
            _settings.OutputDirectory = _txtOutDir.Text.Trim();
            _settings.OutputFormat = GetSelectedFormat();
        }

        private BatchOptions BuildOptions()
        {
            PersistSettings();
            _settings.Save();
            return new BatchOptions
            {
                OutputDirectory = _rbCustom.Checked ? _txtOutDir.Text.Trim() : null,
                EmbedTags = _chkTags.Checked,
                AutoRename = true,
                OutputFormat = GetSelectedFormat(),
                FfmpegPath = _settings.FfmpegPath ?? "",
                EKey = _settings.EKey,
                EKeyDbPath = _settings.EKeyDbPath,
                KggDbPath = _settings.KggDbPath,
            };
        }

        private void ApplyOutputUi()
        {
            bool custom = _rbCustom.Checked;
            bool canEdit = custom && !_running;
            _txtOutDir.Enabled = canEdit;
            _btnBrowseOut.Enabled = canEdit;
            _txtOutDir.BackColor = canEdit ? Color.White : Color.FromArgb(248, 250, 252);
            _txtOutDir.ForeColor = canEdit ? Theme.Text : Theme.Muted;
        }

        private void ChooseOutputDir()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择解密后的输出目录";
                dlg.ShowNewFolderButton = true;
                if (!string.IsNullOrEmpty(_txtOutDir.Text) && Directory.Exists(_txtOutDir.Text))
                    dlg.SelectedPath = _txtOutDir.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtOutDir.Text = dlg.SelectedPath;
                }
            }
        }

        private void OpenSettings()
        {
            PersistSettings();
            using (var dlg = new SettingsForm(_settings))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.Save();
                    UpdateBackendStatus();
                }
            }
        }

        private void UpdateBackendStatus()
        {
            if (_running || _lblCurrent == null) return;
            string err;
            BackendEnvironment env = PythonBackend.Resolve(_settings, out err);
            if (env == null)
            {
                _lblCurrent.Text = "未找到 Python 解密后端（点击右侧“设置…”指定 backend 目录）";
                return;
            }
            _lblCurrent.Text = "就绪 · 解密后端：" + env.BackendDir;
        }

        // =====================================================================
        // 添加 / 移除文件
        // =====================================================================
        private void ChooseFiles()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "选择要解密的歌曲";
                dlg.Multiselect = true;
                dlg.Filter = "支持的加密音乐|*.ncm;*.mflac;*.mflac0;*.mflac1;*.mgg;*.mgg1;*.mgg0;*.mggl;*.qmcflac;*.qmcogg;*.qmc0;*.qmc2;*.qmc3;*.qmc4;*.qmc6;*.qmc8;*.tkm;*.kgm;*.kgma;*.kgm.flac;*.vpr.flac;*.kgg;*.kwm|所有文件|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK) AddPaths(dlg.FileNames, true);
            }
        }

        private void ChooseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择包含加密歌曲的文件夹（会自动包含子文件夹）";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog(this) == DialogResult.OK) AddPaths(new[] { dlg.SelectedPath }, false);
            }
        }

        private void AddPaths(IEnumerable<string> paths, bool allowUnknownFiles)
        {
            if (_running) return;
            var pathList = paths as IList<string> ?? new List<string>(paths);
            var found = InputScanner.Collect(pathList, allowUnknownFiles);

            var seen = new HashSet<string>(_jobs.Select(j => j.InputPath), StringComparer.OrdinalIgnoreCase);
            int added = 0;
            _list.BeginUpdate();
            foreach (string f in found)
            {
                if (!seen.Add(f)) continue;
                long len = 0;
                try { len = new FileInfo(f).Length; } catch { }
                var job = new BatchJob { InputPath = f, FileSize = len, Status = JobStatus.Pending, TargetFormat = GetSelectedFormat() };
                var item = new ListViewItem(job.FileName);
                item.SubItems.Add(FormatText(job));
                item.SubItems.Add(Theme.FormatSize(job.FileSize));
                item.SubItems.Add(StatusText(job));
                item.SubItems.Add(DetailText(job));
                item.Tag = job;
                _jobs.Add(job);
                _items[job] = item;
                _list.Items.Add(item);
                added++;
            }
            _list.EndUpdate();
            if (added > 0)
            {
                if (!_running)
                {
                    _lblCurrent.Text = "已添加 " + added + " 个文件，共 " + _jobs.Count + " 个";
                    if (_jobs.Count == added) _progress.Value1000 = 0;
                }
            }
            else if (found.Count == 0 && paths.Any(p => Directory.Exists(p)))
            {
                _lblCurrent.Text = "所选文件夹里没有找到支持的加密音乐";
            }
            UpdateSummaryStatic();
            UpdateStartButton();
            _btnClear.Enabled = !_running && _jobs.Count > 0;
            _btnOpenOut.Enabled = AnyDone();
            UpdateEmptyState();
            _list.Invalidate(true);
            _list.Update();
            if (IsHandleCreated) BeginInvoke((Action)TrimWorkingSet);
        }

        private void RemoveSelected()
        {
            if (_running) return;
            var sel = new List<BatchJob>();
            foreach (ListViewItem it in _list.SelectedItems)
            {
                var j = it.Tag as BatchJob;
                if (j != null) sel.Add(j);
            }
            if (sel.Count == 0) return;
            _list.BeginUpdate();
            foreach (var j in sel)
            {
                ListViewItem it;
                if (_items.TryGetValue(j, out it)) { _list.Items.Remove(it); _items.Remove(j); }
                _jobs.Remove(j);
            }
            _list.EndUpdate();
            if (_jobs.Count == 0)
            {
                _progress.Value1000 = 0;
                UpdateBackendStatus();
            }
            UpdateSummaryStatic();
            UpdateStartButton();
            _btnClear.Enabled = _jobs.Count > 0;
            _btnOpenOut.Enabled = AnyDone();
            UpdateEmptyState();
            _list.Invalidate();
        }

        private void ClearAll()
        {
            if (_running) return;
            _jobs.Clear();
            _items.Clear();
            _list.Items.Clear();
            _progress.Value1000 = 0;
            UpdateBackendStatus();
            UpdateSummaryStatic();
            UpdateStartButton();
            _btnClear.Enabled = false;
            _btnOpenOut.Enabled = false;
            UpdateEmptyState();
            _list.Invalidate();
        }

        // =====================================================================
        // 运行批处理
        // =====================================================================
        private void StartRun()
        {
            if (_running) return;
            int eligible = _jobs.Count(j => j.Status == JobStatus.Pending || j.Status == JobStatus.Failed || j.Status == JobStatus.Cancelled);
            if (eligible == 0)
            {
                if (_jobs.Count > 0) MessageBox.Show(this, "列表中的文件都已处理完成。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_rbCustom.Checked)
            {
                string dir = _txtOutDir.Text.Trim();
                if (dir.Length == 0)
                {
                    MessageBox.Show(this, "请先选择“指定目录”的输出文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _btnBrowseOut.Focus();
                    return;
                }
                try { Directory.CreateDirectory(dir); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "无法创建输出目录：\n" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            string backendError;
            BackendEnvironment env = PythonBackend.Resolve(_settings, out backendError);
            if (env == null)
            {
                MessageBox.Show(this, backendError, "Python 后端不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                OpenSettings();
                return;
            }

            BatchOptions options = BuildOptions();
            TrimWorkingSet();

            _cancel = false;
            _running = true;
            _runTotal = eligible;
            _runDone = 0;
            _activeJob = null;
            _lblCurrent.Text = "准备开始…";
            _progress.Value1000 = 0;

            // 把失败/取消的项恢复为“待处理”，并收集本次要跑的任务
            var runJobs = new List<BatchJob>();
            foreach (var j in _jobs)
            {
                if (j.Status == JobStatus.Failed || j.Status == JobStatus.Cancelled)
                {
                    j.Status = JobStatus.Pending;
                    j.Progress = 0;
                    j.OutputPath = null;
                    j.Container = "";
                    j.Message = "";
                }
                if (j.Status == JobStatus.Pending)
                {
                    j.TargetFormat = options.OutputFormat;
                    j.Progress = 0;
                    j.Message = "";
                    runJobs.Add(j);
                }
                UpdateRow(j);
            }
            SetRunningUi(true);

            var backend = new PythonBackend(env);
            _backend = backend;
            _worker = new Thread(() =>
            {
                string error = null;
                try
                {
                    backend.Run(runJobs, options, () => _cancel, OnJobChanged, OnOverall, null);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
                finally
                {
                    OnUi(() => OnWorkerFinished(error));
                }
            });
            _worker.IsBackground = true;
            _worker.Name = "MusicUnlock.PythonBridge";
            _worker.Start();
            UpdateMemoryLabel();
        }

        // ---------------------------------------------------------------------
        // 后台批处理线程回调（经 Invoke 转投到界面线程）
        // ---------------------------------------------------------------------
        private void OnWorkerFinished(string error)
        {
            if (IsDisposed) return;
            _worker = null;
            _backend = null;
            if (!_running) return;
            if (!string.IsNullOrEmpty(error))
            {
                foreach (var j in _jobs)
                {
                    if (j.Status == JobStatus.Running || j.Status == JobStatus.Pending)
                    {
                        j.Status = JobStatus.Failed;
                        j.Message = "内部错误：" + error;
                        UpdateRow(j);
                    }
                }
                _cancel = false;
                OnRunFinished();
                MessageBox.Show(this, "批处理发生内部错误：\n" + error, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (_cancel)
            {
                foreach (var j in _jobs)
                {
                    if (j.Status == JobStatus.Running || j.Status == JobStatus.Pending)
                    {
                        j.Status = JobStatus.Cancelled;
                        j.Progress = 0;
                        j.Message = "";
                        UpdateRow(j);
                    }
                }
            }
            OnRunFinished();
        }

        private void OnUi(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private void OnJobChanged(BatchJob job)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => HandleJobChangedUi(job))); } catch { }
                return;
            }
            HandleJobChangedUi(job);
        }

        private void HandleJobChangedUi(BatchJob job)
        {
            UpdateRow(job);
            if (!_running) return;
            if (job.Status == JobStatus.Running)
            {
                _activeJob = job;
                string stage = string.IsNullOrEmpty(job.Message) ? "正在解密" : job.Message.TrimEnd('…');
                _lblCurrent.Text = stage + "：" + job.FileName + "  " + job.Progress + "%";
                UpdateProgressBar(job.Progress);
            }
            else if (job.Status == JobStatus.Done)
            {
                _lblCurrent.Text = "已完成：" + job.FileName + "  →  " + Path.GetFileName(job.OutputPath ?? "");
            }
            else if (job.Status == JobStatus.Failed)
            {
                _lblCurrent.Text = "失败：" + job.FileName + "  —  " + Short(job.Message, 90);
            }
            else if (job.Status == JobStatus.Cancelled)
            {
                _lblCurrent.Text = "已取消：" + job.FileName;
            }
        }

        private void OnOverall(int done, int total, BatchJob job)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => HandleOverallUi(done, total, job))); } catch { }
                return;
            }
            HandleOverallUi(done, total, job);
        }

        private void HandleOverallUi(int done, int total, BatchJob job)
        {
            _runDone = done;
            _runTotal = total;
            _activeJob = null;
            UpdateProgressBar(0);
            if (job.Status == JobStatus.Done)
                _lblCurrent.Text = "已完成：" + job.FileName + "  →  " + Path.GetFileName(job.OutputPath ?? "");
            else if (job.Status == JobStatus.Failed)
                _lblCurrent.Text = "失败：" + job.FileName + "  —  " + Short(job.Message, 90);
            else if (job.Status == JobStatus.Cancelled)
                _lblCurrent.Text = "已取消：" + job.FileName;
            UpdateSummaryRunning(done, total);
        }

        private void OnRunFinished()
        {
            if (IsDisposed) return;
            bool wasCancelled = _cancel;
            _running = false;
            _activeJob = null;
            SetRunningUi(false);

            int done = _jobs.Count(j => j.Status == JobStatus.Done);
            int failed = _jobs.Count(j => j.Status == JobStatus.Failed);
            int cancelled = _jobs.Count(j => j.Status == JobStatus.Cancelled);
            int pending = _jobs.Count(j => j.Status == JobStatus.Pending);

            if (wasCancelled)
            {
                _lblCurrent.Text = pending > 0 ? "已取消，剩余 " + pending + " 个文件未处理" : "已取消";
            }
            else if (failed > 0)
            {
                _lblCurrent.Text = "处理完成，其中 " + failed + " 个失败（双击该行查看原因）";
            }
            else if (pending == 0 && cancelled == 0 && done > 0)
            {
                _lblCurrent.Text = "全部解密完成";
            }

            int finished = done + failed + cancelled;
            if (pending == 0 && wasCancelled == false) _progress.Value1000 = 1000;
            else if (_runTotal > 0) _progress.Value1000 = Math.Min(1000, _runDone * 1000 / _runTotal);
            UpdateSummaryStatic();
            UpdateStartButton();
            _btnClear.Enabled = _jobs.Count > 0;
            _btnOpenOut.Enabled = AnyDone();
            TrimWorkingSet();
        }

        private void RequestCancel()
        {
            if (!_running) return;
            _cancel = true;
            _btnCancel.Enabled = false;
            _lblCurrent.Text = "正在取消…";
            PythonBackend backend = _backend;
            if (backend != null)
            {
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { backend.Cancel(); } catch { } });
            }
        }

        private void SetRunningUi(bool running)
        {
            _running = running;
            _btnAddFiles.Enabled = !running;
            _btnAddFolder.Enabled = !running;
            _btnClear.Enabled = !running && _jobs.Count > 0;
            _btnCancel.Enabled = running;
            _chkTags.Enabled = !running;
            _lblFormat.Enabled = !running;
            _cmbFormat.Enabled = !running;
            _rbSame.Enabled = !running;
            _rbCustom.Enabled = !running;
            _btnKeys.Enabled = !running;
            _btnOpenOut.Enabled = AnyDone();
            ApplyOutputUi();
            UpdateStartButton();
        }

        private void UpdateStartButton()
        {
            if (_btnStart == null) return;
            int eligible = _jobs.Count(j => j.Status == JobStatus.Pending || j.Status == JobStatus.Failed || j.Status == JobStatus.Cancelled);
            int pendingLike = _jobs.Count(j => j.Status == JobStatus.Pending || j.Status == JobStatus.Cancelled);
            int failed = _jobs.Count(j => j.Status == JobStatus.Failed);
            if (_running) _btnStart.Text = "正在解密…";
            else if (pendingLike == 0 && failed > 0) _btnStart.Text = "重试失败项";
            else _btnStart.Text = "开始解密";
            bool enable = !_running && eligible > 0;
            _btnStart.Enabled = enable;
            if (_btnClear != null) _btnClear.Enabled = !_running && _jobs.Count > 0;
            if (enable)
            {
                _btnStart.BackColor = Theme.Accent;
                _btnStart.ForeColor = Color.White;
                _btnStart.FlatAppearance.BorderColor = Theme.Accent;
                _btnStart.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
                _btnStart.FlatAppearance.MouseDownBackColor = Theme.AccentDown;
            }
            else
            {
                _btnStart.BackColor = Color.FromArgb(241, 245, 249);
                _btnStart.ForeColor = Color.FromArgb(148, 163, 184);
                _btnStart.FlatAppearance.BorderColor = Theme.Border;
                _btnStart.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
                _btnStart.FlatAppearance.MouseDownBackColor = Color.FromArgb(241, 245, 249);
            }
            _btnStart.Invalidate();
        }

        private void UpdateProgressBar(int currentJobProgress)
        {
            if (_runTotal <= 0) return;
            double cur = 0;
            if (_activeJob != null && currentJobProgress > 0) cur = currentJobProgress / 100.0;
            double total = (_runDone + cur) / _runTotal;
            _progress.Value1000 = (int)Math.Max(0, Math.Min(1000, Math.Round(total * 1000)));
        }

        private void UpdateSummaryStatic()
        {
            if (_lblSummary == null) return;
            if (_running) return;
            if (_jobs.Count == 0)
            {
                _lblSummary.Text = "尚未添加文件";
                return;
            }
            int done = _jobs.Count(j => j.Status == JobStatus.Done);
            int failed = _jobs.Count(j => j.Status == JobStatus.Failed);
            int pending = _jobs.Count(j => j.Status == JobStatus.Pending);
            int cancelled = _jobs.Count(j => j.Status == JobStatus.Cancelled);
            string s = "共 " + _jobs.Count + " 个 · 已完成 " + done + " · 失败 " + failed + " · 待处理 " + (pending + cancelled);
            _lblSummary.Text = s;
        }

        private void UpdateSummaryRunning(int doneInRun, int total)
        {
            if (_lblSummary == null) return;
            int done = _jobs.Count(j => j.Status == JobStatus.Done);
            int failed = _jobs.Count(j => j.Status == JobStatus.Failed);
            _lblSummary.Text = "本次进度 " + doneInRun + " / " + total + " · 已完成 " + done + " · 失败 " + failed;
        }

        // =====================================================================
        // 列表绘制
        // =====================================================================
        private void UpdateRow(BatchJob job)
        {
            ListViewItem item;
            if (!_items.TryGetValue(job, out item)) return;
            while (item.SubItems.Count < 5) item.SubItems.Add("");
            item.SubItems[0].Text = job.FileName;
            item.SubItems[1].Text = FormatText(job);
            item.SubItems[2].Text = Theme.FormatSize(job.FileSize);
            item.SubItems[3].Text = StatusText(job);
            item.SubItems[4].Text = DetailText(job);
            if (job.Status == JobStatus.Failed) item.ToolTipText = job.Message;
            else if (job.Status == JobStatus.Done && job.OutputPath != null) item.ToolTipText = job.OutputPath;
            else item.ToolTipText = "";
            if (_list != null) _list.Invalidate();
        }

        private static string FormatText(BatchJob job)
        {
            if (job.TargetFormat != OutputFormat.Original) return OutputFormats.Tag(job.TargetFormat);
            if (!string.IsNullOrEmpty(job.Container)) return job.Container.ToUpperInvariant();
            string ext = Path.GetExtension(job.InputPath);
            if (string.IsNullOrEmpty(ext)) return "?";
            ext = ext.TrimStart('.').ToUpperInvariant();
            return ext.Length > 8 ? ext.Substring(0, 8) : ext;
        }

        private static string StatusText(BatchJob job)
        {
            switch (job.Status)
            {
                case JobStatus.Pending: return "待处理";
                case JobStatus.Running:
                    if (!string.IsNullOrEmpty(job.Message) && job.Message.StartsWith("正在转码", StringComparison.Ordinal)) return "转码中";
                    return "解密中 " + job.Progress + "%";
                case JobStatus.Done: return "已完成";
                case JobStatus.Failed: return "失败";
                case JobStatus.Cancelled: return "已取消";
                default: return "";
            }
        }

        private static string DetailText(BatchJob job)
        {
            switch (job.Status)
            {
                case JobStatus.Pending:
                    string wait = string.IsNullOrEmpty(job.Message) ? "等待开始" : job.Message;
                    if (job.TargetFormat != OutputFormat.Original) wait += " · 输出 " + OutputFormats.Tag(job.TargetFormat);
                    return wait;
                case JobStatus.Running:
                    return string.IsNullOrEmpty(job.Message) ? "正在调用 Python 后端…" : job.Message;
                case JobStatus.Done:
                    if (job.OutputPath == null) return job.Message;
                    return job.Message + "  →  " + Path.GetFileName(job.OutputPath);
                case JobStatus.Failed: return job.Message;
                case JobStatus.Cancelled: return "已取消，源文件未改动";
                default: return "";
            }
        }

        private static Color StatusColor(JobStatus st)
        {
            switch (st)
            {
                case JobStatus.Pending: return Theme.Faint;
                case JobStatus.Running: return Theme.Accent;
                case JobStatus.Done: return Theme.Success;
                case JobStatus.Failed: return Theme.Danger;
                case JobStatus.Cancelled: return Theme.Warning;
                default: return Theme.Muted;
            }
        }

        private void ListDrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            Graphics g = e.Graphics;
            using (var bg = new SolidBrush(Color.FromArgb(248, 250, 252)))
                g.FillRectangle(bg, e.Bounds);
            using (var line = new Pen(Color.FromArgb(226, 232, 240)))
                g.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var r = new Rectangle(e.Bounds.X + Theme.S(12), e.Bounds.Y, e.Bounds.Width - Theme.S(16), e.Bounds.Height);
            TextRenderer.DrawText(g, e.Header.Text, _list.HeaderFont, r, Color.FromArgb(100, 116, 139),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        // 整行由 BatchJob 数据一次画完：不再依赖 ListView 的子项文本或 DrawSubItem 回调，
        // 从根上避免某些重绘/句柄重建时机下只画出第一列（状态点+文件名）而其它列空白的问题。
        private void ListDrawItem(object sender, DrawListViewItemEventArgs e)
        {
            var job = e.Item.Tag as BatchJob;
            if (job == null) { e.DrawDefault = true; return; }
            Graphics g = e.Graphics;
            int rowW = Math.Max(_list.ClientSize.Width, e.Bounds.Right);
            var row = new Rectangle(0, e.Bounds.Top, rowW, e.Bounds.Height);
            Color bgColor = e.Item.Selected ? Color.FromArgb(239, 246, 255) : Color.White;
            using (var bg = new SolidBrush(bgColor))
                g.FillRectangle(bg, row);
            using (var line = new Pen(Color.FromArgb(241, 245, 249)))
                g.DrawLine(line, row.Left, row.Bottom - 1, row.Right, row.Bottom - 1);

            int x = 0;
            int cols = Math.Min(5, _list.Columns.Count);
            for (int c = 0; c < cols; c++)
            {
                int w = _list.Columns[c].Width;
                if (w <= 0) continue;
                DrawRowCell(g, job, c, new Rectangle(x, row.Top, w, row.Height));
                x += w;
                if (x >= row.Right) break;
            }
        }

        private void DrawRowCell(Graphics g, BatchJob job, int col, Rectangle b)
        {
            const TextFormatFlags baseFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.Left;

            if (col == 0)
            {
                Color dot = StatusColor(job.Status);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int dotSize = Math.Max(2, Theme.S(7));
                using (var br = new SolidBrush(dot))
                    g.FillEllipse(br, b.X + Theme.S(12), b.Y + (b.Height - dotSize) / 2, dotSize, dotSize);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                var r = new Rectangle(b.X + Theme.S(27), b.Y, Math.Max(Theme.S(10), b.Width - Theme.S(33)), b.Height);
                TextRenderer.DrawText(g, job.FileName, _list.BodyFont, r, Theme.Text, baseFlags);
                return;
            }

            string text;
            Color color = Theme.Muted;
            Font font = _list.SmallFont;
            if (col == 1)
            {
                text = FormatText(job);
                color = Color.FromArgb(71, 85, 105);
            }
            else if (col == 2)
            {
                text = Theme.FormatSize(job.FileSize);
                font = Theme.MonoFont;
                color = Theme.Muted;
            }
            else if (col == 3)
            {
                text = StatusText(job);
                color = StatusColor(job.Status);
            }
            else
            {
                text = DetailText(job);
                if (job.Status == JobStatus.Failed) color = Theme.Danger;
                else if (job.Status == JobStatus.Running) color = Theme.Accent;
                else if (job.Status == JobStatus.Done) color = Color.FromArgb(71, 85, 105);
                else if (job.Status == JobStatus.Pending) color = Theme.Faint;
                else if (job.Status == JobStatus.Cancelled) color = Theme.Warning;
            }
            var rr = new Rectangle(b.X + Theme.S(12), b.Y, Math.Max(Theme.S(10), b.Width - Theme.S(20)), b.Height);
            TextRenderer.DrawText(g, text, font, rr, color, baseFlags);
        }

        private void ListEmptyPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle area = _list.ClientRectangle;
            if (_dragOver)
            {
                using (var bg = new SolidBrush(Color.FromArgb(239, 246, 255)))
                    g.FillRectangle(bg, area);
            }
            int cy = Math.Max(Theme.S(60), area.Height / 2 - Theme.S(20));
            using (var f1 = Theme.UiFont(13f, FontStyle.Bold))
            using (var f2 = Theme.UiFont(9f))
            {
                var r1 = new Rectangle(Theme.S(10), cy - Theme.S(34), area.Width - Theme.S(20), Theme.S(32));
                TextRenderer.DrawText(g, _dragOver ? "松开鼠标，添加到列表" : "把加密歌曲或文件夹拖到这里", f1, r1, Color.FromArgb(107, 114, 128),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                var r2 = new Rectangle(Theme.S(10), cy + Theme.S(4), area.Width - Theme.S(20), Theme.S(24));
                TextRenderer.DrawText(g, "支持 NCM / QMC / KGM / KGMA / KGG / KWM，或点击左上角“添加文件”", f2, r2, Theme.Faint,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                var r3 = new Rectangle(Theme.S(10), cy + Theme.S(30), area.Width - Theme.S(20), Theme.S(24));
                TextRenderer.DrawText(g, "全程本地离线处理 · 纯界面调度外部 Python 源码 · 原格式不重编码", f2, r3, Theme.Faint,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // =====================================================================
        // 打开位置 / 辅助
        // =====================================================================
        private BatchJob SelectedJob()
        {
            if (_list.SelectedItems.Count == 0) return null;
            return _list.SelectedItems[0].Tag as BatchJob;
        }

        private BatchJob SelectedDoneJob()
        {
            foreach (ListViewItem it in _list.SelectedItems)
            {
                var j = it.Tag as BatchJob;
                if (j != null && j.Status == JobStatus.Done) return j;
            }
            return null;
        }

        private bool AnyDone()
        {
            return _jobs.Any(j => j.Status == JobStatus.Done);
        }

        private void OpenJobOutput(BatchJob job)
        {
            try
            {
                if (!string.IsNullOrEmpty(job.OutputPath) && File.Exists(job.OutputPath))
                    Process.Start("explorer.exe", "/select,\"" + job.OutputPath + "\"");
                else if (job.OutputPath != null)
                    Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(job.OutputPath) + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开资源管理器：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenJobSource(BatchJob job)
        {
            try
            {
                Process.Start("explorer.exe", "/select,\"" + job.InputPath + "\"");
            }
            catch { }
        }

        private void OpenAnyOutput()
        {
            BatchJob job = SelectedDoneJob() ?? _jobs.LastOrDefault(j => j.Status == JobStatus.Done);
            if (job != null) { OpenJobOutput(job); return; }
            string dir = _rbCustom.Checked ? _txtOutDir.Text.Trim() : "";
            if (dir.Length > 0 && Directory.Exists(dir))
            {
                try { Process.Start("explorer.exe", "\"" + dir + "\""); } catch { }
            }
        }

        private void UpdateMemoryLabel()
        {
            try
            {
                if (_selfProc == null) _selfProc = Process.GetCurrentProcess();
                _selfProc.Refresh();
                double ws = _selfProc.WorkingSet64 / 1048576.0;
                double commit = _selfProc.PrivateMemorySize64 / 1048576.0;
                _lblMemory.Text = "界面内存 " + ws.ToString("0.0") + " MB · 提交 " + commit.ToString("0.0") + " MB";
                int padX = Theme.S(16);
                int left = _bottomCard.ClientSize.Width - padX - _lblMemory.Width;
                if (_lblMemory.Left != left) _lblMemory.Location = new Point(left, Theme.S(11));
                int curW = Math.Max(Theme.S(60), _bottomCard.ClientSize.Width - padX * 2 - _lblMemory.Width - Theme.S(12));
                if (_lblCurrent.Width != curW) _lblCurrent.Width = curW;
            }
            catch { }
        }

        private sealed class FormatItem
        {
            public readonly OutputFormat Value;
            public readonly string Text;
            public FormatItem(OutputFormat value, string text) { Value = value; Text = text; }
            public override string ToString() { return Text; }
        }

        private static string Short(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }
}
