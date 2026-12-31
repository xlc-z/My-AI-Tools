# MusicUnlock · 音乐解密工具（Windows 桌面版）

一个本地离线的音乐解密桌面工具：`MusicUnlock.exe` 只是控制界面，实际的解密、转码与标签写入由同目录 `backend\` 中的 Python 源码完成，方便直接查看和修改。

> ## ⚠️ 重要声明（使用/分发前请先阅读）
>
> - **本项目并非自研**：解密核心来自开源项目 **HRuiCcc/music-geshizhuanhuan**（<https://github.com/HRuiCcc/music-geshizhuanhuan>，MIT License，Copyright (c) 2026 music-geshizhuanhuan contributors），并非由本项目从零研究或实现。上游代码的 MIT 许可证已附在 `backend\LICENSE`。本项目只做了桌面界面封装、KGM/KGMA 流式与内存优化、转码/标签修正、批处理与测试。上游 README 中“代码从零自研”的说法未由本项目独立核实。
> - **AI 生成说明**：本版本几乎全部代码（WinForms 界面、Python 桥接、优化修改及测试脚本）主要由 AI 生成或改写，可能存在缺陷、遗漏或兼容性问题；请自行审阅源码并自行判断是否使用。
> - **合法使用**：仅供个人学习与合法用途。请只处理你拥有合法使用权的音频文件，遵守所在地区法律法规与平台条款，不得用于侵权传播或绕过版权保护。
> - **免责声明**：软件按“现状”提供，不附带任何明示或暗示的担保；使用风险由使用者自行承担。

## 目录结构

```
MusicUnlock\
├─ MusicUnlock.exe          85,504 字节，纯控制界面（WinForms）
├─ README.md
├─ ui-src\                  控制界面 C# 源码（仅供查看/修改界面，不参与运行）
└─ backend\                 外部 Python 后端（可编辑）
   ├─ bridge.py             界面与 Python 之间的 JSON 桥接入口
   ├─ music_unlock\         全部解密/转码/标签源码
   ├─ python\               便携 Python 3.13 运行时（含 Crypto、mutagen，无需另装 Python）
   ├─ assets\kugou_key.xz   酷狗 KGM 公钥压缩包
   ├─ bin\ffmpeg.exe        外部 ffmpeg 3.4.2 及许可证/说明文件
   └─ LICENSE               上游项目 MIT 许可证
```

- `MusicUnlock.exe` 与 `backend\` 必须保持同级，不能单独拷走 exe 运行。
- `backend\python\` 是无个人路径的便携运行时，仅包含标准库、完整原版 `Crypto`（PyCryptodome 4.8.1）与 `mutagen`，未包含 pip。`Crypto` 中自带公钥模块与 `SelfTest` 测试文件（其中示例 PEM 文本可能触发平台私钥关键字提示，并非真实私钥）。
- 运行环境：Windows 10/11 x64 + 系统自带 .NET Framework 4.8。
- 设置保存在 `%APPDATA%\MusicUnlock\settings.ini`；酷狗公钥缓存位于 `%LOCALAPPDATA%\MusicUnlock\cache\kugou_key.bin`。

## 功能简介

- **支持输入**：
  - 网易云：`.ncm`
  - QQ 音乐 QMC：`.tkm`、`.mflac`、`.mflac0`、`.mflac1`、`.mgg`、`.mgg1`、`.mgg0`、`.mggl`、`.qmcflac`、`.qmcogg`、`.qmc0`、`.qmc2`、`.qmc3`、`.qmc4`、`.qmc6`、`.qmc8`
  - 酷狗：`.kgm`、`.kgma`、`.kgm.flac`、`.vpr.flac`、`.kgg`
  - 酷我：`.kwm`
- **解密后格式**：保持原格式（默认，逐字节无损、不重编码）、FLAC、WAV（24-bit PCM）、MP3（320k）、M4A（AAC 256k）、OGG（q6）。
  - 目标容器与源容器相同时直接无损直出，不调用 ffmpeg。
  - FLAC / WAV 为无损；MP3 / M4A / OGG 为有损转码。
- **界面能力**：批量文件/文件夹、拖拽添加、指定输出目录、取消任务、失败重试、重复文件名自动加序号、NCM 标签/封面写入（仅 mp3/flac/m4a）。
- **设置项**：酷狗 KGG 密钥库 `KGMusicV3.db`、QQ 音乐 EKey、`player_process_db`、ffmpeg 路径、Python 后端目录、Python 解释器。

## 快速使用

1. 保持 `MusicUnlock.exe` 与 `backend\` 同级，双击 `MusicUnlock.exe`。
2. 点击“添加文件”/“添加文件夹”，或把文件/文件夹拖进窗口。
3. 选择“解密后格式”（默认“保持原格式（无损）”）和输出位置。
4. 点击“开始解密”，等待状态变为“已完成”即可。

补充：

- KGG 需要本机酷狗客户端密钥库 `%APPDATA%\KuGou8\KGMusicV3.db`，没有播放记录的歌曲可能查不到密钥。
- 部分 `.mflac` / `.mgg` 需要 EKey 或 `player_process_db`，可在“设置…”中填写。
- 转码失败时也可在“设置…”中指定自备的 `ffmpeg.exe`。

## 如何修改代码

- **改解密/转码逻辑**：直接编辑 `backend\music_unlock\` 下的 `.py` 文件，例如：
  - `formats\kgm.py`：酷狗 KGM/KGMA/KGG 解密与流式优化
  - `formats\ncm.py`：网易云 NCM
  - `formats\qmc.py`、`formats\kwm.py`：QQ 音乐 / 酷我
  - `transcode.py`：ffmpeg 参数与码率
  - `tags.py`：标签与封面
  - `bridge.py`：界面任务入口、进度文字与输出命名
- 改完 Python 源码后**重新打开 `MusicUnlock.exe` 即生效，无需重新编译 exe**。
- 自带的 `backend\python\` 不含 pip；如需新增第三方库，请把对应包（或使用同版本 Python 3.13 安装后的包目录）放入 `backend\python\Lib\site-packages\`。其中的 `Crypto` 为完整原版 PyCryptodome 4.8.1（`SelfTest` 若需实际执行测试还需另装 pytest）。
- 界面 C# 源码在 `ui-src\`；编译脚本 `build.ps1` 与测试脚本 `tests\` 保留在开发目录，不随此发布目录分发。只改界面源码才需要重新编译 `MusicUnlock.exe`。

## 已知限制

- `MusicUnlock.exe` 只是控制界面，必须配合 `backend\` 使用。
- KGM/KGMA 采用 4 MB 分块流式解密；172.5 MB 大文件实测 Python 峰值约 46 MB，界面空载工作集约 5 MB。
- ffmpeg 3.4.2 较旧，不提供自定义码率/采样率面板。
- 本项目由 AI 大量生成且解密核心来自第三方开源项目，不保证与所有平台/所有文件版本兼容；遇到问题请自行检查源码或提 issue。

## 第三方组件与许可

| 组件 | 来源 | 许可 |
|---|---|---|
| `backend\music_unlock\` 解密源码 | [HRuiCcc/music-geshizhuanhuan](https://github.com/HRuiCcc/music-geshizhuanhuan) | MIT（见 `backend\LICENSE`） |
| `backend\bin\ffmpeg.exe` | ffmpeg 3.4.2 | 见 `backend\bin\ffmpeg.LICENSE.txt` 与 `ffmpeg.README.txt` |
| WinForms 界面、桥接与优化脚本 | 由 AI 生成/改写 | 由发布者自行决定 |
