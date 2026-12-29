# ListenDesk

Windows 桌面朗读工具，支持从文档与图像中提取文本，并在可独立操作的悬浮阅读窗口里显示朗读进度。

[English](#english)

![ListenDesk 主窗口](docs/reader.png)

![ListenDesk 悬浮窗](docs/floating-window.png)

## 功能

- 导入 TXT、EPUB、DOCX、PSD 及常见图片；PSD 优先读取可见文字图层，图片识别使用 Windows OCR。
- 通过 Edge 在线语音服务朗读，支持多语言、语速和音量调整、音色试听。
- 边听边缓存、两路后台生成、网络故障重试、压缩磁盘缓存；可暂停、拖动进度和前后跳转。
- 可置顶悬浮窗、段落/时间进度、可选的当前行高亮和自定义颜色。
- 发布版提供签名验证的后台更新，退出软件时安装，不强制中断朗读。

## 安装

Windows 10/11 x64，.NET Framework 4.8 或更新版本。下载 Releases 中的 ListenDesk.zip，完整解压后运行 ListenDesk.exe。在线朗读需要网络；图像识别需要对应的 Windows OCR 语言包。

## 从源码构建

在 Windows 10/11 x64 的 PowerShell 中，使用系统 .NET Framework C# 编译器和 Windows WinMD 组件：

```powershell
.\build.ps1
.\prepare-edge-runtime.ps1 -Python312 "C:\Path\To\Python312\python.exe" -PythonEmbedZip "C:\Path\To\python-3.12-embed-amd64.zip"
```

Python 参数分别指向已安装并带 pip 的 64 位 Python 3.12（当前便携包使用 3.12.10）和从 [python.org](https://www.python.org/downloads/windows/) 获取的 64 位 embeddable ZIP。运行 `dist/ListenDesk.exe`。源码构建默认不连接发行者的自动更新服务，方便开发及分支独立运行。发行者使用 `build.ps1 -OfficialRelease` 生成正式发布版本。发布签名的私钥不属于源码，不应提交至 GitHub。

## 测试

见 [TESTING.md](TESTING.md)。

## 隐私及限制

在线朗读通过第三方 Edge TTS 服务生成语音，朗读文本会传给该服务；请不要输入不适合联网处理的内容。服务或语音列表可能变化，不保证永久可用。图片 OCR 使用系统识别功能。第三方依赖与其独立许可证见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。欢迎提交 Bug、兼容性问题及改进建议，请删去日志中的个人路径与文档内容。

## English

ListenDesk is a Windows text-to-speech reader for documents, images and PSD files. It supports an independent floating reading window, word timing, adjustable voices and playback controls, dual-worker audio prefetch, compressed disk caching and signed background updates for official distributions.

Install: Windows 10/11 x64 with .NET Framework 4.8+. Extract the release ZIP and run ListenDesk.exe. An internet connection is needed for Edge TTS. OCR uses installed Windows language packs.

Build: run `build.ps1`, then `prepare-edge-runtime.ps1` with an installed Python 3.12 x64 interpreter and official CPython embeddable ZIP. Source builds do not connect to the official update service by default. Do not share signing credentials. Text sent for synthesis is transmitted to the external TTS service. See the third-party notices before redistribution.
