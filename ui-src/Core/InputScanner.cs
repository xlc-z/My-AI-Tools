using System;
using System.Collections.Generic;
using System.IO;

namespace MusicUnlock.Core
{
    /// <summary>把用户在界面里选择的文件/文件夹整理成待解密文件列表。</summary>
    public static class InputScanner
    {
        /// <summary>
        /// - 文件夹：递归收集所有支持的加密音乐扩展名（按文件名排序）；
        /// - 单独指定的文件：当 allowUnknownFiles=true 时也收集（运行时再按文件头嗅探），否则按扩展名过滤；
        /// - 自动忽略程序生成的 .musicunlock_* 临时文件；结果按完整路径去重（忽略大小写）。
        /// </summary>
        public static List<string> Collect(IEnumerable<string> paths, bool allowUnknownFiles)
        {
            var result = new List<string>();
            if (paths == null) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in paths)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                try
                {
                    if (Directory.Exists(raw))
                    {
                        var sub = new List<string>();
                        foreach (string f in Directory.EnumerateFiles(raw, "*", SearchOption.AllDirectories))
                        {
                            if (IsTempFile(f)) continue;
                            if (SupportedFileTypes.IsSupportedFileName(f)) sub.Add(Path.GetFullPath(f));
                        }
                        sub.Sort(StringComparer.OrdinalIgnoreCase);
                        foreach (string f in sub)
                            if (seen.Add(f)) result.Add(f);
                    }
                    else if (File.Exists(raw))
                    {
                        if (IsTempFile(raw)) continue;
                        if (!allowUnknownFiles && !SupportedFileTypes.IsSupportedFileName(raw)) continue;
                        string full = Path.GetFullPath(raw);
                        if (seen.Add(full)) result.Add(full);
                    }
                }
                catch { }
            }
            return result;
        }

        private static bool IsTempFile(string path)
        {
            return Path.GetFileName(path).StartsWith(".musicunlock_", StringComparison.OrdinalIgnoreCase);
        }
    }
}
