using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using AutoClicker;

namespace AutoClicker.Tests
{
    // =====================================================================
    // 模拟输入：用于离线测试引擎的调度 / 计数 / 停止 / 失败处理，不触碰真实桌面
    // =====================================================================
    internal sealed class InputEvent
    {
        public bool IsDown;
        public MouseButtonKind Button;
        public double Ms;
    }

    internal sealed class MoveEvent
    {
        public int X, Y;
        public double Ms;
    }

    internal sealed class FakeMouseInput : IMouseInput
    {
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        private readonly object _lock = new object();
        private readonly List<InputEvent> _events = new List<InputEvent>();
        private readonly List<MoveEvent> _moves = new List<MoveEvent>();
        public volatile bool Blocked;

        private void Record(MouseButtonKind button, bool down)
        {
            InputEvent e = new InputEvent();
            e.IsDown = down;
            e.Button = button;
            e.Ms = Clock.Elapsed.TotalMilliseconds;
            _events.Add(e);
        }

        public bool Click(MouseButtonKind button)
        {
            if (Blocked) return false;
            lock (_lock)
            {
                if (button == MouseButtonKind.Both)
                {
                    Record(MouseButtonKind.Left, true);
                    Record(MouseButtonKind.Left, false);
                    Record(MouseButtonKind.Right, true);
                    Record(MouseButtonKind.Right, false);
                }
                else
                {
                    Record(button, true);
                    Record(button, false);
                }
            }
            return true;
        }

        public bool DoubleClickSecond(MouseButtonKind button)
        {
            return Click(button);
        }

        public void MoveTo(int x, int y)
        {
            lock (_lock)
            {
                MoveEvent m = new MoveEvent();
                m.X = x;
                m.Y = y;
                m.Ms = Clock.Elapsed.TotalMilliseconds;
                _moves.Add(m);
            }
        }

        public List<InputEvent> SnapshotEvents()
        {
            lock (_lock) return new List<InputEvent>(_events);
        }

        public List<MoveEvent> SnapshotMoves()
        {
            lock (_lock) return new List<MoveEvent>(_moves);
        }
    }

    // =====================================================================
    // 真实桌面监听窗口：仅当确认它位于目标坐标最上层时，才进行真实点击注入测试
    // =====================================================================
    internal sealed class ClickRecord
    {
        public MouseButtons Button;
        public int ScreenX, ScreenY;
        public double Ms;
        public int Clicks;
    }

    internal sealed class ListenerForm : Form
    {
        public readonly List<ClickRecord> Records = new List<ClickRecord>();
        public readonly Stopwatch Clock = Stopwatch.StartNew();

        public ListenerForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(180, 140, 640, 440);
            BackColor = Color.FromArgb(248, 249, 251);
            TopMost = true;
            ShowInTaskbar = false;
            Text = "ClickListener";
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Point sp = PointToScreen(e.Location);
            lock (Records)
            {
                ClickRecord r = new ClickRecord();
                r.Button = e.Button;
                r.ScreenX = sp.X;
                r.ScreenY = sp.Y;
                r.Ms = Clock.Elapsed.TotalMilliseconds;
                r.Clicks = e.Clicks;
                Records.Add(r);
            }
            base.OnMouseDown(e);
        }

        public List<ClickRecord> Snapshot()
        {
            lock (Records) return new List<ClickRecord>(Records);
        }

        public void Clear()
        {
            lock (Records) Records.Clear();
        }
    }

    // =====================================================================
    // 后台窗口消息监听窗口：接收 PostMessage 投递的鼠标消息（不显示、不抢焦点、不碰光标）
    // =====================================================================
    internal sealed class PostedMessage
    {
        public uint Msg;
        public long WParam;
        public long LParam;
    }

    internal sealed class BackgroundListenerForm : Form
    {
        public const uint WM_MOUSEMOVE = 0x0200;
        public const uint WM_LBUTTONDOWN = 0x0201;
        public const uint WM_LBUTTONUP = 0x0202;
        public const uint WM_LBUTTONDBLCLK = 0x0203;
        public const uint WM_RBUTTONDOWN = 0x0204;
        public const uint WM_RBUTTONUP = 0x0205;
        public const uint WM_RBUTTONDBLCLK = 0x0206;
        public const uint WM_MBUTTONDOWN = 0x0207;
        public const uint WM_MBUTTONUP = 0x0208;
        public const uint WM_MBUTTONDBLCLK = 0x0209;

        private readonly object _lock = new object();
        private readonly List<PostedMessage> _messages = new List<PostedMessage>();

        public BackgroundListenerForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(20, 20, 320, 240);
            Opacity = 0.0;
            Text = "BgListener";
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg >= 0x0200 && m.Msg <= 0x0209)
            {
                PostedMessage pm = new PostedMessage();
                pm.Msg = (uint)m.Msg;
                pm.WParam = m.WParam.ToInt64();
                pm.LParam = m.LParam.ToInt64();
                lock (_lock) _messages.Add(pm);
                return; // 不交给默认窗口过程，避免任何副作用
            }
            base.WndProc(ref m);
        }

        public List<PostedMessage> SnapshotMessages()
        {
            lock (_lock) return new List<PostedMessage>(_messages);
        }

        public void ClearMessages()
        {
            lock (_lock) _messages.Clear();
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out Point p);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point p);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private static int _passed;
        private static int _failed;
        private static int _skipped;

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Console.WriteLine("连点器引擎自动化测试");
            Console.WriteLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Console.WriteLine("运行环境: " + (IntPtr.Size == 8 ? "x64" : "x86")
                + " | INPUT 结构体大小 " + Win32MouseInput.NativeInputSize + " 字节");
            Console.WriteLine(new string('=', 66));

            RunOfflineTests();
            RunBackgroundWindowTests();
            RunDesktopInjectionTests();

            Console.WriteLine();
            Console.WriteLine(new string('=', 66));
            Console.WriteLine("测试完成：通过 " + _passed + " 项，失败 " + _failed + " 项，跳过 " + _skipped + " 项");
            return _failed == 0 ? 0 : 1;
        }

        // =====================================================================
        // 第一部分：离线逻辑测试（FakeMouseInput，不触碰真实桌面）
        // =====================================================================
        private static void RunOfflineTests()
        {
            Console.WriteLine();
            Console.WriteLine("── 第一部分：引擎逻辑测试（模拟输入，不触碰真实桌面）──");

            TestStructLayout();
            TestLeftSingle100();
            TestRightSingle10();
            TestMiddleSingle20();
            TestLeftRightBoth();
            TestDoubleClick150();
            TestFast1ms();
            TestTurboZero();
            TestStopLatency();
            TestFixedPosition();
            TestFollowCursor();
            TestSendFailureAbort();
        }

        private static void TestStructLayout()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 0】Win32 INPUT 结构体布局校验");
            int expected = IntPtr.Size == 8 ? 40 : 28;
            Check("INPUT 结构体大小 = " + expected + " 字节", Win32MouseInput.NativeInputSize == expected,
                "实际 " + Win32MouseInput.NativeInputSize + " 字节");
        }

        private static void TestLeftSingle100()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 1】左键单击 · 间隔 100ms · 固定坐标 · 上限 20 次");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 100;
            s.Button = MouseButtonKind.Left;
            s.FixedPosition = true;
            s.PosX = 123;
            s.PosY = 456;
            s.MaxClicks = 20;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 6000);
            sw.Stop();

            List<InputEvent> ev = fake.SnapshotEvents();
            List<double> clicks = ClickTimes(ev);
            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("引擎计数 = 20", engine.ClickedCount == 20, "ClickedCount=" + engine.ClickedCount);
            Check("按键事件 = 40（20 组按下+抬起）且全为左键", ev.Count == 40 && IsPaired(ev, MouseButtonKind.Left), "事件数 " + ev.Count);
            Check("固定坐标定位调用 20 次且坐标正确", MovesAllAt(fake.SnapshotMoves(), 123, 456, 20), "定位调用 " + fake.SnapshotMoves().Count + " 次");
            Check("总耗时 ≈ 1.9 秒（19×100ms）", Math.Abs(sw.Elapsed.TotalMilliseconds - 1900.0) <= 80.0, sw.Elapsed.TotalMilliseconds.ToString("F0") + " ms");

            PrintTiming("点击间隔", Intervals(clicks), 100.0);
            Check("平均间隔 ≈ 100ms（±2ms）", Math.Abs(Average(Intervals(clicks)) - 100.0) <= 2.0, "平均 " + Average(Intervals(clicks)).ToString("F2") + " ms");
            Check("95% 间隔偏差 ≤ 8ms", Percentile(Deviations(Intervals(clicks), 100.0), 0.95) <= 8.0,
                "P95 偏差 " + Percentile(Deviations(Intervals(clicks), 100.0), 0.95).ToString("F2") + " ms");
            engine.Dispose();
        }

        private static void TestRightSingle10()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 2】右键单击 · 间隔 10ms · 上限 50 次");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 10;
            s.Button = MouseButtonKind.Right;
            s.FixedPosition = true;
            s.MaxClicks = 50;

            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 4000);
            List<InputEvent> ev = fake.SnapshotEvents();
            List<double> clicks = ClickTimes(ev);

            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("按键事件 = 100 且全为右键", ev.Count == 100 && IsPaired(ev, MouseButtonKind.Right), "事件数 " + ev.Count);
            PrintTiming("点击间隔", Intervals(clicks), 10.0);
            Check("平均间隔 ≈ 10ms（±2ms）", Math.Abs(Average(Intervals(clicks)) - 10.0) <= 2.0, "平均 " + Average(Intervals(clicks)).ToString("F2") + " ms");
            Check("95% 间隔偏差 ≤ 5ms", Percentile(Deviations(Intervals(clicks), 10.0), 0.95) <= 5.0,
                "P95 偏差 " + Percentile(Deviations(Intervals(clicks), 10.0), 0.95).ToString("F2") + " ms");
            engine.Dispose();
        }

        private static void TestMiddleSingle20()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 3】中键单击 · 间隔 20ms · 上限 15 次");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 20;
            s.Button = MouseButtonKind.Middle;
            s.MaxClicks = 15;

            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 3000);
            List<InputEvent> ev = fake.SnapshotEvents();
            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("按键事件 = 30 且全为中键", ev.Count == 30 && IsPaired(ev, MouseButtonKind.Middle), "事件数 " + ev.Count);
            engine.Dispose();
        }

        private static void TestLeftRightBoth()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 3.5】左右键同时 · 间隔 20ms · 上限 5 次（每次左键+右键各一次）");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 20;
            s.Button = MouseButtonKind.Both;
            s.MaxClicks = 5;

            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 2000);
            List<InputEvent> ev = fake.SnapshotEvents();
            bool patternOk = ev.Count == 20;
            if (patternOk)
            {
                for (int i = 0; i < ev.Count; i += 4)
                {
                    if (ev[i].Button != MouseButtonKind.Left || !ev[i].IsDown) patternOk = false;
                    if (ev[i + 1].Button != MouseButtonKind.Left || ev[i + 1].IsDown) patternOk = false;
                    if (ev[i + 2].Button != MouseButtonKind.Right || !ev[i + 2].IsDown) patternOk = false;
                    if (ev[i + 3].Button != MouseButtonKind.Right || ev[i + 3].IsDown) patternOk = false;
                }
            }
            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("每次循环左键+右键各一次（5 组共 20 个事件）", patternOk, "事件数 " + ev.Count);
            engine.Dispose();
        }

        private static void TestDoubleClick150()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 4】双击模式 · 间隔 150ms · 上限 6 次（3 组双击）");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 150;
            s.Button = MouseButtonKind.Left;
            s.DoubleClick = true;
            s.MaxClicks = 6;

            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 4000);
            List<InputEvent> ev = fake.SnapshotEvents();
            List<double> clicks = ClickTimes(ev);

            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("按键事件 = 12（6 次点击，按下/抬起成对）", ev.Count == 12 && IsPaired(ev, MouseButtonKind.Left), "事件数 " + ev.Count);
            if (clicks.Count == 6)
            {
                double inPair = (MsAt(clicks, 1) - MsAt(clicks, 0) + MsAt(clicks, 3) - MsAt(clicks, 2) + MsAt(clicks, 5) - MsAt(clicks, 4)) / 3.0;
                double cycle1 = MsAt(clicks, 2) - MsAt(clicks, 0);
                double cycle2 = MsAt(clicks, 4) - MsAt(clicks, 2);
                Console.WriteLine("  组内两次点击平均间隔: " + inPair.ToString("F2") + " ms");
                Console.WriteLine("  组间起始间隔: " + cycle1.ToString("F2") + " ms, " + cycle2.ToString("F2") + " ms");
                Check("组内间隔 ≈ 20ms（±10ms）", Math.Abs(inPair - 20.0) <= 10.0, inPair.ToString("F2") + " ms");
                Check("组间间隔 ≈ 150ms（±15ms）", Math.Abs(cycle1 - 150.0) <= 15.0 && Math.Abs(cycle2 - 150.0) <= 15.0,
                    cycle1.ToString("F2") + " / " + cycle2.ToString("F2") + " ms");
            }
            else
            {
                Check("点击次数 = 6", false, "实际 " + clicks.Count);
            }
            engine.Dispose();
        }

        private static void TestFast1ms()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 5】极限速度 · 间隔 1ms · 上限 100 次");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 1;
            s.MaxClicks = 100;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 5000);
            sw.Stop();
            List<double> clicks = ClickTimes(fake.SnapshotEvents());
            double cps = sw.Elapsed.TotalMilliseconds > 0 ? 100.0 / (sw.Elapsed.TotalMilliseconds / 1000.0) : 0.0;

            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("点击次数 = 100", engine.ClickedCount == 100 && clicks.Count == 100, "ClickedCount=" + engine.ClickedCount);
            Console.WriteLine("  100 次点击耗时 " + sw.Elapsed.TotalMilliseconds.ToString("F1") + " ms，实际速率约 " + cps.ToString("F0") + " 次/秒");
            engine.Dispose();
        }

        private static void TestTurboZero()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 5.5】极速模式 · 间隔 0ms · 上限 300 次（模拟输入）");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 0;
            s.MaxClicks = 300;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 5000);
            sw.Stop();
            List<InputEvent> ev = fake.SnapshotEvents();
            double cps = sw.Elapsed.TotalMilliseconds > 0 ? 300.0 / (sw.Elapsed.TotalMilliseconds / 1000.0) : 0.0;

            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("点击次数 = 300（600 个按下/抬起事件）", engine.ClickedCount == 300 && ev.Count == 600, "ClickedCount=" + engine.ClickedCount + " 事件=" + ev.Count);
            Console.WriteLine("  300 次点击耗时 " + sw.Elapsed.TotalMilliseconds.ToString("F1") + " ms，实际速率约 " + cps.ToString("F0") + " 次/秒（模拟输入）");
            engine.Dispose();

            // 负数间隔应夹紧为 0，不报错
            FakeMouseInput fake2 = new FakeMouseInput();
            ClickEngine engine2 = new ClickEngine(fake2);
            ClickSettings s2 = new ClickSettings();
            s2.IntervalMs = -10;
            s2.MaxClicks = 5;
            engine2.Start(s2);
            bool stopped2 = WaitUntil(delegate { return !engine2.IsRunning; }, 2000);
            Check("负数间隔夹紧为 0（极速）并正常完成 5 次", stopped2 && engine2.StopReason == StopReason.LimitReached && engine2.ClickedCount == 5,
                "ClickedCount=" + engine2.ClickedCount + " StopReason=" + engine2.StopReason);
            engine2.Dispose();
        }

        private static void TestStopLatency()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 6】停止响应 · 间隔 25ms · 不限次数 · 运行中调用 Stop()");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 25;
            s.FixedPosition = true;
            s.MaxClicks = 0;

            engine.Start(s);
            bool ran = WaitUntil(delegate { return engine.ClickedCount >= 8; }, 2000);
            Stopwatch sw = Stopwatch.StartNew();
            engine.Stop();
            sw.Stop();
            double latency = sw.Elapsed.TotalMilliseconds;
            long countAtStop = engine.ClickedCount;
            int eventsAtStop = fake.SnapshotEvents().Count;
            Thread.Sleep(180);
            long countLater = engine.ClickedCount;
            int eventsLater = fake.SnapshotEvents().Count;

            Check("运行中已产生 ≥8 次点击", ran, "停止时 " + countAtStop + " 次");
            Check("Stop() 响应 < 100ms", latency < 100.0, latency.ToString("F2") + " ms");
            Check("停止后不再产生点击", countLater == countAtStop && eventsLater == eventsAtStop,
                "停止时 " + countAtStop + " 次，等待后 " + countLater + " 次");
            Check("状态为已停止（用户停止）", !engine.IsRunning && engine.StopReason == StopReason.UserStopped, "StopReason=" + engine.StopReason);
            engine.Dispose();
        }

        private static void TestFixedPosition()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 7】固定坐标模式 · 每次点击前调用定位到 (321, 654)");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 15;
            s.FixedPosition = true;
            s.PosX = 321;
            s.PosY = 654;
            s.MaxClicks = 10;

            engine.Start(s);
            WaitUntil(delegate { return !engine.IsRunning; }, 2000);
            List<MoveEvent> moves = fake.SnapshotMoves();
            Check("定位调用 10 次且坐标全部正确", MovesAllAt(moves, 321, 654, 10), "定位调用 " + moves.Count + " 次");
            engine.Dispose();
        }

        private static void TestFollowCursor()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 8】跟随鼠标模式 · 不调用定位接口（由系统光标决定点击位置）");
            FakeMouseInput fake = new FakeMouseInput();
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 15;
            s.FixedPosition = false;
            s.MaxClicks = 10;

            engine.Start(s);
            WaitUntil(delegate { return !engine.IsRunning; }, 2000);
            List<MoveEvent> moves = fake.SnapshotMoves();
            Check("定位调用 0 次", moves.Count == 0, "定位调用 " + moves.Count + " 次");
            Check("点击次数 = 10", engine.ClickedCount == 10, "ClickedCount=" + engine.ClickedCount);
            engine.Dispose();
        }

        private static void TestSendFailureAbort()
        {
            Console.WriteLine();
            Console.WriteLine("【逻辑 9】发送被拒绝（模拟高权限窗口拦截）· 应在约 700ms 后中止并报错");
            FakeMouseInput fake = new FakeMouseInput();
            fake.Blocked = true;
            ClickEngine engine = new ClickEngine(fake);
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 10;
            s.MaxClicks = 0;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 4000);
            sw.Stop();

            Check("发送失败后自动停止", stopped && engine.StopReason == StopReason.Error, "StopReason=" + engine.StopReason);
            Check("失败次数为 0", engine.ClickedCount == 0, "ClickedCount=" + engine.ClickedCount);
            Check("给出可读错误提示", engine.LastError != null && engine.LastError.Contains("点击发送失败"), engine.LastError ?? "无");
            Check("中止耗时在 0.5–2.5 秒之间", sw.Elapsed.TotalMilliseconds >= 500 && sw.Elapsed.TotalMilliseconds <= 2500,
                sw.Elapsed.TotalMilliseconds.ToString("F0") + " ms");
            engine.Dispose();
        }

        // =====================================================================
        // 第一部分补充：后台窗口模式（PostMessage 投递鼠标消息，不占用鼠标）
        // =====================================================================
        private static void RunBackgroundWindowTests()
        {
            Console.WriteLine();
            Console.WriteLine("── 第一部分补充：后台窗口点击测试（PostMessage，不移动/不占用鼠标）──");

            BackgroundListenerForm form = new BackgroundListenerForm();
            form.Show();
            Application.DoEvents();

            try
            {
                BgLeftClick(form);
                BgRightAndMiddle(form);
                BgBothButtons(form);
                BgDoubleClick(form);
                BgCursorUntouched(form);
                BgInvalidHandle();
                BgClosedMidway();
                BgTurboZero(form);
                BgTargetAliveFlags(form);
            }
            finally
            {
                try { form.Close(); form.Dispose(); } catch { }
            }
        }

        private static long MakeLParam(int x, int y)
        {
            return ((long)(y & 0xFFFF) << 16) | (long)(uint)(x & 0xFFFF);
        }

        private static bool VerifyMoveDownUp(List<PostedMessage> msgs, uint downMsg, uint upMsg, long downWParam, long lparam)
        {
            if (msgs.Count != 3) return false;
            if (msgs[0].Msg != BackgroundListenerForm.WM_MOUSEMOVE || msgs[0].WParam != 0 || msgs[0].LParam != lparam) return false;
            return VerifyDownUp(msgs.GetRange(1, 2), downMsg, upMsg, downWParam, lparam);
        }

        private static bool VerifyDownUp(List<PostedMessage> msgs, uint downMsg, uint upMsg, long downWParam, long lparam)
        {
            if (msgs.Count != 2) return false;
            if (msgs[0].Msg != downMsg || msgs[0].WParam != downWParam || msgs[0].LParam != lparam) return false;
            if (msgs[1].Msg != upMsg || msgs[1].WParam != 0 || msgs[1].LParam != lparam) return false;
            return true;
        }

        private static void BgLeftClick(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 1】左键单击 · 间隔 15ms · 上限 12 次 · 窗口内坐标 (120, 80)");
            form.ClearMessages();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = form.Handle;
            s.ClientX = 120;
            s.ClientY = 80;
            s.IntervalMs = 15;
            s.Button = MouseButtonKind.Left;
            s.MaxClicks = 12;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            PumpUntil(delegate { return !engine.IsRunning; }, 4000);
            PumpUntil(delegate { return form.SnapshotMessages().Count >= 36; }, 500);
            sw.Stop();

            List<PostedMessage> msgs = form.SnapshotMessages();
            long lparam = MakeLParam(120, 80);
            bool allOk = msgs.Count == 36;
            if (allOk)
            {
                for (int i = 0; i < msgs.Count; i += 3)
                {
                    if (!VerifyMoveDownUp(msgs.GetRange(i, 3), BackgroundListenerForm.WM_LBUTTONDOWN,
                        BackgroundListenerForm.WM_LBUTTONUP, 0x0001, lparam)) { allOk = false; break; }
                }
            }
            Check("达到上限后自动停止", !engine.IsRunning && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("引擎计数 = 12", engine.ClickedCount == 12, "ClickedCount=" + engine.ClickedCount);
            Check("消息序列 = 12 × [MOUSEMOVE, LBUTTONDOWN(MK_LBUTTON), LBUTTONUP(0)]", allOk, "消息数 " + msgs.Count);
            Check("lParam 客户区坐标 = (120, 80)", msgs.Count > 0 && msgs[0].LParam == lparam, msgs.Count > 0 ? msgs[0].LParam.ToString() : "无");
            Check("后台点击总耗时 ≈ 165ms（11×15ms）", Math.Abs(sw.Elapsed.TotalMilliseconds - 165.0) <= 120.0, sw.Elapsed.TotalMilliseconds.ToString("F0") + " ms");
            engine.Dispose();
        }

        private static void BgRightAndMiddle(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 2】右键 8 次 / 中键 6 次 · 客户区坐标 (33, 44)");
            MouseButtonKind[] kinds = new MouseButtonKind[] { MouseButtonKind.Right, MouseButtonKind.Middle };
            uint[] downs = new uint[] { BackgroundListenerForm.WM_RBUTTONDOWN, BackgroundListenerForm.WM_MBUTTONDOWN };
            uint[] ups = new uint[] { BackgroundListenerForm.WM_RBUTTONUP, BackgroundListenerForm.WM_MBUTTONUP };
            long[] wparams = new long[] { 0x0002, 0x0010 };
            int[] limits = new int[] { 8, 6 };
            string[] names = new string[] { "右键", "中键" };
            long lparam = MakeLParam(33, 44);

            for (int k = 0; k < 2; k++)
            {
                form.ClearMessages();
                ClickEngine engine = new ClickEngine();
                ClickSettings s = new ClickSettings();
                s.BackgroundMode = true;
                s.TargetHwnd = form.Handle;
                s.ClientX = 33;
                s.ClientY = 44;
                s.IntervalMs = 12;
                s.Button = kinds[k];
                s.MaxClicks = limits[k];

                engine.Start(s);
                PumpUntil(delegate { return !engine.IsRunning; }, 3000);
                PumpUntil(delegate { return form.SnapshotMessages().Count >= limits[k] * 3; }, 500);
                List<PostedMessage> msgs = form.SnapshotMessages();
                bool seqOk = msgs.Count == limits[k] * 3;
                if (seqOk)
                {
                    for (int i = 0; i < msgs.Count; i += 3)
                    {
                        if (!VerifyMoveDownUp(msgs.GetRange(i, 3), downs[k], ups[k], wparams[k], lparam)) { seqOk = false; break; }
                    }
                }
                Check("后台" + names[k] + "：" + limits[k] + " 次点击且 wParam/坐标正确", engine.ClickedCount == limits[k] && seqOk,
                    "ClickedCount=" + engine.ClickedCount + "，消息数 " + msgs.Count + "，StopReason=" + engine.StopReason);
                engine.Dispose();
            }
        }

        private static void BgBothButtons(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 3】左右键同时 · 间隔 20ms · 上限 4 组 · 客户区坐标 (77, 88)");
            form.ClearMessages();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = form.Handle;
            s.ClientX = 77;
            s.ClientY = 88;
            s.IntervalMs = 20;
            s.Button = MouseButtonKind.Both;
            s.MaxClicks = 4;

            engine.Start(s);
            PumpUntil(delegate { return !engine.IsRunning; }, 3000);
            PumpUntil(delegate { return form.SnapshotMessages().Count >= 20; }, 500);
            List<PostedMessage> msgs = form.SnapshotMessages();
            long lparam = MakeLParam(77, 88);
            bool seqOk = msgs.Count == 20;
            if (seqOk)
            {
                for (int i = 0; i < msgs.Count; i += 5)
                {
                    if (msgs[i].Msg != BackgroundListenerForm.WM_MOUSEMOVE || msgs[i].LParam != lparam) { seqOk = false; break; }
                    if (!VerifyDownUp(msgs.GetRange(i + 1, 2), BackgroundListenerForm.WM_LBUTTONDOWN, BackgroundListenerForm.WM_LBUTTONUP, 0x0001, lparam)) { seqOk = false; break; }
                    if (!VerifyDownUp(msgs.GetRange(i + 3, 2), BackgroundListenerForm.WM_RBUTTONDOWN, BackgroundListenerForm.WM_RBUTTONUP, 0x0002, lparam)) { seqOk = false; break; }
                }
            }
            Check("达到上限后自动停止", !engine.IsRunning && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("4 组 × [MOVE, 左按下/抬起, 右按下/抬起] 共 20 条消息", seqOk, "消息数 " + msgs.Count);
            Check("引擎计数 = 4", engine.ClickedCount == 4, "ClickedCount=" + engine.ClickedCount);
            engine.Dispose();
        }

        private static void BgDoubleClick(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 4】双击模式 · 左键 · 间隔 100ms · 上限 4 次（2 组双击）");
            form.ClearMessages();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = form.Handle;
            s.ClientX = 5;
            s.ClientY = 6;
            s.IntervalMs = 100;
            s.Button = MouseButtonKind.Left;
            s.DoubleClick = true;
            s.MaxClicks = 4;

            engine.Start(s);
            PumpUntil(delegate { return !engine.IsRunning; }, 3000);
            PumpUntil(delegate { return form.SnapshotMessages().Count >= 10; }, 500);
            List<PostedMessage> msgs = form.SnapshotMessages();
            long lparam = MakeLParam(5, 6);
            bool seqOk = msgs.Count == 10;
            if (seqOk)
            {
                for (int i = 0; i < msgs.Count; i += 5)
                {
                    if (msgs[i].Msg != BackgroundListenerForm.WM_MOUSEMOVE || msgs[i].LParam != lparam) { seqOk = false; break; }
                    if (msgs[i + 1].Msg != BackgroundListenerForm.WM_LBUTTONDOWN || msgs[i + 1].WParam != 0x0001) { seqOk = false; break; }
                    if (msgs[i + 2].Msg != BackgroundListenerForm.WM_LBUTTONUP || msgs[i + 2].WParam != 0) { seqOk = false; break; }
                    if (msgs[i + 3].Msg != BackgroundListenerForm.WM_LBUTTONDBLCLK || msgs[i + 3].WParam != 0x0001) { seqOk = false; break; }
                    if (msgs[i + 4].Msg != BackgroundListenerForm.WM_LBUTTONUP || msgs[i + 4].WParam != 0) { seqOk = false; break; }
                }
            }
            Check("达到上限后自动停止", !engine.IsRunning && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("2 组 × [MOVE, DOWN, UP, DBLCLK, UP] 共 10 条消息", seqOk, "消息数 " + msgs.Count);
            Check("引擎计数 = 4", engine.ClickedCount == 4, "ClickedCount=" + engine.ClickedCount);
            engine.Dispose();
        }

        private static void BgCursorUntouched(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 5】不占用鼠标：后台连点 12 次前后系统光标坐标保持不变");
            form.ClearMessages();
            Point before;
            GetCursorPos(out before);
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = form.Handle;
            s.ClientX = 10;
            s.ClientY = 20;
            s.IntervalMs = 5;
            s.Button = MouseButtonKind.Left;
            s.MaxClicks = 12;

            engine.Start(s);
            PumpUntil(delegate { return !engine.IsRunning; }, 3000);
            Point after;
            GetCursorPos(out after);
            Check("点击次数 = 12", engine.ClickedCount == 12, "ClickedCount=" + engine.ClickedCount);
            Check("系统光标坐标未变化", before.X == after.X && before.Y == after.Y,
                "前(" + before.X + "," + before.Y + ") 后(" + after.X + "," + after.Y + ")");
            engine.Dispose();
        }

        private static void BgInvalidHandle()
        {
            Console.WriteLine();
            Console.WriteLine("【后台 6】目标句柄无效 · 应立即报错且不产生任何点击");
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = new IntPtr(0x7FFFFFF0);
            s.IntervalMs = 10;
            s.MaxClicks = 5;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = WaitUntil(delegate { return !engine.IsRunning; }, 2000);
            sw.Stop();
            Check("自动停止并标记错误", stopped && engine.StopReason == StopReason.Error, "StopReason=" + engine.StopReason);
            Check("点击次数 = 0", engine.ClickedCount == 0, "ClickedCount=" + engine.ClickedCount);
            Check("提示重新选择窗口", engine.LastError != null && engine.LastError.Contains("请重新选择窗口"), engine.LastError ?? "无");
            Check("立即失败（< 500ms）", sw.Elapsed.TotalMilliseconds < 500.0, sw.Elapsed.TotalMilliseconds.ToString("F0") + " ms");
            engine.Dispose();
        }

        private static void BgClosedMidway()
        {
            Console.WriteLine();
            Console.WriteLine("【后台 7】点击过程中目标窗口关闭 · 应在约 700ms 后中止并报错");
            BackgroundListenerForm form = new BackgroundListenerForm();
            form.Show();
            Application.DoEvents();

            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = form.Handle;
            s.ClientX = 15;
            s.ClientY = 25;
            s.IntervalMs = 20;
            s.Button = MouseButtonKind.Left;
            s.MaxClicks = 0;

            engine.Start(s);
            bool gotSome = PumpUntil(delegate { return form.SnapshotMessages().Count >= 3; }, 2000);
            long beforeClose = engine.ClickedCount;
            form.Close();
            form.Dispose();
            Stopwatch sw = Stopwatch.StartNew();
            bool stopped = PumpUntil(delegate { return !engine.IsRunning; }, 4000);
            sw.Stop();

            Check("关闭前已经产生后台点击", gotSome && beforeClose >= 1, "关闭前 " + beforeClose + " 次");
            Check("目标关闭后自动停止并标记错误", stopped && engine.StopReason == StopReason.Error, "StopReason=" + engine.StopReason);
            Check("给出后台点击失败提示", engine.LastError != null && engine.LastError.Contains("后台点击失败"), engine.LastError ?? "无");
            Check("中止耗时在 0.5–2.5 秒之间", sw.Elapsed.TotalMilliseconds >= 500 && sw.Elapsed.TotalMilliseconds <= 2500, sw.Elapsed.TotalMilliseconds.ToString("F0") + " ms");
            engine.Dispose();
        }

        private static void BgTurboZero(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 9】极速模式 · 间隔 0ms · 上限 150 次 · 客户区坐标 (9, 10)");
            form.ClearMessages();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.BackgroundMode = true;
            s.TargetHwnd = form.Handle;
            s.ClientX = 9;
            s.ClientY = 10;
            s.IntervalMs = 0;
            s.Button = MouseButtonKind.Left;
            s.MaxClicks = 150;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = PumpUntil(delegate { return !engine.IsRunning; }, 5000);
            PumpUntil(delegate { return form.SnapshotMessages().Count >= 450; }, 2000);
            sw.Stop();

            List<PostedMessage> msgs = form.SnapshotMessages();
            long lparam = MakeLParam(9, 10);
            bool seqOk = msgs.Count == 450;
            if (seqOk)
            {
                for (int i = 0; i < msgs.Count; i += 3)
                {
                    if (!VerifyMoveDownUp(msgs.GetRange(i, 3), BackgroundListenerForm.WM_LBUTTONDOWN,
                        BackgroundListenerForm.WM_LBUTTONUP, 0x0001, lparam)) { seqOk = false; break; }
                }
            }
            double cps = sw.Elapsed.TotalMilliseconds > 0 ? 150.0 / (sw.Elapsed.TotalMilliseconds / 1000.0) : 0.0;
            Check("达到上限后自动停止", !engine.IsRunning && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("引擎计数 = 150", engine.ClickedCount == 150, "ClickedCount=" + engine.ClickedCount);
            Check("150 × [MOUSEMOVE, LBUTTONDOWN, LBUTTONUP] 共 450 条消息完整有序", seqOk, "消息数 " + msgs.Count);
            Console.WriteLine("  150 次后台点击耗时 " + sw.Elapsed.TotalMilliseconds.ToString("F1") + " ms，实际速率约 " + cps.ToString("F0") + " 次/秒");
            engine.Dispose();
        }

        private static void BgTargetAliveFlags(BackgroundListenerForm form)
        {
            Console.WriteLine();
            Console.WriteLine("【后台 8】IsWindowAlive / BackgroundWindowInput 属性校验");
            Check("存活窗口判定为 true", BackgroundWindowInput.IsWindowAlive(form.Handle), "hwnd=0x" + form.Handle.ToInt64().ToString("X"));
            Check("空句柄判定为 false", !BackgroundWindowInput.IsWindowAlive(IntPtr.Zero), "IntPtr.Zero");
            Check("随机无效句柄判定为 false", !BackgroundWindowInput.IsWindowAlive(new IntPtr(0x7FFFFFF0)), "0x7FFFFFF0");
            BackgroundWindowInput input = new BackgroundWindowInput(form.Handle, 11, 22);
            Check("构造后句柄与客户区坐标保持正确", input.Handle == form.Handle && input.ClientX == 11 && input.ClientY == 22,
                "client=(" + input.ClientX + "," + input.ClientY + ")");
        }

        // =====================================================================
        // 第二部分：真实桌面注入测试（带安全门禁）
        // =====================================================================
        private static void RunDesktopInjectionTests()
        {
            Console.WriteLine();
            Console.WriteLine("── 第二部分：真实 SendInput 注入测试（带安全门禁）──");

            Point originalCursor;
            GetCursorPos(out originalCursor);

            ListenerForm form = new ListenerForm();
            form.Show();
            SetForegroundWindow(form.Handle);
            Application.DoEvents();
            Thread.Sleep(200);
            Application.DoEvents();

            Point targetA = form.PointToScreen(new Point(form.ClientSize.Width / 2, form.ClientSize.Height / 2));
            Point targetB = form.PointToScreen(new Point(form.ClientSize.Width / 4, form.ClientSize.Height / 4));

            IntPtr top = WindowFromPoint(targetA);
            if (top != form.Handle)
            {
                Console.WriteLine("  [跳过] 监听窗口未处于目标坐标最上层（当前被全屏程序/游戏遮挡或占用），");
                Console.WriteLine("         为避免误点其他窗口，本次不执行真实鼠标注入与光标移动。");
                Console.WriteLine("         请关闭全屏程序后重新运行 tests\\run-engine-tests.ps1 以完成真机验证。");
                CountSkip("真实 SendInput 注入测试（左键/右键/中键/双击/跟随/固定/时序）", 1);
                form.Close();
                form.Dispose();
                return;
            }

            try
            {
                RealLeftRightMiddle(form, targetA);
                RealBothButtons(form, targetA);
                RealDoubleClick(form, targetA);
                RealFollowCursor(form, targetA, targetB);
                RealFixedPinned(form, targetA, targetB);
                RealTurboZero(form, targetA);
            }
            finally
            {
                SetCursorPos(originalCursor.X, originalCursor.Y);
                form.Close();
                form.Dispose();
            }
        }

        private static void RealLeftRightMiddle(ListenerForm form, Point target)
        {
            Console.WriteLine();
            Console.WriteLine("【真机 1】真实 SendInput：左键 20 次 / 右键 12 次 / 中键 8 次（间隔 50ms，固定坐标）");
            MouseButtonKind[] kinds = new MouseButtonKind[] { MouseButtonKind.Left, MouseButtonKind.Right, MouseButtonKind.Middle };
            MouseButtons[] buttons = new MouseButtons[] { MouseButtons.Left, MouseButtons.Right, MouseButtons.Middle };
            int[] limits = new int[] { 20, 12, 8 };

            for (int k = 0; k < 3; k++)
            {
                form.Clear();
                ClickEngine engine = new ClickEngine();
                ClickSettings s = new ClickSettings();
                s.IntervalMs = 50;
                s.Button = kinds[k];
                s.FixedPosition = true;
                s.PosX = target.X;
                s.PosY = target.Y;
                s.MaxClicks = limits[k];

                engine.Start(s);
                bool stopped = PumpUntil(delegate { return !engine.IsRunning; }, 5000);
                PumpUntil(delegate { return form.Snapshot().Count >= limits[k]; }, 500);
                List<ClickRecord> recs = form.Snapshot();

                bool allBtn = true;
                bool allAt = true;
                foreach (ClickRecord r in recs)
                {
                    if (r.Button != buttons[k]) allBtn = false;
                    if (Math.Abs(r.ScreenX - target.X) > 1 || Math.Abs(r.ScreenY - target.Y) > 1) allAt = false;
                }
                string label = (k == 0 ? "左键" : (k == 1 ? "右键" : "中键"));
                Check(label + "：收到 " + limits[k] + " 次点击且按键类型一致", recs.Count == limits[k] && allBtn, "收到 " + recs.Count + " 次");
                Check(label + "：全部落在固定坐标", allAt && recs.Count > 0, "首点=(" + (recs.Count > 0 ? recs[0].ScreenX + "," + recs[0].ScreenY : "-") + ")");
                if (k == 0)
                {
                    Check("自动停止原因 = 达到上限", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
                    List<double> intervals = RecIntervals(recs);
                    PrintTiming("点击间隔", intervals, 50.0);
                    double avg = Average(intervals);
                    double p95 = Percentile(Deviations(intervals, 50.0), 0.95);
                    Check("真实点击平均间隔 ≈ 50ms（±3ms）", Math.Abs(avg - 50.0) <= 3.0, "平均 " + avg.ToString("F2") + " ms");
                    Check("真实点击 95% 间隔偏差 ≤ 10ms", p95 <= 10.0, "P95 偏差 " + p95.ToString("F2") + " ms");
                }
                engine.Dispose();
            }
        }

        private static void RealBothButtons(ListenerForm form, Point target)
        {
            Console.WriteLine();
            Console.WriteLine("【真机 1.5】真实 SendInput：左右键同时 · 间隔 50ms · 上限 6 次 · 固定坐标");
            form.Clear();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 50;
            s.Button = MouseButtonKind.Both;
            s.FixedPosition = true;
            s.PosX = target.X;
            s.PosY = target.Y;
            s.MaxClicks = 6;

            engine.Start(s);
            bool stopped = PumpUntil(delegate { return !engine.IsRunning; }, 4000);
            PumpUntil(delegate { return form.Snapshot().Count >= 12; }, 500);
            List<ClickRecord> recs = form.Snapshot();
            int left = 0, right = 0, other = 0, near = 0;
            foreach (ClickRecord r in recs)
            {
                if (r.Button == MouseButtons.Left) left++;
                else if (r.Button == MouseButtons.Right) right++;
                else other++;
                if (Math.Abs(r.ScreenX - target.X) <= 1 && Math.Abs(r.ScreenY - target.Y) <= 1) near++;
            }
            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("收到左键 6 次、右键 6 次", left == 6 && right == 6 && other == 0, "左=" + left + " 右=" + right + " 其他=" + other);
            Check("全部落在固定坐标", near == recs.Count && recs.Count > 0, "落点正确 " + near + "/" + recs.Count);
            engine.Dispose();
        }

        private static void RealDoubleClick(ListenerForm form, Point target)
        {
            Console.WriteLine();
            Console.WriteLine("【真机 2】真实 SendInput：双击模式 · 间隔 150ms · 上限 6 次");
            form.Clear();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 150;
            s.Button = MouseButtonKind.Left;
            s.DoubleClick = true;
            s.FixedPosition = true;
            s.PosX = target.X;
            s.PosY = target.Y;
            s.MaxClicks = 6;

            engine.Start(s);
            PumpUntil(delegate { return !engine.IsRunning; }, 5000);
            PumpUntil(delegate { return form.Snapshot().Count >= 6; }, 500);
            List<ClickRecord> recs = form.Snapshot();
            int recognized = 0;
            foreach (ClickRecord r in recs)
            {
                if (r.Clicks >= 2) recognized++;
            }
            Check("收到 6 次左键", recs.Count == 6, "收到 " + recs.Count + " 次");
            Check("系统识别出 3 组双击（e.Clicks >= 2）", recognized == 3, "识别到 " + recognized + " 次");
            engine.Dispose();
        }

        private static void RealFollowCursor(ListenerForm form, Point targetA, Point targetB)
        {
            Console.WriteLine();
            Console.WriteLine("【真机 3】真实 SendInput：跟随鼠标 · 间隔 40ms · 中途移动光标 A → B");
            form.Clear();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 40;
            s.Button = MouseButtonKind.Left;
            s.FixedPosition = false;
            s.MaxClicks = 0;

            SetCursorPos(targetA.X, targetA.Y);
            Application.DoEvents();
            Thread.Sleep(30);
            engine.Start(s);

            bool hitA = PumpUntil(delegate { return CountNear(form.Snapshot(), targetA, 2) >= 3; }, 2000);
            SetCursorPos(targetB.X, targetB.Y);
            bool hitB = PumpUntil(delegate { return CountNear(form.Snapshot(), targetB, 2) >= 4; }, 2000);
            engine.Stop();
            Thread.Sleep(100);
            Application.DoEvents();

            List<ClickRecord> recs = form.Snapshot();
            int countA = CountNear(recs, targetA, 2);
            int countB = CountNear(recs, targetB, 2);
            Check("A 点产生点击（≥3 次）", hitA && countA >= 3, "A=" + countA);
            Check("移动后 B 点产生点击（≥4 次）", hitB && countB >= 4, "B=" + countB);
            Check("点击全部落在光标所在位置", countA + countB == recs.Count, "A+B=" + (countA + countB) + " 总数=" + recs.Count);
            engine.Dispose();
        }

        private static void RealFixedPinned(ListenerForm form, Point targetA, Point targetB)
        {
            Console.WriteLine();
            Console.WriteLine("【真机 4】真实 SendInput：固定坐标 · 间隔 30ms · 中途移走光标，点击仍留在固定点");
            form.Clear();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 30;
            s.Button = MouseButtonKind.Left;
            s.FixedPosition = true;
            s.PosX = targetA.X;
            s.PosY = targetA.Y;
            s.MaxClicks = 0;

            engine.Start(s);
            PumpUntil(delegate { return form.Snapshot().Count >= 2; }, 2000);
            SetCursorPos(targetB.X, targetB.Y);
            PumpUntil(delegate { return form.Snapshot().Count >= 10; }, 2000);
            engine.Stop();
            Thread.Sleep(100);
            Application.DoEvents();

            List<ClickRecord> recs = form.Snapshot();
            int nearB = CountNear(recs, targetB, 2);
            bool allAt = recs.Count >= 8;
            foreach (ClickRecord r in recs)
            {
                if (Math.Abs(r.ScreenX - targetA.X) > 1 || Math.Abs(r.ScreenY - targetA.Y) > 1)
                {
                    allAt = false;
                    Console.WriteLine("    非 A 点记录: button=" + r.Button + " screen=(" + r.ScreenX + "," + r.ScreenY + ") clicks=" + r.Clicks + " t=" + r.Ms.ToString("F0") + "ms");
                }
            }
            Console.WriteLine("  A=" + targetA.X + "," + targetA.Y + " B=" + targetB.X + "," + targetB.Y);
            Check("所有点击固定在 A 点（≥8 次）", allAt, "总数=" + recs.Count);
            Check("B 点没有被点击", nearB == 0, "B=" + nearB);
            engine.Dispose();
        }

        private static void RealTurboZero(ListenerForm form, Point target)
        {
            Console.WriteLine();
            Console.WriteLine("【真机 5】极速模式 · 真实 SendInput · 间隔 0ms · 左键 100 次 · 固定坐标");
            form.Clear();
            ClickEngine engine = new ClickEngine();
            ClickSettings s = new ClickSettings();
            s.IntervalMs = 0;
            s.Button = MouseButtonKind.Left;
            s.FixedPosition = true;
            s.PosX = target.X;
            s.PosY = target.Y;
            s.MaxClicks = 100;

            Stopwatch sw = Stopwatch.StartNew();
            engine.Start(s);
            bool stopped = PumpUntil(delegate { return !engine.IsRunning; }, 3000);
            sw.Stop();
            double sendMs = sw.Elapsed.TotalMilliseconds;
            Stopwatch drain = Stopwatch.StartNew();
            PumpUntil(delegate { return form.Snapshot().Count >= 100; }, 1500);
            drain.Stop();

            List<ClickRecord> recs = form.Snapshot();
            bool allAt = recs.Count > 0;
            foreach (ClickRecord r in recs)
            {
                if (Math.Abs(r.ScreenX - target.X) > 1 || Math.Abs(r.ScreenY - target.Y) > 1) allAt = false;
            }
            double cps = sendMs > 0 ? 100.0 / (sendMs / 1000.0) : 0.0;
            Check("达到上限后自动停止", stopped && engine.StopReason == StopReason.LimitReached, "StopReason=" + engine.StopReason);
            Check("监听窗口收到 100 条点击记录且全部落在固定坐标", recs.Count == 100 && allAt, "记录 " + recs.Count + " 条，收齐耗时 " + drain.Elapsed.TotalMilliseconds.ToString("F1") + " ms");
            Console.WriteLine("  真实 SendInput 100 次点击发送耗时 " + sendMs.ToString("F1") + " ms，发送速率约 " + cps.ToString("F0") + " 次/秒");
            engine.Dispose();
        }

        // =====================================================================
        // 工具方法
        // =====================================================================
        private static bool WaitUntil(Func<bool> condition, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (condition()) return true;
                Thread.Sleep(1);
            }
            return condition();
        }

        private static bool PumpUntil(Func<bool> condition, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Application.DoEvents();
                if (condition()) return true;
                Thread.Sleep(0);
            }
            Application.DoEvents();
            return condition();
        }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine((ok ? "  [通过] " : "  [失败] ") + name + (string.IsNullOrEmpty(detail) ? "" : "  — " + detail));
        }

        private static void CountSkip(string what, int times)
        {
            _skipped += times;
            Console.WriteLine("  [跳过] " + what);
        }

        private static List<double> ClickTimes(List<InputEvent> ev)
        {
            List<double> times = new List<double>();
            for (int i = 0; i + 1 < ev.Count; i += 2)
            {
                times.Add(ev[i].Ms);
            }
            return times;
        }

        private static bool IsPaired(List<InputEvent> ev, MouseButtonKind button)
        {
            if (ev.Count % 2 != 0) return false;
            for (int i = 0; i < ev.Count; i++)
            {
                if (ev[i].Button != button) return false;
                if (i % 2 == 0 && !ev[i].IsDown) return false;
                if (i % 2 == 1 && ev[i].IsDown) return false;
            }
            return true;
        }

        private static bool MovesAllAt(List<MoveEvent> moves, int x, int y, int count)
        {
            if (moves.Count != count) return false;
            foreach (MoveEvent m in moves)
            {
                if (m.X != x || m.Y != y) return false;
            }
            return true;
        }

        private static double MsAt(List<double> list, int index)
        {
            return list[index];
        }

        private static int CountNear(List<ClickRecord> recs, Point p, int tolerance)
        {
            int n = 0;
            foreach (ClickRecord r in recs)
            {
                if (Math.Abs(r.ScreenX - p.X) <= tolerance && Math.Abs(r.ScreenY - p.Y) <= tolerance) n++;
            }
            return n;
        }

        private static List<double> Intervals(List<double> times)
        {
            List<double> list = new List<double>();
            for (int i = 1; i < times.Count; i++)
            {
                list.Add(times[i] - times[i - 1]);
            }
            return list;
        }

        private static List<double> RecIntervals(List<ClickRecord> recs)
        {
            List<double> list = new List<double>();
            for (int i = 1; i < recs.Count; i++)
            {
                list.Add(recs[i].Ms - recs[i - 1].Ms);
            }
            return list;
        }

        private static List<double> Deviations(List<double> values, double expected)
        {
            List<double> list = new List<double>();
            foreach (double v in values) list.Add(Math.Abs(v - expected));
            return list;
        }

        private static double Average(List<double> values)
        {
            if (values.Count == 0) return 0;
            double sum = 0;
            foreach (double v in values) sum += v;
            return sum / values.Count;
        }

        private static double Percentile(List<double> values, double p)
        {
            if (values.Count == 0) return 0;
            List<double> sorted = new List<double>(values);
            sorted.Sort();
            double idx = (sorted.Count - 1) * p;
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            if (lo == hi) return sorted[lo];
            return sorted[lo] + (sorted[hi] - sorted[lo]) * (idx - lo);
        }

        private static void PrintTiming(string label, List<double> intervals, double expected)
        {
            if (intervals.Count == 0)
            {
                Console.WriteLine("  " + label + ": 无数据");
                return;
            }
            List<double> sorted = new List<double>(intervals);
            sorted.Sort();
            List<double> devs = Deviations(intervals, expected);
            devs.Sort();
            Console.WriteLine("  " + label + ": 平均 " + Average(intervals).ToString("F2")
                + " ms | 最小 " + sorted[0].ToString("F2")
                + " | P50 " + Percentile(intervals, 0.50).ToString("F2")
                + " | P95 " + Percentile(intervals, 0.95).ToString("F2")
                + " | 最大 " + sorted[sorted.Count - 1].ToString("F2") + " ms");
            Console.WriteLine("  相对 " + expected.ToString("F0") + "ms 偏差: P50 " + Percentile(devs, 0.50).ToString("F2")
                + " | P95 " + Percentile(devs, 0.95).ToString("F2")
                + " | 最大 " + devs[devs.Count - 1].ToString("F2") + " ms");
        }
    }
}