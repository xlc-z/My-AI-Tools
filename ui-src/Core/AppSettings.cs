using System;
using System.IO;
using System.Text;

namespace MusicUnlock.Core
{
    /// <summary>简单的个人配置（%APPDATA%\MusicUnlock\settings.ini）。</summary>
    public sealed class AppSettings
    {
        public bool EmbedTags = true;
        public bool CustomOutput = false;
        public string OutputDirectory = "";
        public string KggDbPath = "";      // 空 = 自动探测 %APPDATA%\KuGou8\KGMusicV3.db
        public string EKey = "";
        public string EKeyDbPath = "";
        public OutputFormat OutputFormat = OutputFormat.Original;
        public string FfmpegPath = "";     // 空 = 自动查找 backend\bin\ffmpeg.exe、本机缓存或 PATH
        public string BackendDir = "";     // Python 解密源码目录（含 bridge.py 与 music_unlock）。空 = 自动查找 exe 同目录/上级目录的 backend
        public string PythonPath = "";     // Python 解释器 python.exe。空 = 自动查找 backend\.venv 等

        private static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicUnlock"); }
        }

        public static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "EmbedTags") s.EmbedTags = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "CustomOutput") s.CustomOutput = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (k == "OutputDirectory") s.OutputDirectory = Unescape(v);
                    else if (k == "KggDbPath") s.KggDbPath = Unescape(v);
                    else if (k == "EKey") s.EKey = Unescape(v);
                    else if (k == "EKeyDbPath") s.EKeyDbPath = Unescape(v);
                    else if (k == "OutputFormat") s.OutputFormat = OutputFormats.Parse(v);
                    else if (k == "FfmpegPath") s.FfmpegPath = Unescape(v);
                    else if (k == "BackendDir") s.BackendDir = Unescape(v);
                    else if (k == "PythonPath") s.PythonPath = Unescape(v);
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.AppendLine("[MusicUnlock]");
                sb.AppendLine("EmbedTags=" + (EmbedTags ? "1" : "0"));
                sb.AppendLine("CustomOutput=" + (CustomOutput ? "1" : "0"));
                sb.AppendLine("OutputDirectory=" + Escape(OutputDirectory));
                sb.AppendLine("KggDbPath=" + Escape(KggDbPath));
                sb.AppendLine("EKey=" + Escape(EKey));
                sb.AppendLine("EKeyDbPath=" + Escape(EKeyDbPath));
                sb.AppendLine("OutputFormat=" + OutputFormats.Parse(OutputFormat.ToString()).ToString().ToLowerInvariant());
                sb.AppendLine("FfmpegPath=" + Escape(FfmpegPath));
                sb.AppendLine("BackendDir=" + Escape(BackendDir));
                sb.AppendLine("PythonPath=" + Escape(PythonPath));
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");
        }

        private static string Unescape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\n", "\n").Replace("\\\\", "\\");
        }
    }
}
