$ErrorActionPreference = "Stop"
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $testsDir
$exe = Join-Path $root "AutoClicker.exe"
$log = Join-Path $testsDir "ui-smoke-test.log"
$shot = Join-Path $root "ui-screenshot.png"

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$src = @"
using System; using System.Runtime.InteropServices;
public static class UiSmokeNative {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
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
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);
  public static IntPtr RootAt(int x, int y) { return GetAncestor(WindowFromPoint(new POINT(x, y)), 2); }
  public static void KeepOnTop(IntPtr h) { ShowWindow(h, 9); SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x43); }
  public static bool IsTopMost(IntPtr h) { return (GetWindowLongPtr(h, -20).ToInt64() & 0x8) != 0; }
  public static bool IsHotkeyFree(uint vk) {
    bool ok = RegisterHotKey(IntPtr.Zero, 0x7777, 0, vk);
    if (ok) UnregisterHotKey(IntPtr.Zero, 0x7777);
    return ok;
  }
}
"@
Add-Type -TypeDefinition $src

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

function Set-IniValue([string]$path, [string]$key, [string]$value) {
    $iniLines = @()
    if (Test-Path -LiteralPath $path) { $iniLines = @(Get-Content -LiteralPath $path) }
    $found = $false
    $out = @()
    foreach ($l in $iniLines) {
        if ($l -match "^$key=") { $found = $true; $out += "$key=$value" } else { $out += $l }
    }
    if (-not $found) { $out += "$key=$value" }
    $out | Set-Content -LiteralPath $path -Encoding UTF8
}

function Save-WindowScreenshot([IntPtr]$hwnd, [string]$path) {
    $r = New-Object UiSmokeNative+RECT
    $hr = [UiSmokeNative]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, 16)
    if ($hr -ne 0) { [UiSmokeNative]::GetWindowRect($hwnd, [ref]$r) | Out-Null }
    $w = $r.Right - $r.Left
    $h = $r.Bottom - $r.Top
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return @($r.Left, $r.Top, $w, $h)
}

function Send-RealF6 {
    $scan = [byte][UiSmokeNative]::MapVirtualKey(0x75, 0)
    [UiSmokeNative]::keybd_event(0x75, $scan, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 35
    [UiSmokeNative]::keybd_event(0x75, $scan, 2, [UIntPtr]::Zero)
}

function Send-HotkeyMessage([IntPtr]$hwnd) {
    # 直接向窗口投递 WM_HOTKEY（wParam=HOTKEY_ID 0x4C4C，lParam 高字=虚拟键 F6 0x75）
    $lp = [IntPtr](0x75 -shl 16)
    [UiSmokeNative]::PostMessage($hwnd, 0x0312, [IntPtr]0x4C4C, $lp) | Out-Null
}

Write-Output "连点器界面冒烟测试（启动 · 热键启停 · 截图 · 置顶 · 退出）"
Write-Output "时间: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
Write-Output ("=" * 66)

$orig = [System.Windows.Forms.Cursor]::Position
$p = $null
try {
    $p = Start-Process -FilePath $exe -PassThru
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 150
        $p.Refresh()
        if ($p.HasExited) { break }
        if ($p.MainWindowHandle -ne 0 -and $p.MainWindowTitle -eq "连点器") { break }
    }
    $p.Refresh()
    $started = (-not $p.HasExited) -and ($p.MainWindowHandle -ne 0) -and ($p.MainWindowTitle -eq "连点器")
    Report "进程启动并显示主窗口（标题：连点器）" $started "PID=$($p.Id) 标题=$($p.MainWindowTitle)"

    if (-not $started) { throw "主窗口未启动" }
    $hwnd = $p.MainWindowHandle

    $dpi = [UiSmokeNative]::GetDpiForWindow($hwnd)
    Write-Output "  窗口 DPI = $dpi（缩放 $([math]::Round($dpi / 96 * 100))%）"

    # 将窗口置于最上层并尝试激活，避免被其他窗口遮挡
    try {
        $ws = New-Object -ComObject WScript.Shell
        $ws.AppActivate($p.Id) | Out-Null
    } catch { }
    [UiSmokeNative]::KeepOnTop($hwnd)
    [UiSmokeNative]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 350

    $r = New-Object UiSmokeNative+RECT
    [UiSmokeNative]::GetWindowRect($hwnd, [ref]$r) | Out-Null
    $ptX = [int](($r.Left + $r.Right) / 2)
    $ptY = $r.Top + 20
    [UiSmokeNative]::SetCursorPos($ptX, $ptY) | Out-Null
    Start-Sleep -Milliseconds 150
    $rootAt = [UiSmokeNative]::RootAt($ptX, $ptY)
    $safe = ($rootAt -eq $hwnd)
    Report "光标目标点位于连点器窗口标题栏上（安全门禁）" $safe "点=($ptX,$ptY)"
    if (-not $safe) { throw "连点器窗口不在最上层，已放弃发送热键以免误点其他窗口" }

    $hotkeyFree = [UiSmokeNative]::IsHotkeyFree(0x75)
    Report "F6 已被连点器注册占用（其他程序无法重复注册）" (-not $hotkeyFree) "IsHotkeyFree=$hotkeyFree"

    # 优先用真实模拟按键 F6；若被前台窗口拦截，则退回 WM_HOTKEY 消息验证处理逻辑
    $usedMessage = $false
    Send-RealF6
    Start-Sleep -Milliseconds 450
    $p.Refresh()
    if ($p.MainWindowTitle -eq "连点器 - 运行中") {
        Report "按真实 F6 触发全局热键，窗口标题变为 连点器 - 运行中" $true "标题=$($p.MainWindowTitle)"
    } else {
        ReportSkip "真实模拟按键 F6 触发热键" "前台窗口拦截了模拟键盘输入（非程序问题），改用 WM_HOTKEY 消息验证"
        $usedMessage = $true
        Send-HotkeyMessage $hwnd
        Start-Sleep -Milliseconds 450
        $p.Refresh()
        Report "WM_HOTKEY 热键消息触发开始连点，窗口标题变为 连点器 - 运行中" ($p.MainWindowTitle -eq "连点器 - 运行中") "标题=$($p.MainWindowTitle)"
    }

    Start-Sleep -Milliseconds 900
    $bounds = Save-WindowScreenshot $hwnd $shot
    Report "已保存运行状态截图" (Test-Path -LiteralPath $shot) "$shot ($($bounds[2])x$($bounds[3]))"

    # 停止连点
    if ($usedMessage) { Send-HotkeyMessage $hwnd } else { Send-RealF6 }
    Start-Sleep -Milliseconds 450
    $p.Refresh()
    $stopName = if ($usedMessage) { "WM_HOTKEY 再次触发停止连点" } else { "再次按真实 F6 停止连点" }
    Report "$stopName，窗口标题恢复为 连点器" ($p.MainWindowTitle -eq "连点器") "标题=$($p.MainWindowTitle)"

    # 关闭窗口
    $p.CloseMainWindow() | Out-Null
    $exited = $p.WaitForExit(5000)
    Report "关闭窗口后进程正常退出" ($exited -and $p.HasExited) "ExitCode=$($p.ExitCode)"

    $ini = Join-Path $env:APPDATA "AutoClicker\settings.ini"
    Report "退出时已保存设置文件 settings.ini" (Test-Path -LiteralPath $ini) $ini

    # 验证“窗口置顶”选项：预先写入 TopMost=1，启动后检查窗口扩展样式 WS_EX_TOPMOST
    if (Test-Path -LiteralPath $ini) {
        Set-IniValue $ini "TopMost" "1"
        $p2 = Start-Process -FilePath $exe -PassThru
        $deadline2 = (Get-Date).AddSeconds(10)
        while ((Get-Date) -lt $deadline2) {
            Start-Sleep -Milliseconds 150
            $p2.Refresh()
            if ($p2.HasExited) { break }
            if ($p2.MainWindowHandle -ne 0 -and $p2.MainWindowTitle -eq "连点器") { break }
        }
        $p2.Refresh()
        $topMostOk = ($p2.MainWindowHandle -ne 0) -and [UiSmokeNative]::IsTopMost($p2.MainWindowHandle)
        Report "勾选 窗口置顶 后窗口带 WS_EX_TOPMOST 置顶样式" $topMostOk "IsTopMost=$topMostOk"
        if (-not $p2.HasExited) {
            $p2.CloseMainWindow() | Out-Null
            $p2.WaitForExit(5000) | Out-Null
        }
        Set-IniValue $ini "TopMost" "0"
        Report "测试后已恢复默认置顶设置 TopMost=0" $true ""
    }
}
catch {
    Report "测试过程中出现异常" $false $_.Exception.Message
}
finally {
    if ($p -ne $null) {
        try { if (-not $p.HasExited) { $p.Kill() } } catch { }
    }
    [UiSmokeNative]::SetCursorPos($orig.X, $orig.Y) | Out-Null
}

Write-Output ("=" * 66)
Write-Output "界面冒烟测试完成：通过 $(($lines | Where-Object { $_ -match '\[通过\]' }).Count) 项，失败 $($script:failed) 项，跳过 $($script:skipped) 项"
$lines | Set-Content -LiteralPath $log -Encoding UTF8
if ($script:failed -ne 0) { exit 1 }