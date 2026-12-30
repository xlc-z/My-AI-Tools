# 连点器（AutoClicker）

Windows 单文件连点器，C# WinForms（.NET Framework 4.x，用系统自带 `csc.exe` 编译，无第三方依赖）。

![界面截图](ui-screenshot.png)

## 功能

- 全局热键启停，热键可选 F1–F12（默认 F6）
- 鼠标按键：左键 / 右键 / 中键 / 左右键同时
- 点击方式：单击 / 双击
- 点击间隔可设，`0` = 极速模式（不等待，连续发送）
- 点击位置三种模式：
  - 跟随鼠标当前位置（默认）
  - 固定坐标（可“拾取位置”）
  - 后台窗口点击：锁定目标窗口后按窗口内坐标投递鼠标消息，不占用、不移动物理鼠标，可切后台
- 点击次数上限（`0` = 不限次数）
- 窗口置顶；全屏保护：点击不抢焦点（全屏窗口不缩小）
- 设置自动保存到 `%APPDATA%\AutoClicker\settings.ini`
- 状态栏实时显示已点击次数；标准权限运行时提示“管理员窗口可能无法点击”，可一键“以管理员身份重启”

## 目录结构

```
├─ build.ps1            编译脚本（csc /target:winexe，输出 AutoClicker.exe）
├─ ui-screenshot.png    界面截图
├─ src/
│  ├─ Program.cs        程序入口
│  ├─ MainForm.cs       主界面与交互（热键、拾取坐标、锁定窗口、设置持久化）
│  ├─ ClickEngine.cs    点击引擎（前台 / 后台窗口点击、调度、计数、停止）
│  └─ app.manifest      DPI 感知与 Common Controls 清单
└─ tests/
   ├─ EngineTests.cs          引擎离线测试（模拟输入，不触碰真实桌面）
   ├─ SmokeTarget.cs          界面冒烟测试用目标窗口（记录收到的鼠标消息）
   ├─ run-engine-tests.ps1    编译并运行引擎测试
   ├─ ui-smoke-test.ps1       界面冒烟测试 v1（配合 AutoClicker.exe）
   └─ ui-smoke-test-v2.ps1    界面冒烟测试 v2（配合 AutoClicker-v2.exe，产出 ui-screenshot.png）
```

## 构建

需要 Windows 自带的 .NET Framework 4.x 编译器 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
# 输出：AutoClicker.exe
```

## 测试

```powershell
# 引擎离线测试：编译 EngineTests.exe 后运行，日志写入 tests\engine-tests.log
powershell -ExecutionPolicy Bypass -File tests\run-engine-tests.ps1

# 界面冒烟测试（v2）：先编译 AutoClicker-v2.exe，再运行测试
powershell -ExecutionPolicy Bypass -File build.ps1 -OutFile AutoClicker-v2.exe
powershell -ExecutionPolicy Bypass -File tests\ui-smoke-test-v2.ps1
```

## 说明

- 按仓库规则，本分支不收录编译产物（`*.exe`）、测试日志（`*.log`）、`settings-backup.ini`、`diag-target-region.png` 和快捷方式（`AutoClicker.lnk`）
- 工具位于孤儿分支 `auto-clicker`，与 `main` 没有共同历史
