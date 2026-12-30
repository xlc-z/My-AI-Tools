using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace AutoClicker
{
    public enum MouseButtonKind
    {
        Left = 0,
        Right = 1,
        Middle = 2,
        Both = 3        // 左右键同时：每个周期依次发送一次左键点击和一次右键点击
    }

    public enum StopReason
    {
        None = 0,
        UserStopped = 1,
        LimitReached = 2,
        Error = 3
    }

    public struct ClickSettings
    {
        public int IntervalMs;          // 相邻两组点击之间的间隔（毫秒）；0 = 极速模式（不等待，连续发送）
        public MouseButtonKind Button;
        public bool DoubleClick;        // 每组发送连续两次点击
        public bool FixedPosition;      // 前台模式下：true 固定坐标；false 跟随当前鼠标位置
        public int PosX;
        public int PosY;
        public int MaxClicks;           // 0 = 不限次数

        // 后台窗口模式（不移动、不占用物理鼠标，向目标窗口投递鼠标消息）
        public bool BackgroundMode;
        public IntPtr TargetHwnd;       // 目标窗口句柄（拾取时鼠标下的那个窗口）
        public int ClientX;             // 点击位置：目标窗口客户区坐标
        public int ClientY;
    }

    /// <summary>
    /// 鼠标输入抽象。
    /// Click = 一次完整单击；DoubleClickSecond = 双击序列里的第二下
    /// （前台为普通快速点击由系统识别，后台为 WM_*BUTTONDBLCLK 消息）。
    /// </summary>
    public interface IMouseInput
    {
        bool Click(MouseButtonKind button);
        bool DoubleClickSecond(MouseButtonKind button);
        void MoveTo(int x, int y);
    }

    /// <summary>Win32 SendInput 实现：注入鼠标事件并移动系统光标（前台模式）。</summary>
    public sealed class Win32MouseInput : IMouseInput
    {
        private const uint INPUT_MOUSE = 0;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetCursorPos(int X, int Y);

        private static readonly int InputSize = Marshal.SizeOf(typeof(INPUT));

        /// <summary>供测试校验结构体大小（x64 应为 40，x86 应为 28）。</summary>
        public static int NativeInputSize { get { return InputSize; } }

        private readonly INPUT[] _event = new INPUT[1];

        public Win32MouseInput()
        {
            _event[0].type = INPUT_MOUSE;
        }

        public bool Click(MouseButtonKind button)
        {
            if (button == MouseButtonKind.Both)
            {
                return ClickSingle(MouseButtonKind.Left) && ClickSingle(MouseButtonKind.Right);
            }
            return ClickSingle(button);
        }

        public bool DoubleClickSecond(MouseButtonKind button)
        {
            // 前台模式：由系统根据两次快速点击自动识别双击，第二下仍是普通按下+抬起
            return Click(button);
        }

        public void MoveTo(int x, int y)
        {
            SetCursorPos(x, y);
        }

        private bool ClickSingle(MouseButtonKind button)
        {
            return SendButton(button, true) && SendButton(button, false);
        }

        private bool SendButton(MouseButtonKind button, bool down)
        {
            uint flag;
            switch (button)
            {
                case MouseButtonKind.Right:
                    flag = down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP;
                    break;
                case MouseButtonKind.Middle:
                    flag = down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP;
                    break;
                default:
                    flag = down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP;
                    break;
            }
            _event[0].U.mi.dx = 0;
            _event[0].U.mi.dy = 0;
            _event[0].U.mi.mouseData = 0;
            _event[0].U.mi.dwFlags = flag;
            _event[0].U.mi.time = 0;
            _event[0].U.mi.dwExtraInfo = IntPtr.Zero;
            return SendInput(1, _event, InputSize) == 1;
        }
    }

    /// <summary>
    /// 后台窗口点击实现：用 PostMessage 向指定窗口客户区坐标投递鼠标消息。
    /// 不调用 SendInput、不移动系统光标、不要求目标窗口在前台，因此可以切到后台继续点击、不占用鼠标。
    /// </summary>
    public sealed class BackgroundWindowInput : IMouseInput
    {
        private const uint WM_MOUSEMOVE = 0x0200;
        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;
        private const uint WM_LBUTTONDBLCLK = 0x0203;
        private const uint WM_RBUTTONDOWN = 0x0204;
        private const uint WM_RBUTTONUP = 0x0205;
        private const uint WM_RBUTTONDBLCLK = 0x0206;
        private const uint WM_MBUTTONDOWN = 0x0207;
        private const uint WM_MBUTTONUP = 0x0208;
        private const uint WM_MBUTTONDBLCLK = 0x0209;
        private const int MK_LBUTTON = 0x0001;
        private const int MK_RBUTTON = 0x0002;
        private const int MK_MBUTTON = 0x0010;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        public static bool IsWindowAlive(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && IsWindow(hwnd);
        }

        private readonly IntPtr _hwnd;
        private readonly int _x;
        private readonly int _y;

        public IntPtr Handle { get { return _hwnd; } }
        public int ClientX { get { return _x; } }
        public int ClientY { get { return _y; } }

        public BackgroundWindowInput(IntPtr hwnd, int clientX, int clientY)
        {
            _hwnd = hwnd;
            _x = clientX;
            _y = clientY;
        }

        public bool Click(MouseButtonKind button)
        {
            if (!Post(WM_MOUSEMOVE, 0)) return false;
            if (button == MouseButtonKind.Both)
            {
                return ClickSingle(MouseButtonKind.Left) && ClickSingle(MouseButtonKind.Right);
            }
            return ClickSingle(button);
        }

        public bool DoubleClickSecond(MouseButtonKind button)
        {
            if (button == MouseButtonKind.Both)
            {
                return DoubleSingle(MouseButtonKind.Left) && DoubleSingle(MouseButtonKind.Right);
            }
            return DoubleSingle(button);
        }

        public void MoveTo(int x, int y)
        {
            // 后台模式按窗口客户区坐标定向投递消息，不移动系统光标
        }

        private bool ClickSingle(MouseButtonKind button)
        {
            uint downMsg, upMsg;
            int mk;
            GetMessages(button, out downMsg, out upMsg, out mk);
            return Post(downMsg, mk) && Post(upMsg, 0);
        }

        private bool DoubleSingle(MouseButtonKind button)
        {
            uint dblMsg, dummyDown, upMsg;
            int mk;
            GetMessages(button, out dummyDown, out upMsg, out mk);
            switch (button)
            {
                case MouseButtonKind.Right: dblMsg = WM_RBUTTONDBLCLK; break;
                case MouseButtonKind.Middle: dblMsg = WM_MBUTTONDBLCLK; break;
                default: dblMsg = WM_LBUTTONDBLCLK; break;
            }
            return Post(dblMsg, mk) && Post(upMsg, 0);
        }

        private static void GetMessages(MouseButtonKind button, out uint downMsg, out uint upMsg, out int mk)
        {
            switch (button)
            {
                case MouseButtonKind.Right:
                    downMsg = WM_RBUTTONDOWN;
                    upMsg = WM_RBUTTONUP;
                    mk = MK_RBUTTON;
                    break;
                case MouseButtonKind.Middle:
                    downMsg = WM_MBUTTONDOWN;
                    upMsg = WM_MBUTTONUP;
                    mk = MK_MBUTTON;
                    break;
                default:
                    downMsg = WM_LBUTTONDOWN;
                    upMsg = WM_LBUTTONUP;
                    mk = MK_LBUTTON;
                    break;
            }
        }

        private IntPtr MakeLParam()
        {
            long value = ((long)(_y & 0xFFFF) << 16) | (long)(uint)(_x & 0xFFFF);
            return new IntPtr(value);
        }

        private bool Post(uint msg, int wParam)
        {
            if (!IsWindow(_hwnd)) return false;
            return PostMessage(_hwnd, msg, new IntPtr(wParam), MakeLParam());
        }
    }

    /// <summary>
    /// 连点核心引擎：独立后台线程发送鼠标事件。
    /// 计时采用 Stopwatch 高精度时钟 + timeBeginPeriod(1)，前段 WaitOne 休眠、末段自旋等待，
    /// 既保证间隔精度，又能在收到停止信号时立即退出。
    /// </summary>
    public sealed class ClickEngine : IDisposable
    {
        private const int SendFailAbortMs = 700; // 连续发送失败超过该时长则中止并给出提示

        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint TimeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint TimeEndPeriod(uint uPeriod);

        private readonly object _sync = new object();
        private readonly ManualResetEvent _stopEvent = new ManualResetEvent(false);
        private readonly IMouseInput _input;

        private Thread _worker;
        private volatile bool _stopRequested;
        private volatile bool _running;
        private volatile int _stopReasonValue;
        private volatile string _lastError;
        private long _clickedCount;
        private bool _disposed;

        public ClickEngine() : this(new Win32MouseInput())
        {
        }

        public ClickEngine(IMouseInput input)
        {
            if (input == null) throw new ArgumentNullException("input");
            _input = input;
        }

        public bool IsRunning { get { return _running; } }
        public long ClickedCount { get { return Interlocked.Read(ref _clickedCount); } }
        public StopReason StopReason { get { return (StopReason)_stopReasonValue; } }
        public string LastError { get { return _lastError; } }

        public void Start(ClickSettings settings)
        {
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException("ClickEngine");
                if (_running) return;

                if (settings.IntervalMs < 0) settings.IntervalMs = 0;
                if (settings.MaxClicks < 0) settings.MaxClicks = 0;

                _stopRequested = false;
                _stopEvent.Reset();
                Interlocked.Exchange(ref _clickedCount, 0);
                _lastError = null;
                _stopReasonValue = (int)StopReason.None;
                _running = true;

                ClickSettings snapshot = settings;
                _worker = new Thread(delegate() { WorkerLoop(snapshot); });
                _worker.IsBackground = true;
                _worker.Name = "AutoClickerWorker";
                _worker.Start();
            }
        }

        public void Stop()
        {
            Thread t;
            lock (_sync)
            {
                t = _worker;
                _stopRequested = true;
                _stopEvent.Set();
            }
            if (t != null && t != Thread.CurrentThread && t.IsAlive)
            {
                t.Join(1500);
            }
        }

        private void WorkerLoop(ClickSettings s)
        {
            StopReason reason = StopReason.UserStopped;

            IMouseInput input = _input;
            if (s.BackgroundMode)
            {
                if (!BackgroundWindowInput.IsWindowAlive(s.TargetHwnd))
                {
                    _lastError = "目标窗口已关闭或不可用，请重新选择窗口";
                    _stopReasonValue = (int)StopReason.Error;
                    _running = false;
                    return;
                }
                input = new BackgroundWindowInput(s.TargetHwnd, s.ClientX, s.ClientY);
            }

            TimeBeginPeriod(1);
            try
            {
                Stopwatch sw = Stopwatch.StartNew();
                // 0ms = 极速模式：不设等待期限，每轮发送完立刻进入下一轮，速度由系统和目标窗口处理能力决定
                long intervalTicks = 0;
                if (s.IntervalMs > 0)
                {
                    intervalTicks = (long)Math.Round(s.IntervalMs * (double)Stopwatch.Frequency / 1000.0);
                    if (intervalTicks < 1) intervalTicks = 1;
                }

                int groupSize = s.DoubleClick ? 2 : 1;
                int gapMs = (s.DoubleClick && s.IntervalMs > 0) ? Math.Min(20, s.IntervalMs) : 0;
                long gapTicks = (long)Math.Round(gapMs * (double)Stopwatch.Frequency / 1000.0);

                long nextDeadline = sw.ElapsedTicks; // 首次点击立即执行
                Stopwatch failWatch = null;

                while (!_stopRequested)
                {
                    if (!WaitUntilDeadline(sw, nextDeadline)) break;

                    long groupStart = sw.ElapsedTicks;
                    nextDeadline += intervalTicks;
                    if (nextDeadline <= groupStart)
                    {
                        // 落后超过一个周期（系统繁忙等）时，丢弃错过的周期，避免突发连点
                        nextDeadline = groupStart + intervalTicks;
                    }

                    if (s.FixedPosition && !s.BackgroundMode)
                    {
                        input.MoveTo(s.PosX, s.PosY);
                    }

                    int clicksToSend = groupSize;
                    if (s.MaxClicks > 0)
                    {
                        long remaining = s.MaxClicks - Interlocked.Read(ref _clickedCount);
                        if (remaining <= 0) { reason = StopReason.LimitReached; break; }
                        if (remaining < clicksToSend) clicksToSend = (int)remaining;
                    }

                    int sentInGroup = 0;
                    bool aborted = false;
                    while (sentInGroup < clicksToSend)
                    {
                        if (_stopRequested) { aborted = true; break; }
                        if (sentInGroup > 0)
                        {
                            if (!WaitUntilDeadline(sw, groupStart + gapTicks)) { aborted = true; break; }
                        }

                        bool ok;
                        if (sentInGroup == 0)
                        {
                            ok = input.Click(s.Button);
                        }
                        else
                        {
                            ok = input.DoubleClickSecond(s.Button);
                        }

                        if (ok)
                        {
                            failWatch = null;
                            Interlocked.Increment(ref _clickedCount);
                            sentInGroup++;
                        }
                        else
                        {
                            if (failWatch == null) failWatch = Stopwatch.StartNew();
                            if (failWatch.ElapsedMilliseconds >= SendFailAbortMs)
                            {
                                _lastError = s.BackgroundMode
                                    ? "后台点击失败：目标窗口可能已关闭或不再接收消息，请重新选择窗口"
                                    : "点击发送失败：目标窗口权限更高或桌面已锁定，请以管理员身份重启后重试";
                                reason = StopReason.Error;
                                aborted = true;
                                break;
                            }
                            if (_stopEvent.WaitOne(10)) { aborted = true; break; }
                        }
                    }
                    if (aborted) break;

                    if (s.MaxClicks > 0 && Interlocked.Read(ref _clickedCount) >= s.MaxClicks)
                    {
                        reason = StopReason.LimitReached;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                _lastError = "连点线程异常：" + ex.Message;
                reason = StopReason.Error;
            }
            finally
            {
                _stopReasonValue = (int)reason;
                _running = false;
                TimeEndPeriod(1);
            }
        }

        private bool WaitUntilDeadline(Stopwatch sw, long deadlineTicks)
        {
            while (true)
            {
                if (_stopRequested) return false;
                long remaining = deadlineTicks - sw.ElapsedTicks;
                if (remaining <= 0) return true;

                double ms = remaining * 1000.0 / Stopwatch.Frequency;
                if (ms > 2.0)
                {
                    int wait = (int)(ms - 1.0);
                    if (wait > 0 && _stopEvent.WaitOne(wait)) return false;
                }
                else
                {
                    Thread.SpinWait(30);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            _stopEvent.Close();
        }
    }
}