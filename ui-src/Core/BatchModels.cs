using System;

namespace MusicUnlock.Core
{
    public enum JobStatus
    {
        Pending = 0,
        Running = 1,
        Done = 2,
        Skipped = 3,
        Failed = 4,
        Cancelled = 5,
    }

    public sealed class BatchJob
    {
        public string InputPath;
        public long FileSize;
        public JobStatus Status = JobStatus.Pending;
        public string Message = "";
        public string OutputPath;
        public string Source;
        public string Container;
        public OutputFormat TargetFormat = OutputFormat.Original;
        public int Progress;

        public string FileName
        {
            get { return System.IO.Path.GetFileName(InputPath); }
        }
    }

    public sealed class BatchOptions
    {
        public string OutputDirectory;   // 空 = 与源文件同目录
        public bool EmbedTags = true;    // 写入网易云标签/封面（只改元数据，不重编码）
        public bool AutoRename = true;   // 重名自动加序号；false = 覆盖
        public OutputFormat OutputFormat = OutputFormat.Original;
        public string FfmpegPath = "";   // 空 = 自动查找外部 ffmpeg（程序目录 / PATH / 本机缓存）
        public string EKey;
        public string EKeyDbPath;
        public string KggDbPath;
    }
}
