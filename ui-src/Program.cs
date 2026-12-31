using System;
using System.Collections.Generic;
using System.Windows.Forms;
using MusicUnlock.UI;

namespace MusicUnlock
{
    /// <summary>
    /// MusicUnlock 桌面界面入口。
    /// 这里只启动 WinForms 控制界面：不包含任何解密算法、密钥或 ffmpeg；
    /// 实际解密由外部 Python 源码（backend\music_unlock）执行。
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                try
                {
                    MessageBox.Show("发生未处理的错误：\n" + e.Exception.Message, "音乐解密工具",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch { }
            };

            var files = new List<string>();
            foreach (string a in args)
            {
                if (string.IsNullOrEmpty(a) || a.StartsWith("--", StringComparison.Ordinal)) continue;
                files.Add(a);
            }
            Application.Run(new MainForm(files.ToArray()));
            return 0;
        }
    }
}
