using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace AutoClicker.Tests
{
    /// <summary>
    /// 界面冒烟测试用的可见目标窗口：置顶显示，记录收到的全部鼠标窗口消息（含 PostMessage 后台点击）。
    /// </summary>
    internal sealed class SmokeTargetForm : Form
    {
        private readonly string _logPath;
        private readonly object _lock = new object();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            TopMost = true;
            SetWindowPos(this.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            SetWindowPos(this.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013); // HWND_TOPMOST, SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE
        }

        public SmokeTargetForm(string logPath)
        {
            _logPath = logPath;
            Text = "后台点击测试目标";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(255, 249, 235);
            TopMost = true;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg >= 0x0200 && m.Msg <= 0x0209)
            {
                long lp = m.LParam.ToInt64();
                int x = (short)(lp & 0xFFFF);
                int y = (short)((lp >> 16) & 0xFFFF);
                int fg = (GetForegroundWindow() == this.Handle) ? 1 : 0;
                string line = string.Format("{0} 0x{1:X4} wp=0x{2:X} x={3} y={4} fg={5}\n",
                    DateTime.Now.ToString("HH:mm:ss.fff"), m.Msg, m.WParam.ToInt64(), x, y, fg);
                lock (_lock)
                {
                    File.AppendAllText(_logPath, line, new UTF8Encoding(false));
                }
                return; // 不交给默认窗口过程，避免任何副作用
            }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Font f = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(140, 90, 25)))
            {
                e.Graphics.DrawString("后台点击测试目标窗口\r\n（锁定时鼠标指向本窗口任意位置）", f, b, 24, 24);
            }
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);

        [STAThread]
        private static void Main(string[] args)
        {
            // 与连点器保持同样的 DPI 感知（每显示器 v2），确保客户区坐标是真实物理像素
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }

            int x = 1700, y = 150, w = 520, h = 360;
            string log = "target-events.log";
            for (int i = 0; i + 1 < args.Length; i += 2)
            {
                if (args[i] == "--x") int.TryParse(args[i + 1], out x);
                else if (args[i] == "--y") int.TryParse(args[i + 1], out y);
                else if (args[i] == "--w") int.TryParse(args[i + 1], out w);
                else if (args[i] == "--h") int.TryParse(args[i + 1], out h);
                else if (args[i] == "--log") log = args[i + 1];
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SmokeTargetForm form = new SmokeTargetForm(log);
            form.Location = new Point(x, y);
            form.ClientSize = new Size(w, h);
            Application.Run(form);
        }
    }
}