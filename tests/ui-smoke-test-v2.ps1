$ErrorActionPreference = "Stop"
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $testsDir
$exe = Join-Path $root "AutoClicker-v2.exe"
$targetSrc = Join-Path $testsDir "SmokeTarget.cs"
$targetExe = Join-Path $testsDir "SmokeTarget.exe"
$targetLog = Join-Path $testsDir "target-events.log"
$log = Join-Path $testsDir "ui-smoke-test-v2.log"
$shot = Join-Path $root "ui-screenshot.png"
$ini = Join-Path $env:APPDATA "AutoClicker\settings.ini"
$backup = Join-Path $testsDir "settings-backup.ini"
$hotkeyIndex = 8
$hotkeyVk = 0x78
$hotkeyName = "F9"

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$src = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class UiSmokeV2Native {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
  [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
  [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
  [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
  [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  public static bool GetCheck(IntPtr h) { return SendMessage(h, 0x00F0, IntPtr.Zero, IntPtr.Zero).ToInt64() != 0; }
  public static POINT CenterOf(IntPtr h) {
    RECT r; GetWindowRect(h, out r);
    POINT p = new POINT(); p.X = (r.Left + r.Right) / 2; p.Y = (r.Top + r.Bottom) / 2; return p;
  }
  public static void RealClick(IntPtr h) {
    POINT p = CenterOf(h);
    SetCursorPos(p.X, p.Y);
    System.Threading.Thread.Sleep(60);
    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
    System.Threading.Thread.Sleep(30);
    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
  }
  public static void MakeDpiAware() {
    try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
    try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }
  }
  public static IntPtr RootAt(int x, int y) { return GetAncestor(WindowFromPoint(new POINT(x, y)), 2); }
  public static IntPtr WindowAt(int x, int y) { return WindowFromPoint(new POINT(x, y)); }
  public static void KeepOnTop(IntPtr h) { ShowWindow(h, 9); SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x43); }
  public static void PlaceTopMost(IntPtr h, int x, int y) { ShowWindow(h, 9); SetWindowPos(h, new IntPtr(-1), x, y, 0, 0, 0x51); }
  public static bool IsTopMost(IntPtr h) { return (GetWindowLongPtr(h, -20).ToInt64() & 0x8) != 0; }
  public static bool IsHotkeyFree(uint vk) {
    bool ok = RegisterHotKey(IntPtr.Zero, 0x7777, 0, vk);
    if (ok) UnregisterHotKey(IntPtr.Zero, 0x7777);
    return ok;
  }
  public static string TextOf(IntPtr h) { StringBuilder sb = new StringBuilder(512); GetWindowText(h, sb, sb.Capacity); return sb.ToString(); }
  public static List<IntPtr> Children(IntPtr parent) {
    List<IntPtr> list = new List<IntPtr>();
    EnumChildWindows(parent, delegate(IntPtr h, IntPtr lp) { list.Add(h); return true; }, IntPtr.Zero);
    return list;
  }
  public static IntPtr FindChildExact(IntPtr parent, string text) {
    foreach (IntPtr h in Children(parent)) { if (TextOf(h) == text) return h; }
    return IntPtr.Zero;
  }
  public static IntPtr FindChildContains(IntPtr parent, string sub) {
    foreach (IntPtr h in Children(parent)) { if (TextOf(h).IndexOf(sub, StringComparison.Ordinal) >= 0) return h; }
    return IntPtr.Zero;
  }
  public static List<string> AllTexts(IntPtr parent) {
    List<string> list = new List<string>();
    foreach (IntPtr h in Children(parent)) { string t = TextOf(h); if (!string.IsNullOrEmpty(t)) list.Add(t); }
    return list;
  }
  public static void ClickButton(IntPtr h) { PostMessage(h, 0x00F5, IntPtr.Zero, IntPtr.Zero); }
  public static void UnlockForeground() { keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero); }
}
'@
Add-Type -TypeDefinition $src
[UiSmokeV2Native]::MakeDpiAware()

$lines = New-Object System.Collections.Generic.List[string]
$script:failed = 0
$script:skipped = 0

function Report([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { $tag = "[通过]" } else { $tag = "[失败]"; $script:failed++ }
    $line = "  $tag $name" + $(if ($detail) { "  — $detail" } else { "" })
    Write-Output $line
    $lines.Add($line)
}

function ReportSkip([string]$name, [string]$detail) {
    $script:skipped++
    $line = "  [跳过] $name" + $(if ($detail) { "  — $detail" } else { "" })
    Write-Output $line
    $lines.Add($line)
}

function Save-WindowScreenshot([IntPtr]$hwnd, [string]$path) {
    $r = New-Object UiSmokeV2Native+RECT
    $hr = [UiSmokeV2Native]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, 16)
    if ($hr -ne 0) { [UiSmokeV2Native]::GetWindowRect($hwnd, [ref]$r) | Out-Null }
    $w = $r.Right - $r.Left
    $h = $r.Bottom - $r.Top
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return @($r.Left, $r.Top, $w, $h, $r.Right, $r.Bottom)
}

function Send-RealHotkey {
    $scan = [byte][UiSmokeV2Native]::MapVirtualKey($hotkeyVk, 0)
    [UiSmokeV2Native]::keybd_event([byte]$hotkeyVk, $scan, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 35
    [UiSmokeV2Native]::keybd_event([byte]$hotkeyVk, $scan, 2, [UIntPtr]::Zero)
}

function Send-HotkeyMessage([IntPtr]$hwnd) {
    $lp = [IntPtr]($hotkeyVk -shl 16)
    [UiSmokeV2Native]::PostMessage($hwnd, 0x0312, [IntPtr]0x4C4C, $lp) | Out-Null
}

function Wait-WindowTitle([System.Diagnostics.Process]$proc, [string]$title, [int]$timeoutSec) {
    $deadline = (Get-Date).AddSeconds($timeoutSec)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 120
        $proc.Refresh()
        if ($proc.HasExited) { break }
        if ($proc.MainWindowHandle -ne 0 -and $proc.MainWindowTitle -eq $title) { return $true }
    }
    $proc.Refresh()
    return (-not $proc.HasExited) -and ($proc.MainWindowHandle -ne 0) -and ($proc.MainWindowTitle -eq $title)
}

Write-Output "连点器 v2 界面冒烟测试（后台窗口锁定 · 热键启停 · 截图 · 退出）"
Write-Output "时间: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Write-Output ("=" * 66)

$orig = [System.Windows.Forms.Cursor]::Position
$p = $null
$tp = $null
$iniBackedUp = $false
try {
    # 0. 编译目标窗口小程序
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/out:$targetExe" "/win32manifest:$(Join-Path $root 'src\app.manifest')" /r:System.Windows.Forms.dll /r:System.Drawing.dll $targetSrc
    if ($LASTEXITCODE -ne 0) { throw "SmokeTarget 编译失败" }

    # 1. 备份并写入测试设置（使用未被旧实例占用的 F9）
    if (Test-Path -LiteralPath $ini) {
        Copy-Item -LiteralPath $ini -Destination $backup -Force
        $iniBackedUp = $true
    }
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $ini) | Out-Null
    $iniText = @(
        "Interval=40",
        "Button=0",
        "Type=0",
        "FollowMouse=1",
        "PositionMode=0",
        "X=0",
        "Y=0",
        "MaxClicks=0",
        "Hotkey=$hotkeyIndex",
        "TopMost=0",
        "NoActivate=1"
    ) -join "`r`n"
    Set-Content -LiteralPath $ini -Value $iniText -Encoding UTF8

    # 2. 启动可见的目标窗口
    if (Test-Path -LiteralPath $targetLog) { Remove-Item -LiteralPath $targetLog -Force }
    $tp = Start-Process -FilePath $targetExe -WorkingDirectory $testsDir -ArgumentList @("--x", "1700", "--y", "150", "--w", "520", "--h", "360", "--log", "target-events.log") -PassThru
    $targetReady = Wait-WindowTitle $tp "后台点击测试目标" 10
    Report "测试目标窗口已启动（显示在屏幕右侧）" $targetReady "PID=$($tp.Id) 标题=$($tp.MainWindowTitle)"
    if (-not $targetReady) { throw "测试目标窗口未启动" }
    $targetHwnd = $tp.MainWindowHandle
    Start-Sleep -Milliseconds 200
    # 以当前系统光标位置作为固定命中点（不强行移动光标，避免受前台程序鼠标捕获影响）
    $cursorNow = New-Object UiSmokeV2Native+POINT(0, 0)
    [UiSmokeV2Native]::GetCursorPos([ref]$cursorNow) | Out-Null
    $fixedPtX = $cursorNow.X
    $fixedPtY = $cursorNow.Y
    Write-Output "  当前系统光标位置（固定命中点）=($fixedPtX,$fixedPtY)"

    # 把目标窗口摆放到：其客户区 (150, 80) 正好位于当前光标处
    $wr = New-Object UiSmokeV2Native+RECT
    [UiSmokeV2Native]::GetWindowRect($targetHwnd, [ref]$wr) | Out-Null
    $c0 = New-Object UiSmokeV2Native+POINT(0, 0)
    [UiSmokeV2Native]::ClientToScreen($targetHwnd, [ref]$c0) | Out-Null
    $offX = $c0.X - $wr.Left
    $offY = $c0.Y - $wr.Top
    $expectClientX = 150
    $expectClientY = 80
    $tLeft = $fixedPtX - $expectClientX - $offX
    $tTop = $fixedPtY - $expectClientY - $offY
    [UiSmokeV2Native]::PlaceTopMost($targetHwnd, $tLeft, $tTop) | Out-Null
    [UiSmokeV2Native]::UnlockForeground()
    [UiSmokeV2Native]::SetForegroundWindow($targetHwnd) | Out-Null
    Start-Sleep -Milliseconds 350
    $targetRect = New-Object UiSmokeV2Native+RECT
    [UiSmokeV2Native]::GetWindowRect($targetHwnd, [ref]$targetRect) | Out-Null
    $cpt = New-Object UiSmokeV2Native+POINT($expectClientX, $expectClientY)
    [UiSmokeV2Native]::ClientToScreen($targetHwnd, [ref]$cpt) | Out-Null
    $rootAtTarget = [UiSmokeV2Native]::RootAt($fixedPtX, $fixedPtY)
    $aligned = ($rootAtTarget -eq $targetHwnd) -and ($cpt.X -eq $fixedPtX) -and ($cpt.Y -eq $fixedPtY)
    Report "目标窗口已对准当前光标：客户区 ($expectClientX,$expectClientY) 可被命中" $aligned "窗口=($($targetRect.Left),$($targetRect.Top))-($($targetRect.Right),$($targetRect.Bottom)) 屏幕点=($($cpt.X),$($cpt.Y)) 命中=0x$($rootAtTarget.ToInt64().ToString('X'))"

    # 3. 启动待测连点器
    $p = Start-Process -FilePath $exe -PassThru
    $started = Wait-WindowTitle $p "连点器" 10
    Report "AutoClicker-v2 启动并显示主窗口（标题：连点器）" $started "PID=$($p.Id) 标题=$($p.MainWindowTitle)"
    if (-not $started) { throw "主窗口未启动" }
    $hwnd = $p.MainWindowHandle

    $dpi = [UiSmokeV2Native]::GetDpiForWindow($hwnd)
    Write-Output "  窗口 DPI = $dpi（缩放 $([math]::Round($dpi / 96 * 100))%）"

    # 为连点器选择放置位置：不遮挡固定命中点、不与目标窗口重叠（150% DPI 下窗口约 660x1021）
    $cands = @(@(40, 40), @(1000, 40), @(40, 560), @(1000, 560))
    $placeX = 40
    $placeY = 40
    foreach ($cand in $cands) {
        $cx = $cand[0]
        $cy = $cand[1]
        $coversPoint = ($fixedPtX -ge ($cx - 25)) -and ($fixedPtX -le ($cx + 685)) -and ($fixedPtY -ge ($cy - 25)) -and ($fixedPtY -le ($cy + 1046))
        $overlap = -not ((($cx + 685) -lt $targetRect.Left) -or (($cx - 25) -gt $targetRect.Right) -or (($cy + 1046) -lt $targetRect.Top) -or (($cy - 25) -gt $targetRect.Bottom))
        if ((-not $coversPoint) -and (-not $overlap)) { $placeX = $cx; $placeY = $cy; break }
    }
    Write-Output "  连点器窗口放置位置 = ($placeX,$placeY)"

    [UiSmokeV2Native]::UnlockForeground()
    [UiSmokeV2Native]::PlaceTopMost($hwnd, $placeX, $placeY) | Out-Null
    [UiSmokeV2Native]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 350

    $r = New-Object UiSmokeV2Native+RECT
    [UiSmokeV2Native]::GetWindowRect($hwnd, [ref]$r) | Out-Null
    Write-Output "  主窗口矩形 = ($($r.Left),$($r.Top)) - ($($r.Right),$($r.Bottom))，尺寸 $($r.Right - $r.Left)x$($r.Bottom - $r.Top)"
    $hitAfterLayout = [UiSmokeV2Native]::RootAt($fixedPtX, $fixedPtY)
    Report "连点器窗口就位后，当前光标下仍是目标窗口（不会被连点器自身挡住）" ($hitAfterLayout -eq $targetHwnd) "命中=0x$($hitAfterLayout.ToInt64().ToString('X'))"

    $hotkeyFree = [UiSmokeV2Native]::IsHotkeyFree($hotkeyVk)
    Report "热键 $hotkeyName 已被连点器注册占用" (-not $hotkeyFree) "IsHotkeyFree=$hotkeyFree"

    # 4. 控件存在性检查
    $radBg = [UiSmokeV2Native]::FindChildExact($hwnd, "后台窗口点击（不占用鼠标，可切后台）")
    $btnLock = [UiSmokeV2Native]::FindChildExact($hwnd, "选择窗口 (3秒)")
    $btnStart = [UiSmokeV2Native]::FindChildExact($hwnd, "开始连点 ($hotkeyName)")
    $btnPick = [UiSmokeV2Native]::FindChildExact($hwnd, "拾取位置")
    $radFixed = [UiSmokeV2Native]::FindChildExact($hwnd, "固定坐标")
    Report "界面包含 后台窗口点击 单选、选择窗口按钮、开始按钮" (($radBg -ne [IntPtr]::Zero) -and ($btnLock -ne [IntPtr]::Zero) -and ($btnStart -ne [IntPtr]::Zero) -and ($radFixed -ne [IntPtr]::Zero)) "radio=0x$($radBg.ToInt64().ToString('X')) lock=0x$($btnLock.ToInt64().ToString('X')) start=0x$($btnStart.ToInt64().ToString('X'))"
    if ($radBg -eq [IntPtr]::Zero -or $btnLock -eq [IntPtr]::Zero -or $btnStart -eq [IntPtr]::Zero) { throw "未找到关键控件" }
    Report "初始为跟随鼠标模式：选择窗口与拾取位置按钮均禁用" ((-not [UiSmokeV2Native]::IsWindowEnabled($btnLock)) -and (-not [UiSmokeV2Native]::IsWindowEnabled($btnPick))) "lockEnabled=$([UiSmokeV2Native]::IsWindowEnabled($btnLock)) pickEnabled=$([UiSmokeV2Native]::IsWindowEnabled($btnPick))"

    # 4.5 全屏保护：向主窗口投递 WM_MOUSEACTIVATE（客户区点击），应返回 MA_NOACTIVATE(3) 而不激活窗口
    $chkNoAct = [UiSmokeV2Native]::FindChildContains($hwnd, "不抢焦点")
    Report "界面包含 全屏保护 选项（点击不抢焦点）" ($chkNoAct -ne [IntPtr]::Zero) "hwnd=0x$($chkNoAct.ToInt64().ToString('X'))"
    $mouseActClient = [IntPtr]((0x0201 -shl 16) -bor 1)
    $actOn = [UiSmokeV2Native]::SendMessage($hwnd, 0x0021, [IntPtr]0, $mouseActClient).ToInt64()
    Report "全屏保护默认开启：客户区点击的 WM_MOUSEACTIVATE 返回 MA_NOACTIVATE(3)" ($actOn -eq 3) "返回值=$actOn"

    [UiSmokeV2Native]::ClickButton($chkNoAct)
    Start-Sleep -Milliseconds 200
    $actOff = [UiSmokeV2Native]::SendMessage($hwnd, 0x0021, [IntPtr]0, $mouseActClient).ToInt64()
    [UiSmokeV2Native]::ClickButton($chkNoAct)
    Start-Sleep -Milliseconds 200
    $actOnAgain = [UiSmokeV2Native]::SendMessage($hwnd, 0x0021, [IntPtr]0, $mouseActClient).ToInt64()
    Report "取消勾选全屏保护后不再拦截激活，重新勾选后恢复保护" (($actOff -ne 3) -and ($actOnAgain -eq 3)) "取消勾选时返回值=$actOff 重新勾选后=$actOnAgain"

    if ($radFixed -ne [IntPtr]::Zero) {
        [UiSmokeV2Native]::ClickButton($radFixed)
        Start-Sleep -Milliseconds 200
        Report "选择固定坐标后：拾取位置按钮启用、选择窗口按钮禁用" ([UiSmokeV2Native]::IsWindowEnabled($btnPick) -and (-not [UiSmokeV2Native]::IsWindowEnabled($btnLock))) "pickEnabled=$([UiSmokeV2Native]::IsWindowEnabled($btnPick)) lockEnabled=$([UiSmokeV2Native]::IsWindowEnabled($btnLock))"
    }

    # 5. 切换后台模式，未锁定窗口直接点开始应给出提示且不启动
    [UiSmokeV2Native]::ClickButton($radBg)
    Start-Sleep -Milliseconds 200
    Report "选择后台窗口模式后：选择窗口按钮启用、拾取位置按钮禁用" ([UiSmokeV2Native]::IsWindowEnabled($btnLock) -and (-not [UiSmokeV2Native]::IsWindowEnabled($btnPick))) "lockEnabled=$([UiSmokeV2Native]::IsWindowEnabled($btnLock)) pickEnabled=$([UiSmokeV2Native]::IsWindowEnabled($btnPick))"

    [UiSmokeV2Native]::ClickButton($btnStart)
    Start-Sleep -Milliseconds 350
    $titleNow = [UiSmokeV2Native]::TextOf($hwnd)
    $warnHandle = [UiSmokeV2Native]::FindChildContains($hwnd, "请先点")
    $warnText = if ($warnHandle -ne [IntPtr]::Zero) { [UiSmokeV2Native]::TextOf($warnHandle) } else { "" }
    Report "未锁定窗口时点开始会被拦截并提示先选择窗口" (($titleNow -eq "连点器") -and ($warnHandle -ne [IntPtr]::Zero)) "标题=$titleNow 提示=$warnText"

    # 6. 开始 3 秒锁定倒计时（当前光标固定停在目标窗口客户区 (150,80) 上）
    [UiSmokeV2Native]::ClickButton($btnLock)
    Start-Sleep -Milliseconds 300
    $countHandle = [UiSmokeV2Native]::FindChildContains($hwnd, "秒后锁定")
    $countText = if ($countHandle -ne [IntPtr]::Zero) { [UiSmokeV2Native]::TextOf($countHandle) } else { "" }
    Report "点选择窗口后进入 3 秒倒计时" ($countHandle -ne [IntPtr]::Zero) "按钮文字=$countText"

    $hitDuringPick = [UiSmokeV2Native]::WindowAt($fixedPtX, $fixedPtY)
    Write-Output "  倒计时中：光标=($fixedPtX,$fixedPtY) 命中窗口=0x$($hitDuringPick.ToInt64().ToString('X')) 目标窗口=0x$($targetHwnd.ToInt64().ToString('X'))"
    Start-Sleep -Milliseconds 3500

    $lockedHandle = [UiSmokeV2Native]::FindChildContains($hwnd, "已锁定：")
    $lockedText = if ($lockedHandle -ne [IntPtr]::Zero) { [UiSmokeV2Native]::TextOf($lockedHandle) } else { "" }
    $lockedFlat = $lockedText -replace "`r`n", " | "
    $relockHandle = [UiSmokeV2Native]::FindChildExact($hwnd, "重新选择 (3秒)")
    $lockedOk = ($lockedHandle -ne [IntPtr]::Zero) -and ($lockedText -match "后台点击测试目标") -and ($lockedText -match "\($expectClientX, $expectClientY\)") -and ($relockHandle -ne [IntPtr]::Zero)
    Report "3 秒后成功锁定窗口并记录客户区坐标 ($expectClientX,$expectClientY)" $lockedOk "目标标签=$lockedFlat"

    # 7. 激活连点器主窗口，使目标窗口处于后台（光标保持在原处不动）
    $safePos = New-Object UiSmokeV2Native+POINT(0, 0)
    [UiSmokeV2Native]::GetCursorPos([ref]$safePos) | Out-Null
    [UiSmokeV2Native]::UnlockForeground()
    [UiSmokeV2Native]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 250

    # 8. 清空目标窗口日志并热键启动
    Set-Content -LiteralPath $targetLog -Value "" -NoNewline -Encoding UTF8
    $usedMessage = $false
    Send-RealHotkey
    Start-Sleep -Milliseconds 450
    $titleNow = [UiSmokeV2Native]::TextOf($hwnd)
    if ($titleNow -eq "连点器 - 运行中") {
        Report "按真实 $hotkeyName 触发热键开始后台连点" $true "标题=$titleNow"
    } else {
        ReportSkip "真实模拟按键 $hotkeyName 触发后台热键" "前台窗口拦截了模拟键盘输入（当前标题=$titleNow），改用 WM_HOTKEY 消息验证"
        $usedMessage = $true
        Send-HotkeyMessage $hwnd
        Start-Sleep -Milliseconds 450
        $titleNow = [UiSmokeV2Native]::TextOf($hwnd)
        Report "WM_HOTKEY 热键消息触发开始后台连点" ($titleNow -eq "连点器 - 运行中") "标题=$titleNow"
    }

    Start-Sleep -Milliseconds 650
    $runningHandle = [UiSmokeV2Native]::FindChildContains($hwnd, "后台点击中")
    $runningText = if ($runningHandle -ne [IntPtr]::Zero) { [UiSmokeV2Native]::TextOf($runningHandle) } else { "" }
    Report "运行中状态栏显示 后台点击中 与点击计数" (($runningHandle -ne [IntPtr]::Zero) -and ($runningText -match "已点击\s+\d+\s+次")) "状态=$runningText"

    # 截图（运行中：后台窗口模式 + 已锁定目标 + 停止按钮）
    [UiSmokeV2Native]::KeepOnTop($hwnd) | Out-Null
    Start-Sleep -Milliseconds 120
    $bounds = Save-WindowScreenshot $hwnd $shot
    Report "已保存运行状态截图" (Test-Path -LiteralPath $shot) "$shot ($($bounds[2])x$($bounds[3]))"

    Start-Sleep -Milliseconds 250
    $fg = [UiSmokeV2Native]::GetForegroundWindow()
    $fgIsTarget = ($fg -eq $targetHwnd)
    Report "后台点击期间目标窗口不是前台窗口" (-not $fgIsTarget) "前台句柄=0x$($fg.ToInt64().ToString('X'))"

    # 9. 停止连点
    if ($usedMessage) { Send-HotkeyMessage $hwnd } else { Send-RealHotkey }
    Start-Sleep -Milliseconds 450
    $titleNow = [UiSmokeV2Native]::TextOf($hwnd)
    $stopName = if ($usedMessage) { "WM_HOTKEY 再次触发停止后台连点" } else { "再次按真实 $hotkeyName 停止后台连点" }
    Report "$stopName，窗口标题恢复为 连点器" ($titleNow -eq "连点器") "标题=$titleNow"

    $stoppedHandle = [UiSmokeV2Native]::FindChildContains($hwnd, "已停止")
    $stoppedText = if ($stoppedHandle -ne [IntPtr]::Zero) { [UiSmokeV2Native]::TextOf($stoppedHandle) } else { "" }
    Report "停止后状态栏显示 已停止 与点击次数" ($stoppedHandle -ne [IntPtr]::Zero) "状态=$stoppedText"

    # 10. 校验目标窗口收到的后台消息
    $tlines = @(Get-Content -LiteralPath $targetLog -ErrorAction SilentlyContinue | Where-Object { $_ -match "0x02" })
    $downLeft = @($tlines | Where-Object { $_ -match "0x0201 wp=0x1 x=$expectClientX y=$expectClientY fg=0" }).Count
    $upLeft = @($tlines | Where-Object { $_ -match "0x0202 wp=0x0 x=$expectClientX y=$expectClientY fg=0" }).Count
    $moves = @($tlines | Where-Object { $_ -match "0x0200 wp=0x0 x=$expectClientX y=$expectClientY fg=0" }).Count
    $bad = @($tlines | Where-Object { $_ -notmatch "x=$expectClientX y=$expectClientY fg=0" }).Count
    Report "目标窗口收到后台左键点击（>=6 次且按下/抬起成对）" (($downLeft -ge 6) -and ($downLeft -eq $upLeft)) "按下=$downLeft 抬起=$upLeft 移动=$moves 总消息=$($tlines.Count)"
    Report "后台消息全部命中客户区 ($expectClientX,$expectClientY) 且目标窗口始终非前台" (($tlines.Count -gt 0) -and ($bad -eq 0)) "异常消息=$bad"

    $afterPos = New-Object UiSmokeV2Native+POINT(0, 0)
    [UiSmokeV2Native]::GetCursorPos([ref]$afterPos) | Out-Null
    $cursorOk = ([math]::Abs($afterPos.X - $safePos.X) -le 1) -and ([math]::Abs($afterPos.Y - $safePos.Y) -le 1)
    Report "后台连点全过程未移动/占用物理鼠标" $cursorOk "前=($($safePos.X),$($safePos.Y)) 后=($($afterPos.X),$($afterPos.Y))"

    # 11. 关闭主窗口并检查设置持久化
    $p.CloseMainWindow() | Out-Null
    $exited = $p.WaitForExit(5000)
    Report "关闭窗口后进程正常退出" ($exited -and $p.HasExited) "ExitCode=$($p.ExitCode)"

    $iniSaved = @(Get-Content -LiteralPath $ini -ErrorAction SilentlyContinue)
    $posSaved = @($iniSaved | Where-Object { $_ -eq "PositionMode=2" }).Count -gt 0
    $followSaved = @($iniSaved | Where-Object { $_ -eq "FollowMouse=0" }).Count -gt 0
    $noActSaved = @($iniSaved | Where-Object { $_ -eq "NoActivate=1" }).Count -gt 0
    Report "退出时已保存后台模式设置 PositionMode=2 / FollowMouse=0 / NoActivate=1" ($posSaved -and $followSaved -and $noActSaved) ($iniSaved -join "; ")

    # 12. 关闭目标窗口
    if (-not $tp.HasExited) {
        $tp.CloseMainWindow() | Out-Null
        $tp.WaitForExit(3000) | Out-Null
    }
    Report "测试目标窗口已正常关闭" $tp.HasExited "ExitCode=$(if ($tp.HasExited) { $tp.ExitCode } else { '运行中' })"
}
catch {
    Report "测试过程中出现异常" $false $_.Exception.Message
}
finally {
    if ($p -ne $null) {
        try { if (-not $p.HasExited) { $p.Kill() } } catch { }
    }
    if ($tp -ne $null) {
        try { if (-not $tp.HasExited) { $tp.Kill() } } catch { }
    }
    [UiSmokeV2Native]::SetCursorPos($orig.X, $orig.Y) | Out-Null
    if ($iniBackedUp -and (Test-Path -LiteralPath $backup)) {
        Copy-Item -LiteralPath $backup -Destination $ini -Force
    }
}

Write-Output ("=" * 66)
Write-Output "界面冒烟测试完成：通过 $(($lines | Where-Object { $_ -match '\[通过\]' }).Count) 项，失败 $($script:failed) 项，跳过 $($script:skipped) 项"
$lines | Set-Content -LiteralPath $log -Encoding UTF8
if ($script:failed -ne 0) { exit 1 }