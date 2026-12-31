using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using MusicUnlock.Core;

namespace MusicUnlock.UI
{
    public sealed class SettingsForm : Form
    {
        private readonly AppSettings _settings;
        private TextBox _txtKgg, _txtEkey, _txtEkeyDb, _txtFfmpeg, _txtBackend, _txtPython;
        private Button _btnOk, _btnCancel;

        public SettingsForm(AppSettings settings)
        {
            _settings = settings;
            BuildUi();
            LoadValues();
        }

        private void BuildUi()
        {
            Text = "密钥与后端设置";
            Font = Theme.UiFont(9f);
            BackColor = Color.White;
            ForeColor = Theme.Text;
            ClientSize = Theme.Sz(620, 748);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;

            int left = 20;
            int innerW = 580;

            Controls.Add(MakeSection("酷狗 KGG（v5）密钥库", left, 16));
            Controls.Add(MakeHint("解密 .kgg 时从本机酷狗数据库读取歌曲密钥。留空 = 自动探测 %APPDATA%\\KuGou8\\KGMusicV3.db。\r\n若提示“密钥库中没有这首歌的密钥”，请先在酷狗中完整播放一次该歌曲，再重试。", left, 42, innerW, 38));
            _txtKgg = MakeTextBox(left, 86, 492);
            Controls.Add(_txtKgg);
            var bKgg = Theme.MakeButton("浏览…", 80, false);
            bKgg.Location = Theme.Pt(520, 84);
            bKgg.Click += (s, e) => BrowseFile(_txtKgg, "选择酷狗密钥库 KGMusicV3.db", "酷狗数据库|KGMusicV3.db;*.db|所有文件|*.*");
            Controls.Add(bKgg);

            Controls.Add(MakeSection("QQ 音乐 EKey（手动填写，可选）", left, 132));
            Controls.Add(MakeHint("仅用于不含内嵌密钥的 STag / MusicEx 文件（.mflac / .mgg）；一般无需填写。", left, 156, innerW, 22));
            _txtEkey = MakeTextBox(left, 184, innerW);
            Controls.Add(_txtEkey);

            Controls.Add(MakeSection("QQ 音乐安卓密钥库 player_process_db（可选）", left, 224));
            Controls.Add(MakeHint("本机没有 EKey 时，用于查询 .mflac / .mgg 的歌曲密钥；留空则不启用。", left, 248, innerW, 22));
            _txtEkeyDb = MakeTextBox(left, 276, 492);
            Controls.Add(_txtEkeyDb);
            var bDb = Theme.MakeButton("浏览…", 80, false);
            bDb.Location = Theme.Pt(520, 274);
            bDb.Click += (s, e) => BrowseFile(_txtEkeyDb, "选择 player_process_db 密钥库", "SQLite 数据库|*.sqlite;*.db|所有文件|*.*");
            Controls.Add(bDb);

            Controls.Add(MakeSection("输出转换 ffmpeg（可选）", left, 318));
            Controls.Add(MakeHint("仅在把歌曲转为其它格式时使用。留空 = 自动查找 backend\\bin\\ffmpeg.exe、本机缓存或 PATH；\r\n也可指定本机已有的 ffmpeg.exe。", left, 342, innerW, 38));
            _txtFfmpeg = MakeTextBox(left, 382, 492);
            Controls.Add(_txtFfmpeg);
            var bFf = Theme.MakeButton("浏览…", 80, false);
            bFf.Location = Theme.Pt(520, 380);
            bFf.Click += (s, e) => BrowseFile(_txtFfmpeg, "选择 ffmpeg.exe", "ffmpeg|ffmpeg.exe|可执行文件|*.exe|所有文件|*.*");
            Controls.Add(bFf);

            var line = new Panel();
            line.BackColor = Theme.Border;
            line.Location = Theme.Pt(left, 424);
            line.Size = Theme.Sz(innerW, 1);
            Controls.Add(line);

            Controls.Add(MakeSection("Python 解密后端目录（外部源码，不编进 exe）", left, 436));
            Controls.Add(MakeHint("界面只负责调度；实际解密由该目录里的 bridge.py 与 music_unlock\\ Python 源码完成。\r\n留空 = 自动查找 exe 同目录或上一级目录的 backend。", left, 460, innerW, 36));
            _txtBackend = MakeTextBox(left, 502, 492);
            Controls.Add(_txtBackend);
            var bBackend = Theme.MakeButton("浏览…", 80, false);
            bBackend.Location = Theme.Pt(520, 500);
            bBackend.Click += (s, e) => BrowseFolder(_txtBackend, "选择包含 bridge.py 和 music_unlock 的后端目录");
            Controls.Add(bBackend);

            Controls.Add(MakeSection("Python 解释器（可选）", left, 542));
            Controls.Add(MakeHint("留空 = 自动查找 backend\\.venv\\Scripts\\python.exe、原项目的 .venv 或 PATH 中的 python。", left, 566, innerW, 22));
            _txtPython = MakeTextBox(left, 594, 492);
            Controls.Add(_txtPython);
            var bPython = Theme.MakeButton("浏览…", 80, false);
            bPython.Location = Theme.Pt(520, 592);
            bPython.Click += (s, e) => BrowseFile(_txtPython, "选择 Python 解释器 python.exe", "Python 解释器|python.exe;pythonw.exe|可执行文件|*.exe|所有文件|*.*");
            Controls.Add(bPython);

            Controls.Add(MakeHint("密钥只在本机读取和使用，不会上传到网络。\r\n配置文件：%APPDATA%\\MusicUnlock\\settings.ini", left, 634, innerW, 36));

            _btnOk = Theme.MakeButton("保存", 84, true);
            _btnOk.Location = Theme.Pt(516, 700);
            _btnOk.Click += (s, e) => SaveAndClose();
            _btnCancel = Theme.MakeButton("取消", 84, false);
            _btnCancel.Location = Theme.Pt(424, 700);
            _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_btnOk);
            Controls.Add(_btnCancel);

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;
        }

        private Label MakeSection(string text, int x, int y)
        {
            return new Label
            {
                Text = text,
                Font = Theme.UiFont(10f, FontStyle.Bold),
                ForeColor = Theme.Text,
                AutoSize = true,
                Location = Theme.Pt(x, y),
            };
        }

        private Label MakeHint(string text, int x, int y, int w, int h)
        {
            return new Label
            {
                Text = text,
                Font = Theme.UiFont(8.6f),
                ForeColor = Theme.Muted,
                AutoSize = false,
                Location = Theme.Pt(x, y),
                Size = Theme.Sz(w, h),
            };
        }

        private TextBox MakeTextBox(int x, int y, int w)
        {
            return new TextBox
            {
                Font = Theme.UiFont(9.5f),
                BorderStyle = BorderStyle.FixedSingle,
                Location = Theme.Pt(x, y),
                Size = Theme.Sz(w, 26),
            };
        }

        private void LoadValues()
        {
            _txtKgg.Text = _settings.KggDbPath ?? "";
            _txtEkey.Text = _settings.EKey ?? "";
            _txtEkeyDb.Text = _settings.EKeyDbPath ?? "";
            _txtFfmpeg.Text = _settings.FfmpegPath ?? "";
            _txtBackend.Text = _settings.BackendDir ?? "";
            _txtPython.Text = _settings.PythonPath ?? "";
        }

        private void BrowseFile(TextBox target, string title, string filter)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = title;
                dlg.Filter = filter;
                dlg.CheckFileExists = true;
                try
                {
                    string cur = target.Text.Trim().Trim('"');
                    if (!string.IsNullOrEmpty(cur) && File.Exists(cur))
                        dlg.InitialDirectory = Path.GetDirectoryName(cur);
                }
                catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK) target.Text = dlg.FileName;
            }
        }

        private void BrowseFolder(TextBox target, string description)
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = description;
                dlg.ShowNewFolderButton = false;
                try
                {
                    string cur = target.Text.Trim().Trim('"');
                    if (!string.IsNullOrEmpty(cur) && Directory.Exists(cur)) dlg.SelectedPath = cur;
                }
                catch { }
                if (dlg.ShowDialog(this) == DialogResult.OK) target.Text = dlg.SelectedPath;
            }
        }

        private void SaveAndClose()
        {
            string kgg = _txtKgg.Text.Trim().Trim('"');
            string ekey = _txtEkey.Text.Trim();
            string ekeyDb = _txtEkeyDb.Text.Trim().Trim('"');
            string ffmpeg = _txtFfmpeg.Text.Trim().Trim('"');
            string backend = _txtBackend.Text.Trim().Trim('"');
            string python = _txtPython.Text.Trim().Trim('"');

            if (kgg.Length > 0 && !File.Exists(kgg))
            {
                if (MessageBox.Show(this, "指定的酷狗密钥库不存在：\n" + kgg + "\n\n仍要保存吗？", "提示", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (ekeyDb.Length > 0 && !File.Exists(ekeyDb))
            {
                if (MessageBox.Show(this, "指定的 player_process_db 不存在：\n" + ekeyDb + "\n\n仍要保存吗？", "提示", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (ffmpeg.Length > 0 && !File.Exists(ffmpeg))
            {
                if (MessageBox.Show(this, "指定的 ffmpeg 不存在：\n" + ffmpeg + "\n\n仍要保存吗？", "提示", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (backend.Length > 0 && (!Directory.Exists(backend) || !File.Exists(Path.Combine(backend, "bridge.py")) || !Directory.Exists(Path.Combine(backend, "music_unlock"))))
            {
                if (MessageBox.Show(this, "指定的后端目录里没有 bridge.py 和 music_unlock：\n" + backend + "\n\n仍要保存吗？", "提示", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (python.Length > 0 && !File.Exists(python))
            {
                if (MessageBox.Show(this, "指定的 Python 解释器不存在：\n" + python + "\n\n仍要保存吗？", "提示", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            if (ekey.Length > 0)
            {
                string b64 = ekey.Replace('-', '+').Replace('_', '/');
                switch (b64.Length % 4)
                {
                    case 2: b64 += "=="; break;
                    case 3: b64 += "="; break;
                }
                try
                {
                    byte[] raw = Convert.FromBase64String(b64);
                    if (raw.Length == 0) throw new FormatException("内容为空");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "EKey 不是有效的 Base64 文本：" + ex.Message + "\n\n请检查是否复制完整。", "EKey 格式错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _txtEkey.Focus();
                    _txtEkey.SelectAll();
                    return;
                }
            }

            _settings.KggDbPath = kgg;
            _settings.EKey = ekey;
            _settings.EKeyDbPath = ekeyDb;
            _settings.FfmpegPath = ffmpeg;
            _settings.BackendDir = backend;
            _settings.PythonPath = python;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
