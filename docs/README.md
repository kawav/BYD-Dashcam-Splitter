# Windows 依赖、打包和验证

## 运行便携版

面向 Windows x64，已在 Windows 11、Ryzen 7 5800H 和 AMD Radeon 核显上验证。将 ZIP 完整解压后，双击 `BYD-EVT-Crop-GUI.exe`。用户端无需 Python、uv、Visual Studio、.NET SDK 或 PATH 配置。程序不需要管理员权限。请保留同级 `tools` 目录。首次运行会把 .NET 原生库解包到用户临时目录，目标盘需可写。

程序使用显卡驱动提供的硬件编码接口。自动模式按 AMD AMF、NVIDIA NVENC、Intel QSV 顺序，用当前源片的前 0.24 秒测试五路编码，再选用通过的编码器。选定的编码器在本批次复用。手动指定 GPU 时只探测所选后端。探测失败或实际编码发生可识别的硬编码故障时回退 CPU。磁盘和路径错误需解决后重试。当前仅 AMD 真机验证通过。

## 从源代码构建

构建机需要 Windows x64、PowerShell 7.2 或更高、`curl.exe` 和能解压 ZIP 与 7z 的 `tar.exe`。已在 Windows 11 自带的 curl 和 tar 上测试。首次构建需联网，建议预留 4 GB 可用空间。仓库根目录执行

```powershell
pwsh -NoProfile -File .\docs\build.ps1
```

`build.ps1` 会调用 `dependencies.ps1`。如需仅准备依赖，可先运行 `pwsh -NoProfile -File .\docs\dependencies.ps1`。所有下载文件都在 Git 忽略的 `.cache` 目录。下载完成后先比对脚本中固定的摘要，再解压或还原。校验失败时请检查缓存和上游来源。没有系统级安装步骤。所有归档和包已缓存后可以离线重复构建。

| 组件 | 固定版本及来源 | 用途 |
| --- | --- | --- |
| .NET SDK x64 | 10.0.405，[Microsoft 发布元数据](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json) | 编译 WPF，下载 ZIP 校验 SHA-512 |
| .NET 运行时包 | 10.0.16，[NuGet](https://api.nuget.org/v3/index.json) | NETCore、WindowsDesktop、AspNetCore win-x64 运行时包及 ILLink.Tasks，按 SDK 还原需求缓存，校验 SHA-256 |
| FFmpeg / ffprobe | [Gyan Essentials 9.0.2](https://github.com/GyanD/codexffmpeg/releases/tag/9.0.2)，[归档校验值](https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.0.2-essentials_build.7z.sha256) | 7z 及两个工具均校验 SHA-256，独立子进程运行 |
| 可选测试工具 | uv、Python 3.12、PyAV 19.1.0 | 独立解码测试。uv 首次运行测试脚本时准备环境，不随程序发布 |

脚本指定本地 NuGet 包源 `.cache/packages` 和独立的包还原目录 `.cache/nuget-store`。升级 SDK 时应同步查看所需运行时包、更新所有版本和摘要，并重新执行样片验证。若仅从 IDE 构建，须将 FFmpeg 和 ffprobe 复制到实际运行目录的 `tools` 下。

## 发布布局

项目文件设置 `win-x64`、`SelfContained`、`PublishSingleFile` 和 `IncludeNativeLibrariesForSelfExtract`，压缩主程序并保留外部视频工具。参见 [Microsoft 单文件发布说明](https://learn.microsoft.com/zh-cn/dotnet/core/deploying/single-file/overview)。发布过程只收集以下文件，生成便携目录、同名 ZIP 和 `.zip.sha256`，不遍历用户媒体目录。

```text
dist/BYD-EVT-Crop-GUI-v1.0.0-win-x64/
  BYD-EVT-Crop-GUI.exe
  使用说明.txt
  tools/
    ffmpeg.exe
    ffprobe.exe
  licenses/
    FFmpeg-build.txt
    FFmpeg-GPLv3.txt
    dotnet.txt
    dotnet-notices.txt
```

已有同名产物时脚本停止，使用 `-Name BYD-EVT-Crop-GUI-local2` 指定新的目录及压缩包名。程序未做代码签名。FFmpeg 构建说明含编译选项和[对应源码链接](https://github.com/FFmpeg/FFmpeg/tree/946fcce07b)。对外分发前请核对随包许可、对应完整源码及相关依赖的分发要求。

## 验证与回归

在包含 `V5IN1H*.mp4` 的目录上执行。测试输入仅取该目录下匹配的文件，不递归。脚本在 `.cache/tests/<随机编号>` 写入五路结果，保留供人工检查。测试后可删除该次测试目录。

```powershell
pwsh -NoProfile -File .\docs\test.ps1 -InputFolder 'D:\samples\BYD'
pwsh -NoProfile -File .\docs\test.ps1 -InputFolder 'D:\samples\BYD' -Encoder Cpu
```

如构建时指定了 `-Name`，测试时使用相同参数。支持 `Auto`、`Amd`、`Nvidia`、`Intel`、`Cpu`。测试脚本通过发布版的 `--batch <模式> <输出目录> <文件或目录...>` 入口运行。它与 GUI 使用相同的媒体探测和拆分代码。批处理跳过尺寸不匹配的文件，若没有成功任务或有处理错误则以非零状态退出。

`verify.py` 假定原片从零开始计时。对每路检查名称、H.264、分辨率和有无音轨，完整解码并逐帧比对源片显示时间戳。另取首帧亮度平面按原像素坐标采样，平均绝对误差须小于 10，用于发现裁剪区域错位。该检查无法代替主观画质审阅。

### 1.0.0 本机验证记录

- 六个约 120 秒的真实五向视频通过同一批次 Auto 测试，全部使用 AMD AMF。批次约 140 秒，包含探测、编码和程序内输出检查，期间另有验证任务运行。输出 30 个 MP4，共 1,663,571,070 字节。独立校验共 90,025 帧，五段每路 3001 帧，一段每路 3000 帧。未保留真实录像的测试副本。
- GUI 从一个带中文和空格的文件夹批量导入两个合成样例，预览和拆分有效输入，跳过 1920×1080 输入。带 AAC 音轨的四秒片段生成五个各 100 帧且含音轨的文件。
- 在仅有 AMD 的机器上指定 NVIDIA，实际回退到 x264。强制 CPU 也能完成。重复提交相同文件与父文件夹仅执行一次，输出目录重名自动递增。主动取消编码后临时目录已清理。
- 发布版主程序与全长测试所用主程序的 SHA-256 相同。解压 ZIP 后逐文件核对哈希，并在带中文和空格的路径中启动通过。未在全新 Windows 系统、NVIDIA 或 Intel GPU 真机上验收。
