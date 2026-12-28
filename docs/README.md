# Windows 依赖、打包和验证

## 运行便携版

面向 Windows x64，已在 Windows 11、Ryzen 7 5800H 和 AMD Radeon 核显上验证。将 ZIP 完整解压后，双击 `BYD-EVT-Crop-GUI.exe`。用户端无需 Python、uv、Visual Studio、.NET SDK 或 PATH 配置。程序不需要管理员权限。请保留同级 `tools` 目录。首次运行会把 .NET 原生库解包到用户临时目录，目标盘需可写。

程序使用显卡驱动提供的硬件编码接口。自动模式按 AMD AMF、NVIDIA NVENC、Intel QSV 顺序，对首次遇到的每种布局用源片的前 0.24 秒测试四路或五路编码。选定的编码器在本批次内按布局复用，某种布局切回 CPU 不影响另一种布局。手动指定 GPU 时只探测所选后端。探测失败或实际编码发生可识别的硬编码故障时回退 CPU。磁盘和路径错误需解决后重试。当前仅 AMD 真机验证通过。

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
dist/BYD-EVT-Crop-GUI-v1.1.0-win-x64/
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

## 自动识别与裁剪

导入、预览、FFmpeg 滤镜和结果校验共享 [VideoLayout.cs](../src/VideoLayout.cs) 的矩形定义。输入应为未旋转、有有效时长、单视频流的 MP4。分区坐标原点在画面左上，裁剪不缩放。

| 输入 | 尺寸 | 输出裁剪范围（宽 × 高，左上角） |
| --- | --- | --- |
| 五向 | 3520×1080 | 1920×1080 (0,0)，其余 800×540 分别位于 (1920,0)、(2720,0)、(1920,540)、(2720,540) |
| EVT 四宫格 | 1920×1080 | 960×540，分别位于 (0,0)、(960,0)、(0,540)、(960,540) |

四宫格还需符合以下条件之一，减少误切普通 1080p 录像和五向主画面的机会。

- 文件名以 `EVT` 开头，忽略大小写。
- 符合本机原片录制特征。容器品牌为 `mp42`，带 `com.android.version` 标记，H.264 视频轨的 `handler_name` 为 `VideoHandle`，时间基为 `1/90000`，且帧数除以时长与 30 的差小于 0.5。这条规则允许直接改名的原片被识别。

这些规则不分析画面语义。相似录制设备可能误匹配，转码后原标记也可能丢失。请根据界面预览核对分区。实际编码沿用原片时间戳，不强制转换为 30 fps。

## 验证与回归

在仓库根目录用 PowerShell 7.2+ 执行。先用 `-InspectOnly` 扫描目录并统计布局。该模式只读取信息，不写视频、不需要 uv。省略此选项将拆分选定的全部受支持文件并完整解码，请留足空间。可用 `-InputFile` 指定一小组文件并控制顺序。

```powershell
.\docs\test.ps1 -InputFolder 'D:\samples\BYD' -InspectOnly
.\docs\test.ps1 -InputFile @('D:\samples\EVT_H.mp4', 'D:\samples\V5IN1H.mp4', 'D:\samples\EVT_L.mp4')
.\docs\test.ps1 -InputFolder 'D:\samples\mixed' -Encoder Cpu
```

- 如构建时指定了 `-Name`，测试时使用相同参数。编码器支持 `Auto`、`Amd`、`Nvidia`、`Intel`、`Cpu`。
- 测试脚本通过发布版的 `--inspect <文件或目录...>` 和 `--batch <模式> <输出目录> <文件或目录...>` 运行。使用与界面相同的递归扫描、去重和探测逻辑。输入含未识别布局时会跳过并报告。若没有成功任务或有处理错误则返回非零状态。
- 输出数量按四宫格段数 × 4 加五向段数 × 5 计算。结果留在 `.cache/tests/<随机编号>` 供检查，测试后可删除对应目录。脚本会在验证结束后删除为校验生成的路径清单。
- `verify.py` 独立按源视频尺寸选择预期裁剪坐标，假定原片从零开始计时。它校验文件名、H.264、分辨率、音轨，完整解码并逐帧比对显示时间戳。首帧亮度采样的平均绝对误差须小于 10，用于检查分区错位。可使用位置参数直接传入源片路径，或用 `--manifest` 传入 UTF-8 JSON 路径数组。两种方式都要指定 `--output`。

### 1.1.0 本机验证记录

- 用发布版识别 229 个本地样例，得到 223 个四宫格和 6 个五向。四宫格含 H、M、L 三组。此项只验证布局识别。
- 选取 H、L、M 各一段与两段五向交替编排，用 AMD AMF 完整拆分。输出顺序为 4、5、4、5、4 路，耗时约 84 秒。22 个文件共 50,649 帧，均通过独立校验。
- 用便携版追加测试一段五向和两段不同帧率标记的较长 EVT，其中一段使用去掉 EVT 前缀的原片副本。13 个输出共 63,153 帧通过校验。两批合计完整拆分 8 段真实录像，检查 35 个文件、113,802 帧。
- 界面从同一目录导入带音频的四宫格、无音频的五向及无 EVT 标记的普通 1080p 测试片。切换任务时分区和画面比例正确，界面预估和实际输出均为 9 个，普通 1080p 文件跳过。强制 CPU 模式独立验证 9 个输出共 490 帧。
- 最终 ZIP 中的主程序和外部工具与测试构建的哈希一致，解压后逐文件校验。当前未在 NVIDIA、Intel GPU 或全新 Windows 环境实测。

### 1.0.0 本机验证记录

- 六个约 120 秒的真实五向视频通过同一批次 Auto 测试，全部使用 AMD AMF。批次约 140 秒，包含探测、编码和程序内输出检查，期间另有验证任务运行。输出 30 个 MP4，共 1,663,571,070 字节。独立校验共 90,025 帧，五段每路 3001 帧，一段每路 3000 帧。未保留真实录像的测试副本。
- GUI 从一个带中文和空格的文件夹批量导入两个合成样例，预览和拆分有效输入，跳过 1920×1080 输入。带 AAC 音轨的四秒片段生成五个各 100 帧且含音轨的文件。
- 在仅有 AMD 的机器上指定 NVIDIA，实际回退到 x264。强制 CPU 也能完成。重复提交相同文件与父文件夹仅执行一次，输出目录重名自动递增。主动取消编码后临时目录已清理。
- 发布版主程序与全长测试所用主程序的 SHA-256 相同。解压 ZIP 后逐文件核对哈希，并在带中文和空格的路径中启动通过。未在全新 Windows 系统、NVIDIA 或 Intel GPU 真机上验收。
