using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MusicUnlock.Core;

namespace MusicUnlock.UI
{
    internal sealed class BackendEnvironment
    {
        public string BackendDir;
        public string BridgePath;
        public string PythonExe;
        public string FfmpegExe;
    }

    internal sealed class JobUpdate
    {
        public string Status;
        public int Progress;
        public string Message;
        public string OutputPath;
        public string Container;
        public string Source;
    }

    /// <summary>
    /// 纯界面侧的 Python 后端调度器：只负责找到外部 Python 解密源码、
    /// 启动 python bridge.py、传递 JSON 任务并读取进度/结果事件；不包含任何解密算法。
    /// </summary>
    internal sealed class PythonBackend
    {
        private readonly BackendEnvironment _env;
        private readonly object _procLock = new object();
        private Process _current;

        public PythonBackend(BackendEnvironment env)
        {
            _env = env;
        }

        // =====================================================================
        // 定位外部 Python 后端、解释器与 ffmpeg
        // =====================================================================
        public static BackendEnvironment Resolve(AppSettings settings, out string error)
        {
            error = null;
            string backend = FindBackendDir(settings);
            if (backend == null)
            {
                string configured = CleanPath(settings.BackendDir);
                if (configured.Length > 0)
                    error = "设置里的 Python 后端目录无效：\n" + configured +
                            "\n\n该目录必须包含 bridge.py 和 music_unlock 文件夹（外部 Python 源码）。";
                else
                    error = "找不到 Python 解密后端。\n\n请把 backend 文件夹放在 MusicUnlock.exe 同目录（或项目的上一级目录），\n也可以在“密钥设置…”里指定后端目录。";
                return null;
            }

            string python = FindPython(settings, backend, out error);
            if (python == null) return null;

            return new BackendEnvironment
            {
                BackendDir = backend,
                BridgePath = Path.Combine(backend, "bridge.py"),
                PythonExe = python,
                FfmpegExe = FindFfmpeg(settings, backend) ?? "",
            };
        }

        private static string FindBackendDir(AppSettings settings)
        {
            string configured = CleanPath(settings.BackendDir);
            if (configured.Length > 0)
                return IsValidBackend(configured) ? configured : null;

            var candidates = new List<string>();
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            candidates.Add(Path.Combine(baseDir, "backend"));
            try { candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "backend"))); } catch { }
            try { candidates.Add(Path.Combine(Environment.CurrentDirectory, "backend")); } catch { }

            foreach (string c in candidates)
                if (IsValidBackend(c)) return Path.GetFullPath(c);
            return null;
        }

        private static bool IsValidBackend(string dir)
        {
            try
            {
                return !string.IsNullOrEmpty(dir) &&
                       Directory.Exists(dir) &&
                       File.Exists(Path.Combine(dir, "bridge.py")) &&
                       Directory.Exists(Path.Combine(dir, "music_unlock"));
            }
            catch { return false; }
        }

        private static string FindPython(AppSettings settings, string backendDir, out string error)
        {
            error = null;
            string configured = CleanPath(settings.PythonPath);
            if (configured.Length > 0)
            {
                if (File.Exists(configured)) return configured;
                error = "设置里的 Python 解释器不存在：\n" + configured +
                        "\n\n请把它改成有效的 python.exe，或留空让界面自动查找 backend\\python。";
                return null;
            }

            var candidates = new List<string>();
            candidates.Add(Path.Combine(backendDir, "python", "python.exe"));
            candidates.Add(Path.Combine(backendDir, ".venv", "Scripts", "python.exe"));
            try { candidates.Add(Path.Combine(backendDir, "venv", "Scripts", "python.exe")); } catch { }
            candidates.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".venv", "Scripts", "python.exe"));
            foreach (string c in candidates)
            {
                try { if (File.Exists(c)) return Path.GetFullPath(c); } catch { }
            }

            string onPath = FindOnPath("python.exe");
            if (onPath != null) return onPath;

            error = "找不到可用的 Python 解释器。\n\n请确认 backend\\python\\python.exe 存在，\n或在“设置…”里指定 python.exe。";
            return null;
        }

        private static string FindFfmpeg(AppSettings settings, string backendDir)
        {
            string configured = CleanPath(settings.FfmpegPath);
            if (configured.Length > 0 && File.Exists(configured)) return configured;

            var candidates = new List<string>();
            candidates.Add(Path.Combine(backendDir, "bin", "ffmpeg.exe"));
            candidates.Add(Path.Combine(backendDir, "ffmpeg.exe"));
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            candidates.Add(Path.Combine(baseDir, "ffmpeg.exe"));
            candidates.Add(Path.Combine(baseDir, "tools", "ffmpeg.exe"));
            try
            {
                candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MusicUnlock", "bin", "ffmpeg.exe"));
            }
            catch { }
            foreach (string c in candidates)
            {
                try { if (File.Exists(c)) return Path.GetFullPath(c); } catch { }
            }
            return FindOnPath("ffmpeg.exe");
        }

        private static string FindOnPath(string exeName)
        {
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string raw in path.Split(';'))
                {
                    string dir = raw.Trim().Trim('"');
                    if (dir.Length == 0) continue;
                    try
                    {
                        string full = Path.Combine(dir, exeName);
                        if (File.Exists(full)) return full;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private static string CleanPath(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Trim().Trim('"');
        }

        // =====================================================================
        // 批量执行（每个文件启动一次短命 Python 进程：空闲 0 占用、取消即终止、内存不累积）
        // =====================================================================
        public bool Run(List<BatchJob> jobs, BatchOptions options, Func<bool> isCancelled,
            Action<BatchJob> onJobChanged, Action<int, int, BatchJob> onOverall, Action<string> onLog)
        {
            int total = jobs.Count;
            int done = 0;
            foreach (BatchJob job in jobs)
            {
                if (isCancelled()) break;

                job.Status = JobStatus.Running;
                job.Progress = 5;
                job.Message = "启动 Python 后端…";
                job.OutputPath = null;
                job.Container = "";
                job.Source = "";
                onJobChanged(job);

                string outDir = !string.IsNullOrEmpty(options.OutputDirectory)
                    ? options.OutputDirectory
                    : Path.GetDirectoryName(job.InputPath);
                string request = BuildRequest(job, outDir, options, _env);

                try
                {
                    RunOne(request, isCancelled, delegate(JobUpdate u)
                    {
                        ApplyUpdate(job, u);
                        if (job.Status == JobStatus.Running && onLog != null) onLog(job.Message);
                        onJobChanged(job);
                    });

                    if (job.Status == JobStatus.Running)
                    {
                        if (isCancelled())
                        {
                            job.Status = JobStatus.Cancelled;
                            job.Message = "";
                            job.Progress = 0;
                        }
                        else
                        {
                            job.Status = JobStatus.Failed;
                            job.Message = "Python 后端未返回完成事件";
                            job.Progress = 0;
                        }
                        onJobChanged(job);
                    }
                }
                catch (Exception ex)
                {
                    if (isCancelled())
                    {
                        job.Status = JobStatus.Cancelled;
                        job.Message = "";
                    }
                    else
                    {
                        job.Status = JobStatus.Failed;
                        job.Message = CleanError(ex.Message);
                    }
                    job.Progress = 0;
                    onJobChanged(job);
                }

                done++;
                if (onOverall != null) onOverall(done, total, job);
                if (isCancelled()) break;
            }

            if (isCancelled())
            {
                CleanupTempFiles(jobs, options);
                return false;
            }
            return true;
        }

        /// <summary>终止当前正在运行的 Python 后端进程树（含 ffmpeg 子进程）。</summary>
        public void Cancel()
        {
            Process p;
            lock (_procLock) { p = _current; }
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    var psi = new ProcessStartInfo("taskkill", "/PID " + p.Id + " /T /F");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    using (Process tk = Process.Start(psi))
                    {
                        if (tk != null) tk.WaitForExit(1500);
                    }
                }
            }
            catch { }
            try { if (!p.HasExited) p.Kill(); } catch { }
        }

        private void RunOne(string requestJson, Func<bool> isCancelled, Action<JobUpdate> onUpdate)
        {
            var psi = new ProcessStartInfo();
            psi.FileName = _env.PythonExe;
            psi.Arguments = QuoteArg(_env.BridgePath) + " --job";
            psi.WorkingDirectory = _env.BackendDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = new UTF8Encoding(false);
            psi.StandardErrorEncoding = new UTF8Encoding(false);
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            psi.EnvironmentVariables["PYTHONDONTWRITEBYTECODE"] = "1";

            using (var p = new Process())
            {
                p.StartInfo = psi;
                p.Start();
                lock (_procLock) { _current = p; }

                Task<string> errTask = p.StandardError.ReadToEndAsync();
                bool gotFinal = false;
                try
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(requestJson + "\n");
                    p.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                    p.StandardInput.BaseStream.Flush();
                    p.StandardInput.Close();

                    string line;
                    while ((line = p.StandardOutput.ReadLine()) != null)
                    {
                        if (line.Length == 0) continue;
                        string ev = MiniJson.GetString(line, "event");
                        if (ev != "job") continue;
                        var u = new JobUpdate();
                        u.Status = MiniJson.GetString(line, "status") ?? "";
                        u.Progress = MiniJson.GetInt(line, "progress", 0);
                        u.Message = MiniJson.GetString(line, "message") ?? "";
                        u.OutputPath = MiniJson.GetString(line, "output");
                        u.Container = MiniJson.GetString(line, "container") ?? "";
                        u.Source = MiniJson.GetString(line, "source") ?? "";
                        if (u.Status == "running" || u.Status == "done" || u.Status == "failed")
                        {
                            onUpdate(u);
                            if (u.Status == "done" || u.Status == "failed") gotFinal = true;
                        }
                    }

                    p.WaitForExit();
                    string stderr = "";
                    try { stderr = errTask.Result ?? ""; } catch { }
                    if (!gotFinal && !isCancelled())
                        throw new Exception(BuildBackendError(stderr, p.ExitCode));
                }
                finally
                {
                    lock (_procLock) { if (_current == p) _current = null; }
                    try { if (!p.HasExited) p.Kill(); } catch { }
                }
            }
        }

        private static void ApplyUpdate(BatchJob job, JobUpdate u)
        {
            if (u.Status == "running")
            {
                job.Status = JobStatus.Running;
                job.Progress = Math.Max(0, Math.Min(99, u.Progress));
                job.Message = u.Message ?? "";
            }
            else if (u.Status == "done")
            {
                job.Status = JobStatus.Done;
                job.Progress = 100;
                job.OutputPath = u.OutputPath;
                job.Container = u.Container ?? "";
                job.Source = u.Source ?? "";
                job.Message = u.Message ?? "";
            }
            else if (u.Status == "failed")
            {
                job.Status = JobStatus.Failed;
                job.Progress = 0;
                job.Message = string.IsNullOrEmpty(u.Message) ? "解密失败" : u.Message;
            }
        }

        private static string BuildRequest(BatchJob job, string outDir, BatchOptions options, BackendEnvironment env)
        {
            var sb = new StringBuilder();
            sb.Append("{\"input\":").Append(Q(job.InputPath));
            sb.Append(",\"outputDir\":").Append(Q(outDir));
            sb.Append(",\"target\":");
            string ext = OutputFormats.Extension(options.OutputFormat);
            if (ext.Length == 0) sb.Append("null"); else sb.Append(Q(ext));
            sb.Append(",\"embedCover\":").Append(options.EmbedTags ? "true" : "false");
            sb.Append(",\"force\":").Append(options.AutoRename ? "false" : "true");
            sb.Append(",\"ffmpeg\":").Append(Q(env.FfmpegExe ?? ""));
            sb.Append(",\"ekey\":").Append(Q(options.EKey ?? ""));
            sb.Append(",\"ekeyDb\":").Append(Q(options.EKeyDbPath ?? ""));
            sb.Append(",\"kggDb\":").Append(Q(options.KggDbPath ?? ""));
            sb.Append(",\"kgmKey\":\"\"}");
            return sb.ToString();
        }

        private static string Q(string s)
        {
            return "\"" + MiniJson.Escape(s ?? "") + "\"";
        }

        private static string QuoteArg(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\\\"") + "\"";
        }

        private static string CleanError(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return "未知错误";
            msg = msg.Trim();
            if (msg.Length > 800) msg = msg.Substring(0, 800) + "…";
            return msg;
        }

        private static string BuildBackendError(string stderr, int exitCode)
        {
            string s = (stderr ?? "").Replace("\r", "").Trim();
            if (s.IndexOf("ModuleNotFoundError", StringComparison.Ordinal) >= 0)
            {
                string[] lines = s.Split('\n');
                string last = lines.Length > 0 ? lines[lines.Length - 1].Trim() : "";
                return "Python 后端缺少依赖：" + last + "\n请确认使用 backend\\python\\python.exe（或 backend\\.venv\\Scripts\\python.exe），或安装 backend 的 requirements。";
            }
            if (s.Length == 0)
                return "Python 后端异常退出（退出码 " + exitCode + "）";
            if (s.Length > 600) s = s.Substring(s.Length - 600);
            return "Python 后端启动失败：" + s.Replace("\n", " | ");
        }

        private static void CleanupTempFiles(List<BatchJob> jobs, BatchOptions options)
        {
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BatchJob job in jobs)
            {
                try
                {
                    string d = !string.IsNullOrEmpty(options.OutputDirectory)
                        ? options.OutputDirectory
                        : Path.GetDirectoryName(job.InputPath);
                    if (!string.IsNullOrEmpty(d)) dirs.Add(d);
                }
                catch { }
            }
            foreach (string dir in dirs)
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string f in Directory.GetFiles(dir, ".musicunlock_*"))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }
                catch { }
            }
        }
    }
}
