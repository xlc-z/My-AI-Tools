using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace AutoClicker
{
    public sealed class MainForm : Form
    {
        // ---------- Win32：全局热键 / 鼠标激活 ----------
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 0x4C4C;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int HTCLIENT = 1;
        private const int MA_NOACTIVATE = 3;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        // ---------- Win32：后台窗口拾取 ----------
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT p);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int maxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        // ---------- 布局常量（96 DPI 逻辑像素，按设备 DPI 显式缩放） ----------
        private const int ClientW = 436;
        private const int ClientH = 654;
        private const int CardX = 18;
        private const int CardW = 400;

        // ---------- 配色 ----------
        private static readonly Color BgColor = Color.FromArgb(245, 246, 248);
        private static readonly Color CardBorder = Color.FromArgb(226, 229, 234);
        private static readonly Color TextPrimary = Color.FromArgb(22, 24, 29);
        private static readonly Color TextSecondary = Color.FromArgb(107, 114, 128);
        private static readonly Color Accent = Color.FromArgb(37, 99, 235);
        private static readonly Color AccentHover = Color.FromArgb(29, 78, 216);
        private static readonly Color AccentDown = Color.FromArgb(30, 64, 175);
        private static readonly Color Danger = Color.FromArgb(220, 38, 38);
        private static readonly Color DangerHover = Color.FromArgb(185, 28, 28);
        private static readonly Color DangerDown = Color.FromArgb(153, 27, 27);
        private static readonly Color SuccessText = Color.FromArgb(22, 101, 52);
        private static readonly Color WarningText = Color.FromArgb(180, 83, 9);

        private enum PickKind
        {
            None = 0,
            ScreenPoint = 1,
            WindowLock = 2
        }

        private readonly string _fontFamily;
        private readonly float _scale;

        // ---------- 控件 ----------
        private Panel header;
        private Label lblHotkeyBadge;
        private Panel cardParams, cardPos, cardLoop;
        private NumericUpDown numInterval, numX, numY, numMax;
        private ComboBox cboButton, cboType, cboHotkey;
        private CheckBox chkTopMost, chkNoActivate;
        private RadioButton radFollow, radFixed, radBackground;
        private Button btnPick, btnLockWindow, btnStart;
        private Label lblTarget, lblStatus, lblAdmin;
        private LinkLabel lnkAdmin;
        private ToolTip tips;

        // ---------- 状态 ----------
        private readonly ClickEngine _engine;
        private System.Windows.Forms.Timer _uiTimer, _pickTimer;
        private bool _wasRunning;
        private bool _lastRunBackground;
        private bool _hotkeyRegistered;
        private PickKind _pickKind = PickKind.None;
        private int _pickSecondsLeft;
        private bool _targetLocked;
        private IntPtr _targetHwnd = IntPtr.Zero;
        private string _targetTitle = "";
        private int _targetClientX;
        private int _targetClientY;

        public MainForm()
        {
            _fontFamily = PickFontFamily();

            int dpi = 96;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpi = (int)Math.Round(g.DpiX);
                }
            }
            catch
            {
                try { dpi = DeviceDpi; } catch { }
            }
            if (dpi < 96) dpi = 96;
            _scale = dpi / 96f;

            AutoScaleMode = AutoScaleMode.None;
            ClientSize = Z(ClientW, ClientH);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgColor;
            Font = new Font(_fontFamily, 9.5F);
            Text = "连点器";
            DoubleBuffered = true;

            _engine = new ClickEngine();

            BuildUi();
            LoadSettings();
            ApplyAdminState();
            UpdatePositionInputs();

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 100;
            _uiTimer.Tick += delegate { RefreshUi(); };
            _uiTimer.Start();

            _pickTimer = new System.Windows.Forms.Timer();
            _pickTimer.Interval = 1000;
            _pickTimer.Tick += PickTimer_Tick;
        }

        // ---------- DPI 缩放辅助 ----------
        private int S(int v)
        {
            return (int)Math.Round(v * _scale);
        }

        private Point P(int x, int y)
        {
            return new Point(S(x), S(y));
        }

        private Size Z(int w, int h)
        {
            return new Size(S(w), S(h));
        }

        private static string PickFontFamily()
        {
            string[] candidates = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" };
            foreach (string name in candidates)
            {
                try
                {
                    using (FontFamily ff = new FontFamily(name))
                    {
                        return name;
                    }
                }
                catch (ArgumentException)
                {
                }
            }
            return SystemFonts.MessageBoxFont.FontFamily.Name;
        }

        private Font UiFont(float size)
        {
            return new Font(_fontFamily, size);
        }

        private Font UiFont(float size, FontStyle style)
        {
            return new Font(_fontFamily, size, style);
        }

        // =====================================================================
        // 界面构建
        // =====================================================================
        private void BuildUi()
        {
            tips = new ToolTip();
            tips.AutoPopDelay = 12000;
            tips.InitialDelay = 350;
            tips.ReshowDelay = 100;

            BuildHeader();
            BuildParamsCard();
            BuildPositionCard();
            BuildLoopCard();
            BuildActions();
        }

        private void BuildHeader()
        {
            header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = S(62);
            header.BackColor = Color.White;
            header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(CardBorder))
                {
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
                }
            };
            Controls.Add(header);

            Label lblTitle = new Label();
            lblTitle.Text = "连点器";
            lblTitle.AutoSize = true;
            lblTitle.Font = UiFont(16.5F, FontStyle.Bold);
            lblTitle.ForeColor = TextPrimary;
            lblTitle.BackColor = Color.White;
            lblTitle.Location = P(20, 8);
            header.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "自动连点工具 · 支持后台窗口点击 · 全局热键启停";
            lblSub.AutoSize = true;
            lblSub.Font = UiFont(8.5F);
            lblSub.ForeColor = TextSecondary;
            lblSub.BackColor = Color.White;
            lblSub.Location = P(21, 38);
            header.Controls.Add(lblSub);

            lblHotkeyBadge = new Label();
            lblHotkeyBadge.Text = "全局热键 F6";
            lblHotkeyBadge.AutoSize = true;
            lblHotkeyBadge.Font = UiFont(9F, FontStyle.Bold);
            lblHotkeyBadge.ForeColor = Accent;
            lblHotkeyBadge.BackColor = Color.White;
            lblHotkeyBadge.Location = P(318, 22);
            header.Controls.Add(lblHotkeyBadge);
            header.Resize += delegate { LayoutBadge(); };
        }

        private void LayoutBadge()
        {
            if (lblHotkeyBadge == null || header == null) return;
            int w = TextRenderer.MeasureText(lblHotkeyBadge.Text, lblHotkeyBadge.Font).Width;
            int margin = S(20);
            int x = header.Width - w - margin;
            if (x < margin) x = margin;
            lblHotkeyBadge.Location = new Point(x, lblHotkeyBadge.Location.Y);
        }

        private static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private void CardPaint(object sender, PaintEventArgs e)
        {
            Panel p = (Panel)sender;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = RoundedRect(new RectangleF(0.5f, 0.5f, p.Width - 1.5f, p.Height - 1.5f), 8f * _scale))
            using (Pen pen = new Pen(CardBorder, Math.Max(1f, _scale)))
            {
                e.Graphics.DrawPath(pen, path);
            }
        }

        private Panel CreateCard(string title, int x, int y, int w, int h)
        {
            Panel p = new Panel();
            p.Location = P(x, y);
            p.Size = Z(w, h);
            p.BackColor = Color.White;
            p.Paint += CardPaint;
            using (GraphicsPath rp = RoundedRect(new RectangleF(0f, 0f, S(w), S(h)), 8f * _scale))
            {
                p.Region = new Region(rp);
            }

            Label t = new Label();
            t.Text = title;
            t.AutoSize = true;
            t.Font = UiFont(10F, FontStyle.Bold);
            t.ForeColor = TextPrimary;
            t.BackColor = Color.White;
            t.Location = P(16, 10);
            p.Controls.Add(t);

            Controls.Add(p);
            return p;
        }

        private Label AddRowLabel(Control parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = TextPrimary;
            l.BackColor = Color.White;
            l.Location = P(x, y);
            parent.Controls.Add(l);
            return l;
        }

        private Label AddHint(Control parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = UiFont(8.2F);
            l.ForeColor = TextSecondary;
            l.BackColor = Color.White;
            l.Location = P(x, y);
            parent.Controls.Add(l);
            return l;
        }

        private NumericUpDown MakeNumeric(decimal min, decimal max, decimal value, decimal increment, int x, int y, int w)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Value = value;
            n.Increment = increment;
            n.BorderStyle = BorderStyle.FixedSingle;
            n.Location = P(x, y);
            n.Size = Z(w, 26);
            return n;
        }

        private Button MakeSecondaryButton(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            b.BackColor = Color.White;
            b.ForeColor = TextPrimary;
            b.Font = UiFont(9F);
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            b.Location = P(x, y);
            b.Size = Z(w, h);
            return b;
        }

        private void BuildParamsCard()
        {
            cardParams = CreateCard("点击参数", CardX, 74, CardW, 150);

            AddRowLabel(cardParams, "间隔（毫秒）", 16, 44);
            numInterval = MakeNumeric(0, 3600000, 100, 10, 132, 40, 100);
            numInterval.TabIndex = 0;
            cardParams.Controls.Add(numInterval);
            AddHint(cardParams, "0 = 极速（不等待）", 242, 45);
            tips.SetToolTip(numInterval, "相邻两组点击之间的时间间隔（0 – 3600000 毫秒）。填 0 为极速模式：不等待，连续发送点击，实际速度取决于系统与目标窗口的处理能力。");

            AddRowLabel(cardParams, "鼠标按键", 16, 78);
            cboButton = new ComboBox();
            cboButton.DropDownStyle = ComboBoxStyle.DropDownList;
            cboButton.Items.AddRange(new object[] { "左键", "右键", "中键", "左右键同时" });
            cboButton.SelectedIndex = 0;
            cboButton.Location = P(132, 74);
            cboButton.Width = S(100);
            cboButton.TabIndex = 1;
            cardParams.Controls.Add(cboButton);
            tips.SetToolTip(cboButton, "左右键同时：每个周期依次发送一次左键点击和一次右键点击。");

            AddRowLabel(cardParams, "点击方式", 16, 112);
            cboType = new ComboBox();
            cboType.DropDownStyle = ComboBoxStyle.DropDownList;
            cboType.Items.AddRange(new object[] { "单击", "双击" });
            cboType.SelectedIndex = 0;
            cboType.Location = P(132, 108);
            cboType.Width = S(100);
            cboType.TabIndex = 2;
            cardParams.Controls.Add(cboType);
            tips.SetToolTip(cboType, "双击：每组间隔内快速发送连续两次点击。");
        }

        private void BuildPositionCard()
        {
            cardPos = CreateCard("点击位置", CardX, 232, CardW, 156);

            radFollow = new RadioButton();
            radFollow.Text = "跟随鼠标当前位置（默认）";
            radFollow.AutoSize = true;
            radFollow.ForeColor = TextPrimary;
            radFollow.BackColor = Color.White;
            radFollow.Location = P(16, 32);
            radFollow.Checked = true;
            radFollow.TabIndex = 3;
            radFollow.CheckedChanged += OnPositionModeChanged;
            cardPos.Controls.Add(radFollow);

            radFixed = new RadioButton();
            radFixed.Text = "固定坐标";
            radFixed.AutoSize = true;
            radFixed.ForeColor = TextPrimary;
            radFixed.BackColor = Color.White;
            radFixed.Location = P(16, 62);
            radFixed.TabIndex = 4;
            radFixed.CheckedChanged += OnPositionModeChanged;
            cardPos.Controls.Add(radFixed);

            Label lblX = AddRowLabel(cardPos, "X", 114, 65);
            numX = MakeNumeric(-100000, 100000, 0, 10, 130, 60, 64);
            numX.TextAlign = HorizontalAlignment.Center;
            numX.TabIndex = 5;
            cardPos.Controls.Add(numX);

            Label lblY = AddRowLabel(cardPos, "Y", 202, 65);
            numY = MakeNumeric(-100000, 100000, 0, 10, 218, 60, 64);
            numY.TextAlign = HorizontalAlignment.Center;
            numY.TabIndex = 6;
            cardPos.Controls.Add(numY);

            btnPick = MakeSecondaryButton("拾取位置", 286, 59, 98, 28);
            btnPick.TabIndex = 7;
            btnPick.Click += delegate { StartScreenPickCountdown(); };
            cardPos.Controls.Add(btnPick);
            tips.SetToolTip(btnPick, "点击后 3 秒内把鼠标移到目标位置，倒计时结束自动记录屏幕坐标。");

            radBackground = new RadioButton();
            radBackground.Text = "后台窗口点击（不占用鼠标，可切后台）";
            radBackground.AutoSize = true;
            radBackground.ForeColor = TextPrimary;
            radBackground.BackColor = Color.White;
            radBackground.Location = P(16, 92);
            radBackground.TabIndex = 8;
            radBackground.CheckedChanged += OnPositionModeChanged;
            cardPos.Controls.Add(radBackground);

            btnLockWindow = MakeSecondaryButton("选择窗口 (3秒)", 16, 118, 118, 28);
            btnLockWindow.TabIndex = 9;
            btnLockWindow.Click += delegate { StartWindowPickCountdown(); };
            cardPos.Controls.Add(btnLockWindow);
            tips.SetToolTip(btnLockWindow, "点击后 3 秒内把鼠标移到目标窗口上（指向要连点的位置），倒计时结束自动锁定该窗口并记录窗口内坐标。");

            lblTarget = new Label();
            lblTarget.Text = "未锁定（点左侧按钮，3 秒内指向目标窗口）";
            lblTarget.AutoSize = false;
            lblTarget.AutoEllipsis = true;
            lblTarget.ForeColor = TextSecondary;
            lblTarget.BackColor = Color.White;
            lblTarget.Font = UiFont(8.5F);
            lblTarget.Location = P(142, 112);
            lblTarget.Size = Z(246, 40);
            cardPos.Controls.Add(lblTarget);

            lblX.BackColor = Color.White;
            lblY.BackColor = Color.White;
        }

        private void BuildLoopCard()
        {
            cardLoop = CreateCard("循环与热键", CardX, 396, CardW, 136);

            AddRowLabel(cardLoop, "点击次数", 16, 40);
            numMax = MakeNumeric(0, 100000000, 0, 10, 132, 36, 100);
            numMax.TabIndex = 10;
            cardLoop.Controls.Add(numMax);
            AddHint(cardLoop, "0 表示不限次数", 242, 41);
            tips.SetToolTip(numMax, "达到该次数后自动停止；填 0 表示一直点击直到手动停止。");

            AddRowLabel(cardLoop, "启停热键", 16, 74);
            cboHotkey = new ComboBox();
            cboHotkey.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 1; i <= 12; i++)
            {
                cboHotkey.Items.Add("F" + i.ToString(CultureInfo.InvariantCulture));
            }
            cboHotkey.SelectedIndex = 5; // F6
            cboHotkey.Location = P(132, 70);
            cboHotkey.Width = S(100);
            cboHotkey.TabIndex = 11;
            cboHotkey.SelectedIndexChanged += OnHotkeyChanged;
            cardLoop.Controls.Add(cboHotkey);
            tips.SetToolTip(cboHotkey, "全局生效：在任意窗口按该键即可开始或停止连点。");

            chkTopMost = new CheckBox();
            chkTopMost.Text = "窗口置顶";
            chkTopMost.AutoSize = true;
            chkTopMost.ForeColor = TextPrimary;
            chkTopMost.BackColor = Color.White;
            chkTopMost.Location = P(242, 71);
            chkTopMost.TabIndex = 12;
            chkTopMost.CheckedChanged += delegate { ApplyTopMost(); };
            cardLoop.Controls.Add(chkTopMost);
            tips.SetToolTip(chkTopMost, "勾选后主窗口始终显示在其他窗口之上。");

            AddRowLabel(cardLoop, "全屏保护", 16, 103);
            chkNoActivate = new CheckBox();
            chkNoActivate.Text = "点击不抢焦点（全屏窗口不缩小）";
            chkNoActivate.AutoSize = true;
            chkNoActivate.ForeColor = TextPrimary;
            chkNoActivate.BackColor = Color.White;
            chkNoActivate.Location = P(132, 102);
            chkNoActivate.TabIndex = 13;
            chkNoActivate.Checked = true;
            cardLoop.Controls.Add(chkNoActivate);
            tips.SetToolTip(chkNoActivate, "勾选后，点击连点器窗口里的按钮和选项不会把焦点从全屏窗口抢走，全屏窗口不会被缩小；需要输入数值或拖动窗口时，点一下标题栏即可激活本窗口。");
        }

        private void BuildActions()
        {
            btnStart = new Button();
            btnStart.Text = "开始连点 (F6)";
            btnStart.FlatStyle = FlatStyle.Flat;
            btnStart.FlatAppearance.BorderSize = 0;
            btnStart.FlatAppearance.MouseOverBackColor = AccentHover;
            btnStart.FlatAppearance.MouseDownBackColor = AccentDown;
            btnStart.BackColor = Accent;
            btnStart.ForeColor = Color.White;
            btnStart.Font = UiFont(11.5F, FontStyle.Bold);
            btnStart.Cursor = Cursors.Hand;
            btnStart.UseVisualStyleBackColor = false;
            btnStart.Location = P(CardX, 546);
            btnStart.Size = Z(CardW, 44);
            btnStart.TabIndex = 14;
            btnStart.Click += delegate { ToggleRunning(); };
            Controls.Add(btnStart);

            lblStatus = new Label();
            lblStatus.Text = "已停止 · 已点击 0 次";
            lblStatus.ForeColor = TextSecondary;
            lblStatus.Font = UiFont(9F);
            lblStatus.AutoSize = false;
            lblStatus.TextAlign = ContentAlignment.MiddleCenter;
            lblStatus.BackColor = BgColor;
            lblStatus.Location = P(CardX, 596);
            lblStatus.Size = Z(CardW, 22);
            Controls.Add(lblStatus);

            lblAdmin = new Label();
            lblAdmin.Text = "标准权限运行，管理员窗口可能无法点击";
            lblAdmin.AutoSize = true;
            lblAdmin.Font = UiFont(8.2F);
            lblAdmin.ForeColor = TextSecondary;
            lblAdmin.BackColor = BgColor;
            lblAdmin.Location = P(CardX, 624);
            Controls.Add(lblAdmin);

            lnkAdmin = new LinkLabel();
            lnkAdmin.Text = "以管理员身份重启";
            lnkAdmin.AutoSize = false;
            lnkAdmin.TextAlign = ContentAlignment.MiddleRight;
            lnkAdmin.Font = UiFont(8.2F);
            lnkAdmin.LinkColor = Accent;
            lnkAdmin.ActiveLinkColor = AccentDown;
            lnkAdmin.VisitedLinkColor = Accent;
            lnkAdmin.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkAdmin.BackColor = BgColor;
            lnkAdmin.Location = P(CardX + CardW - 118, 622);
            lnkAdmin.Size = Z(118, 20);
            lnkAdmin.LinkClicked += RestartAsAdmin;
            Controls.Add(lnkAdmin);
        }

        // =====================================================================
        // 交互逻辑
        // =====================================================================
        private string HotkeyName()
        {
            int i = cboHotkey != null ? cboHotkey.SelectedIndex : 5;
            if (i < 0) i = 5;
            return "F" + (i + 1).ToString(CultureInfo.InvariantCulture);
        }

        private void OnPositionModeChanged(object sender, EventArgs e)
        {
            if (_pickKind != PickKind.None) CancelPick();
            UpdatePositionInputs();
        }

        private void UpdatePositionInputs()
        {
            bool busy = _pickKind != PickKind.None;
            bool fixedMode = radFixed.Checked;
            bool bgMode = radBackground.Checked;
            numX.Enabled = fixedMode && !busy;
            numY.Enabled = fixedMode && !busy;
            btnPick.Enabled = fixedMode && !busy;
            btnLockWindow.Enabled = bgMode && !busy;
        }

        private void CancelPick()
        {
            if (_pickKind == PickKind.None) return;
            _pickTimer.Stop();
            _pickKind = PickKind.None;
            btnPick.Text = "拾取位置";
            btnLockWindow.Text = _targetLocked ? "重新选择 (3秒)" : "选择窗口 (3秒)";
        }

        private void StartScreenPickCountdown()
        {
            if (_pickKind != PickKind.None || _engine.IsRunning) return;
            _pickKind = PickKind.ScreenPoint;
            _pickSecondsLeft = 3;
            btnPick.Text = "3 秒后拾取…";
            UpdatePositionInputs();
            _pickTimer.Start();
        }

        private void StartWindowPickCountdown()
        {
            if (_pickKind != PickKind.None || _engine.IsRunning) return;
            _pickKind = PickKind.WindowLock;
            _pickSecondsLeft = 3;
            btnLockWindow.Text = "3 秒后锁定…";
            UpdatePositionInputs();
            _pickTimer.Start();
        }

        private void PickTimer_Tick(object sender, EventArgs e)
        {
            _pickSecondsLeft--;
            if (_pickSecondsLeft > 0)
            {
                string suffix = _pickKind == PickKind.ScreenPoint ? " 秒后拾取…" : " 秒后锁定…";
                string text = _pickSecondsLeft.ToString(CultureInfo.InvariantCulture) + suffix;
                if (_pickKind == PickKind.ScreenPoint) btnPick.Text = text;
                else if (_pickKind == PickKind.WindowLock) btnLockWindow.Text = text;
                return;
            }

            _pickTimer.Stop();
            PickKind kind = _pickKind;
            _pickKind = PickKind.None;

            if (kind == PickKind.ScreenPoint)
            {
                Point p = Cursor.Position;
                SetNumericClamped(numX, p.X);
                SetNumericClamped(numY, p.Y);
                radFixed.Checked = true;
                btnPick.Text = "拾取位置";
                UpdatePositionInputs();
                lblStatus.ForeColor = SuccessText;
                lblStatus.Text = "已拾取坐标 (" + p.X.ToString(CultureInfo.InvariantCulture) + ", " + p.Y.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else if (kind == PickKind.WindowLock)
            {
                CaptureWindowAtPick();
                btnLockWindow.Text = _targetLocked ? "重新选择 (3秒)" : "选择窗口 (3秒)";
                UpdatePositionInputs();
            }
        }

        private void CaptureWindowAtPick()
        {
            Point sp = Cursor.Position;
            POINT pt = new POINT();
            pt.X = sp.X;
            pt.Y = sp.Y;

            IntPtr hwnd = WindowFromPoint(pt);
            if (hwnd == IntPtr.Zero)
            {
                WarnStatus("光标处没有可锁定的窗口，请重试");
                return;
            }

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id)
            {
                WarnStatus("不能锁定连点器自身窗口，请把鼠标移到其他程序窗口上");
                return;
            }

            POINT client = pt;
            ScreenToClient(hwnd, ref client);
            RECT rc;
            if (!GetClientRect(hwnd, out rc) || client.X < rc.Left || client.X >= rc.Right || client.Y < rc.Top || client.Y >= rc.Bottom)
            {
                WarnStatus("光标处在标题栏/边框等非内容区，请指向窗口内容区域重新选择");
                return;
            }

            string title = DescribeWindow(hwnd);
            _targetHwnd = hwnd;
            _targetTitle = title;
            _targetClientX = client.X;
            _targetClientY = client.Y;
            _targetLocked = true;

            lblTarget.ForeColor = TextPrimary;
            lblTarget.Text = "已锁定：" + title + "\n窗口内坐标 (" + client.X.ToString(CultureInfo.InvariantCulture) + ", " + client.Y.ToString(CultureInfo.InvariantCulture) + ")";
            tips.SetToolTip(lblTarget, "已锁定窗口：" + title + "（句柄 0x" + hwnd.ToInt64().ToString("X") + "）");
            lblStatus.ForeColor = SuccessText;
            lblStatus.Text = "已锁定窗口：" + title + "，点击位置 (" + client.X.ToString(CultureInfo.InvariantCulture) + ", " + client.Y.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private static string DescribeWindow(IntPtr hwnd)
        {
            StringBuilder sb = new StringBuilder(256);
            GetWindowText(hwnd, sb, sb.Capacity);
            string title = sb.ToString().Trim();
            if (title.Length == 0)
            {
                sb.Length = 0;
                GetClassName(hwnd, sb, sb.Capacity);
                title = sb.ToString().Trim();
            }
            if (title.Length == 0) title = "未命名窗口";
            if (title.Length > 15) title = title.Substring(0, 14) + "…";
            return title;
        }

        private void ResetTargetLock()
        {
            _targetLocked = false;
            _targetHwnd = IntPtr.Zero;
            _targetTitle = "";
            lblTarget.ForeColor = TextSecondary;
            lblTarget.Text = "未锁定（点左侧按钮，3 秒内指向目标窗口）";
            btnLockWindow.Text = "选择窗口 (3秒)";
            tips.SetToolTip(lblTarget, "");
        }

        private void WarnStatus(string message)
        {
            lblStatus.ForeColor = WarningText;
            lblStatus.Text = message;
        }

        private void OnHotkeyChanged(object sender, EventArgs e)
        {
            ApplyHotkey();
        }

        private void ApplyHotkey()
        {
            if (!IsHandleCreated) return;
            if (_hotkeyRegistered)
            {
                UnregisterHotKey(this.Handle, HOTKEY_ID);
                _hotkeyRegistered = false;
            }

            int index = cboHotkey.SelectedIndex;
            if (index < 0) index = 5;
            uint vk = (uint)(0x70 + index);
            bool ok = RegisterHotKey(this.Handle, HOTKEY_ID, 0, vk);
            _hotkeyRegistered = ok;

            lblHotkeyBadge.Text = ok ? ("全局热键 " + HotkeyName()) : "热键未生效";
            lblHotkeyBadge.ForeColor = ok ? Accent : WarningText;
            LayoutBadge();
            UpdateStartButton(_engine.IsRunning);

            if (!ok && !_engine.IsRunning)
            {
                lblStatus.ForeColor = WarningText;
                lblStatus.Text = "热键 " + HotkeyName() + " 注册失败，可能被占用；请换一个键";
            }
            else if (ok && !_engine.IsRunning && _pickKind == PickKind.None)
            {
                if (lblStatus.ForeColor == WarningText)
                {
                    lblStatus.ForeColor = TextSecondary;
                    lblStatus.Text = "已停止 · 已点击 " + _engine.ClickedCount.ToString("N0") + " 次";
                }
            }
        }

        private void ToggleRunning()
        {
            if (_engine.IsRunning)
            {
                _engine.Stop();
                RefreshUi();
            }
            else
            {
                StartRunning();
            }
        }

        private void StartRunning()
        {
            CancelPick();

            bool bg = radBackground.Checked;
            if (bg)
            {
                if (!_targetLocked || !IsWindow(_targetHwnd))
                {
                    ResetTargetLock();
                    WarnStatus("请先点「选择窗口」，3 秒内把鼠标指向要连点的窗口");
                    return;
                }
            }

            ClickSettings s = new ClickSettings();
            decimal v = ReadNumeric(numInterval, 100);
            SetNumericClamped(numInterval, v);
            s.IntervalMs = (int)v;

            s.Button = (MouseButtonKind)Math.Max(0, cboButton.SelectedIndex);
            s.DoubleClick = cboType.SelectedIndex == 1;

            if (bg)
            {
                s.BackgroundMode = true;
                s.TargetHwnd = _targetHwnd;
                s.ClientX = _targetClientX;
                s.ClientY = _targetClientY;
                s.FixedPosition = false;
            }
            else
            {
                s.BackgroundMode = false;
                s.FixedPosition = radFixed.Checked;

                decimal x = ReadNumeric(numX, 0);
                decimal y = ReadNumeric(numY, 0);
                SetNumericClamped(numX, x);
                SetNumericClamped(numY, y);
                s.PosX = (int)x;
                s.PosY = (int)y;
            }

            decimal max = ReadNumeric(numMax, 0);
            SetNumericClamped(numMax, max);
            s.MaxClicks = (int)max;

            _lastRunBackground = bg;
            lblStatus.ForeColor = TextSecondary;
            _engine.Start(s);
            RefreshUi();
        }

        private void UpdateStartButton(bool running)
        {
            string hk = HotkeyName();
            if (running)
            {
                btnStart.Text = "停止连点 (" + hk + ")";
                btnStart.BackColor = Danger;
                btnStart.FlatAppearance.MouseOverBackColor = DangerHover;
                btnStart.FlatAppearance.MouseDownBackColor = DangerDown;
            }
            else
            {
                btnStart.Text = "开始连点 (" + hk + ")";
                btnStart.BackColor = Accent;
                btnStart.FlatAppearance.MouseOverBackColor = AccentHover;
                btnStart.FlatAppearance.MouseDownBackColor = AccentDown;
            }
        }

        private void SetInputsEnabled(bool enabled)
        {
            cardParams.Enabled = enabled;
            cardPos.Enabled = enabled;
            cardLoop.Enabled = enabled;
        }

        private void RefreshUi()
        {
            bool running = _engine.IsRunning;
            if (running != _wasRunning)
            {
                _wasRunning = running;
                SetInputsEnabled(!running);
                UpdateStartButton(running);
                if (running)
                {
                    Text = "连点器 - 运行中";
                    lblStatus.ForeColor = AccentDown;
                    lblStatus.Text = (_lastRunBackground ? "后台点击中 · 已点击 0 次" : "运行中 · 已点击 0 次");
                }
                else
                {
                    Text = "连点器";
                    long count = _engine.ClickedCount;
                    StopReason reason = _engine.StopReason;
                    if (reason == StopReason.Error)
                    {
                        lblStatus.ForeColor = Danger;
                        lblStatus.Text = _engine.LastError ?? "点击发送失败";
                        if (_targetLocked && !IsWindow(_targetHwnd)) ResetTargetLock();
                    }
                    else if (reason == StopReason.LimitReached)
                    {
                        lblStatus.ForeColor = SuccessText;
                        lblStatus.Text = "已完成 " + count.ToString("N0") + " 次点击";
                    }
                    else
                    {
                        lblStatus.ForeColor = TextSecondary;
                        lblStatus.Text = "已停止 · 已点击 " + count.ToString("N0") + " 次";
                    }
                }
            }

            if (running)
            {
                lblStatus.Text = (_lastRunBackground ? "后台点击中 · 已点击 " : "运行中 · 已点击 ") + _engine.ClickedCount.ToString("N0") + " 次";
            }
        }

        // =====================================================================
        // 数值、热键消息、管理员与设置持久化
        // =====================================================================
        private static decimal ReadNumeric(NumericUpDown n, decimal fallback)
        {
            decimal v;
            string text = (n.Text ?? "").Trim().Replace(",", "");
            if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out v))
            {
                if (v < n.Minimum) v = n.Minimum;
                if (v > n.Maximum) v = n.Maximum;
                return v;
            }
            return n.Value;
        }

        private static void SetNumericClamped(NumericUpDown n, decimal v)
        {
            if (v < n.Minimum) v = n.Minimum;
            if (v > n.Maximum) v = n.Maximum;
            try { n.Value = v; } catch (ArgumentOutOfRangeException) { }
        }

        private static void SetNumericFromText(NumericUpDown n, string text)
        {
            decimal v;
            if (decimal.TryParse((text ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out v))
            {
                SetNumericClamped(n, v);
            }
        }

        private void ApplyTopMost()
        {
            if (!IsHandleCreated) return;
            TopMost = chkTopMost.Checked;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyHotkey();
            TopMost = chkTopMost.Checked;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                ToggleRunning();
                return;
            }
            // 全屏保护：点击窗口内容区（包括子控件）时不激活本窗口，避免全屏的目标窗口因失去焦点而缩小/最小化。
            // 点击标题栏（非客户区）仍可正常激活窗口，便于输入数值或拖动窗口。
            if (m.Msg == WM_MOUSEACTIVATE && chkNoActivate != null && chkNoActivate.Checked)
            {
                // WM_MOUSEACTIVATE 的 lParam：低 16 位是命中测试码（如 HTCLIENT=1），高 16 位是鼠标消息 ID
                int hitTest = (int)(m.LParam.ToInt64() & 0xFFFF);
                if (hitTest == HTCLIENT)
                {
                    m.Result = (IntPtr)MA_NOACTIVATE;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private void ApplyAdminState()
        {
            bool isAdmin = false;
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    isAdmin = p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
            }

            if (isAdmin)
            {
                lblAdmin.Text = "已以管理员身份运行";
                lblAdmin.ForeColor = SuccessText;
                lnkAdmin.Visible = false;
            }
            else
            {
                lblAdmin.Text = "标准权限运行，管理员窗口可能无法点击";
                lblAdmin.ForeColor = TextSecondary;
                lnkAdmin.Visible = true;
            }
        }

        private void RestartAsAdmin(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                _engine.Stop();
                Close();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // 用户取消了 UAC 提示
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法以管理员身份启动：" + ex.Message, "连点器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static string SettingsDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoClicker");
            }
        }

        private void LoadSettings()
        {
            try
            {
                string path = Path.Combine(SettingsDirectory, "settings.ini");
                if (!File.Exists(path)) return;

                Dictionary<string, string> map = new Dictionary<string, string>();
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int idx = raw.IndexOf('=');
                    if (idx <= 0) continue;
                    map[raw.Substring(0, idx).Trim()] = raw.Substring(idx + 1).Trim();
                }

                string v;
                if (map.TryGetValue("Interval", out v)) SetNumericFromText(numInterval, v);
                if (map.TryGetValue("Button", out v))
                {
                    int i;
                    if (int.TryParse(v, out i) && i >= 0 && i < cboButton.Items.Count) cboButton.SelectedIndex = i;
                }
                if (map.TryGetValue("Type", out v))
                {
                    int i;
                    if (int.TryParse(v, out i) && i >= 0 && i < cboType.Items.Count) cboType.SelectedIndex = i;
                }
                if (map.TryGetValue("FollowMouse", out v))
                {
                    if (v == "0") radFixed.Checked = true; else radFollow.Checked = true;
                }
                if (map.TryGetValue("PositionMode", out v))
                {
                    int mode;
                    if (int.TryParse(v, out mode))
                    {
                        if (mode == 1) radFixed.Checked = true;
                        else if (mode == 2) radBackground.Checked = true;
                        else radFollow.Checked = true;
                    }
                }
                if (map.TryGetValue("X", out v)) SetNumericFromText(numX, v);
                if (map.TryGetValue("Y", out v)) SetNumericFromText(numY, v);
                if (map.TryGetValue("MaxClicks", out v)) SetNumericFromText(numMax, v);
                if (map.TryGetValue("Hotkey", out v))
                {
                    int i;
                    if (int.TryParse(v, out i) && i >= 0 && i < cboHotkey.Items.Count) cboHotkey.SelectedIndex = i;
                }
                if (map.TryGetValue("TopMost", out v))
                {
                    chkTopMost.Checked = (v == "1");
                }
                if (map.TryGetValue("NoActivate", out v))
                {
                    chkNoActivate.Checked = (v != "0");
                }
            }
            catch
            {
                // 配置读取失败时使用默认值
            }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("Interval=" + ((long)ReadNumeric(numInterval, 100)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Button=" + cboButton.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Type=" + cboType.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("FollowMouse=" + (radFollow.Checked ? "1" : "0"));
                int posMode = radFollow.Checked ? 0 : (radFixed.Checked ? 1 : 2);
                sb.AppendLine("PositionMode=" + posMode.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("X=" + ((long)ReadNumeric(numX, 0)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Y=" + ((long)ReadNumeric(numY, 0)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("MaxClicks=" + ((long)ReadNumeric(numMax, 0)).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Hotkey=" + cboHotkey.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("TopMost=" + (chkTopMost.Checked ? "1" : "0"));
                sb.AppendLine("NoActivate=" + (chkNoActivate.Checked ? "1" : "0"));
                File.WriteAllText(Path.Combine(SettingsDirectory, "settings.ini"), sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
                // 保存失败不影响使用
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _uiTimer.Stop();
            _pickTimer.Stop();
            try { _engine.Stop(); } catch { }
            if (_hotkeyRegistered && IsHandleCreated)
            {
                UnregisterHotKey(this.Handle, HOTKEY_ID);
                _hotkeyRegistered = false;
            }
            SaveSettings();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _uiTimer.Dispose();
            _pickTimer.Dispose();
            _engine.Dispose();
            base.OnFormClosed(e);
        }
    }
}