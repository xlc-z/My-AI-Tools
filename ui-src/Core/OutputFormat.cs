using System;

namespace MusicUnlock.Core
{
    /// <summary>解密后输出格式。Original = 保持解密出的原始容器，不重编码。</summary>
    public enum OutputFormat
    {
        Original = 0,
        Flac = 1,
        Wav = 2,
        Mp3 = 3,
        M4a = 4,
        Ogg = 5,
    }

    public static class OutputFormats
    {
        public static string Tag(OutputFormat f)
        {
            switch (f)
            {
                case OutputFormat.Flac: return "FLAC";
                case OutputFormat.Wav: return "WAV";
                case OutputFormat.Mp3: return "MP3";
                case OutputFormat.M4a: return "M4A";
                case OutputFormat.Ogg: return "OGG";
                default: return "原格式";
            }
        }

        public static string Extension(OutputFormat f)
        {
            switch (f)
            {
                case OutputFormat.Flac: return "flac";
                case OutputFormat.Wav: return "wav";
                case OutputFormat.Mp3: return "mp3";
                case OutputFormat.M4a: return "m4a";
                case OutputFormat.Ogg: return "ogg";
                default: return "";
            }
        }

        public static bool IsLossy(OutputFormat f)
        {
            return f == OutputFormat.Mp3 || f == OutputFormat.M4a || f == OutputFormat.Ogg;
        }

        public static OutputFormat Parse(string s)
        {
            if (string.IsNullOrEmpty(s)) return OutputFormat.Original;
            switch (s.Trim().ToLowerInvariant())
            {
                case "flac": return OutputFormat.Flac;
                case "wav": return OutputFormat.Wav;
                case "mp3": return OutputFormat.Mp3;
                case "m4a": return OutputFormat.M4a;
                case "ogg": return OutputFormat.Ogg;
                default: return OutputFormat.Original;
            }
        }
    }
}
