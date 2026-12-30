$ErrorActionPreference = "Stop"
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $testsDir
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out = Join-Path $testsDir "EngineTests.exe"
$log = Join-Path $testsDir "engine-tests.log"

$cscArgs = @(
    "/nologo",
    "/target:exe",
    "/optimize+",
    "/platform:anycpu",
    "/codepage:65001",
    "/out:$out",
    "/win32manifest:$(Join-Path $root 'src\app.manifest')",
    "/r:System.Windows.Forms.dll",
    "/r:System.Drawing.dll",
    (Join-Path $testsDir "EngineTests.cs"),
    (Join-Path $root "src\ClickEngine.cs")
)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "测试程序编译失败" }

$output = & $out 2>&1
$exitCode = $LASTEXITCODE
$output | ForEach-Object { "$_" } | Tee-Object -FilePath $log
if ($exitCode -ne 0) { throw "引擎测试存在失败项（退出码 $exitCode）" }
"测试日志已保存: $log"