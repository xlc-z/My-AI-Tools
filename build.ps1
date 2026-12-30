param([switch]$NoTests, [string]$OutFile = "AutoClicker.exe")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw "未找到 .NET Framework 编译器: $csc" }

$out = Join-Path $root $OutFile
$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:anycpu",
    "/codepage:65001",
    "/out:$out",
    "/win32manifest:$(Join-Path $root 'src\app.manifest')",
    "/r:System.Windows.Forms.dll",
    "/r:System.Drawing.dll",
    (Join-Path $root "src\Program.cs"),
    (Join-Path $root "src\MainForm.cs"),
    (Join-Path $root "src\ClickEngine.cs")
)

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败（退出码 $LASTEXITCODE）" }

$size = [math]::Round((Get-Item -LiteralPath $out).Length / 1KB, 1)
"编译成功: $out ($size KB)"