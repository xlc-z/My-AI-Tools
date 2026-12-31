using System;

namespace MusicUnlock.Core
{
    /// <summary>
    /// 界面侧用于文件夹批量筛选的扩展名列表（与 Core 解码器支持的后缀保持一致）。
    /// 单独抽出来是为了：界面程序只携带轻量文件过滤逻辑，不把解码器与密钥资源打进界面 exe。
    /// </summary>
    public static class SupportedFileTypes
    {
        private static readonly string[] Suffixes =
        {
            ".ncm",
            ".tkm", ".bkcmp3", ".bkcm4a", ".bkcflac", ".bkcwav", ".bkcape", ".bkcogg", ".bkcwma",
            ".666c6163", ".6d7033", ".6f6767", ".6d3461", ".776176",
            ".mflac", ".mflac0", ".mgg", ".mgg0", ".mgg1", ".mggl", ".mmp4",
            ".qmcflac", ".qmcogg", ".qmc0", ".qmc2", ".qmc3", ".qmc4", ".qmc6", ".qmc8",
            ".kgm", ".kgma", ".vpr", ".kgg", ".kgm.flac", ".vpr.flac",
            ".kwm",
        };

        public static bool IsSupportedFileName(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string lower = path.ToLowerInvariant();
            foreach (string s in Suffixes)
                if (lower.EndsWith(s, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
