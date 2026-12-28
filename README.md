# BYD 行车录像拆分 · BYD Dashcam Splitter

**简体中文** · [English](README.en.md)

将比亚迪五向和 EVT 四宫格行车录像拆分成独立的 H.264 MP4。支持混合批量导入、在预览中勾选视角和 GPU 加速。录像在本机处理，程序不会上传或改写原片。

Split BYD five-view and EVT 2×2 dashcam recordings into separate H.264 MP4 files on Windows. Mix layouts in one batch, select views in the preview, and use GPU encoding. Your recordings stay on your computer and the originals remain untouched.

**[下载 Windows x64 便携版 v1.2.0](https://github.com/kawav/BYD-EVT-Crop-GUI/releases/download/v1.2.0/BYD-EVT-Crop-GUI-v1.2.0-win-x64.zip)** · [SHA256 校验文件](https://github.com/kawav/BYD-EVT-Crop-GUI/releases/download/v1.2.0/BYD-EVT-Crop-GUI-v1.2.0-win-x64.zip.sha256) · [最新版本与更新说明](https://github.com/kawav/BYD-EVT-Crop-GUI/releases/latest)

约 130 MB · 免安装 · [MIT](LICENSE) · [构建与测试](docs/README.md)

## 快速开始

1. 完整解压便携包，双击 `BYD-EVT-Crop-GUI.exe`，保留旁边的 `tools` 和 `licenses` 目录。无需另外安装 .NET 或 FFmpeg。从源码构建请看[打包说明](docs/README.md#从源代码构建)。
2. 拖入 MP4 或文件夹。程序会递归搜索，忽略重复路径和已拆分的目录。也可以将文件拖到 EXE 图标上。
3. 点选任务，直接点击预览中的画面来勾选或取消。默认全选，未选中的画面变暗。一个视角都没选时跳过这段录像。
4. 点「应用到同类型」把视角和副视角选项复制到列表内同类型的其他未完成任务。之后新加的视频仍默认全选。
5. 点「预览导出效果」查看所选视角的首帧。确认保存位置和预计文件数后，点「开始拆分」。完成后可点「打开输出目录」。

下面的两张截图使用合成演示片。两段五向各选了主画面和上排两个副视角，四宫格保持全选，共生成 10 个文件。

![两段五向同步为三个视角，另一段四宫格保持全选](https://raw.githubusercontent.com/kawav/BYD-EVT-Crop-GUI/main/docs/images/select-views.jpg)

[视角选择 · 查看原图](https://raw.githubusercontent.com/kawav/BYD-EVT-Crop-GUI/main/docs/images/select-views.jpg) · [在仓库中查看](docs/images/select-views.jpg)

## 五向副视角怎么选画幅

需要和主画面放到同一条 1080p 剪辑时间线时，勾选「导出为 16:9」。想看完整视野，选「等比补边」。想铺满画面，选「居中裁满」，先预览上下边缘有没有重要内容。放大画面不会增加原片细节。

| 副视角设置 | 不带状态栏 | 带状态栏 |
| --- | --- | --- |
| 保持原尺寸（默认） | 800×540 | 800×580 |
| 16:9 等比补边 | 1920×1080 | 1920×1080 |
| 16:9 居中裁满 | 1920×1080 | 1920×1080 |

「携带主画面的时间和车辆状态栏」默认关闭。开启后，程序逐帧复制主画面顶部 96 像素，拼到副视角上方，可能带有少量路面或天空背景。即使没有勾选主画面，也能携带状态栏。下图是左上视角使用等比补边并携带状态栏的效果。

![1920×1080 左上视角导出预览，完整画面两侧补黑，上方显示模拟时间和车辆状态](https://raw.githubusercontent.com/kawav/BYD-EVT-Crop-GUI/main/docs/images/preview-fit.jpg)

[导出预览 · 查看原图](https://raw.githubusercontent.com/kawav/BYD-EVT-Crop-GUI/main/docs/images/preview-fit.jpg) · [在仓库中查看](docs/images/preview-fit.jpg)

## 输入与输出

| 布局 | 识别条件 | 默认输出 |
| --- | --- | --- |
| 五向 | 3520×1080 | `01_主画面` 为 1920×1080，右侧四格依次为 `02_左上`、`03_右上`、`04_左下`、`05_右下` |
| EVT 四宫格 | 1920×1080，文件名以 `EVT` 开头或符合[原片录制特征](docs/README.md#自动识别与裁剪) | 每格 960×540，依次为 `01_左上`、`02_右上`、`03_左下`、`04_右下` |

- 仅支持未旋转、单视频流的 MP4。名称表示画面位置。普通 1080p 与四宫格尺寸相同，请核对预览。确认是四宫格但改名后无法识别时，可以给副本加上 `EVT_` 前缀。
- 默认在原片旁创建 `<原名>_split`，重名时自动编号。部分导出沿用原视角编号。存储卡只读时，请先更改保存位置。取消任务会保留已经完成的录像。
- 自动模式优先使用 AMD AMF、NVIDIA NVENC 或 Intel QSV 硬件编码，硬件不可用时回退 CPU。也可手动指定。有效的第一条音轨会随各路导出，AAC 直接复制，其他可解码音频转为 AAC，空音轨跳过。
- 视频需要重新编码，输出总大小可能超过原片。请预留磁盘空间，保留原始录像。

## 开发与许可

在 Windows x64 上用 PowerShell 7.2 或更高版本运行以下命令，便携目录、ZIP 和校验文件会生成在 `dist/`。

```powershell
pwsh -NoProfile -File .\docs\build.ps1
```

[Windows 依赖、发布与样例验证](docs/README.md) · [便携版使用说明](docs/使用说明.txt) · [早期五向编码性能对比](research/benchmark.md)

感谢 [pingxinwen/BYD-EVT-Crop](https://github.com/pingxinwen/BYD-EVT-Crop) 提供五向布局参考，感谢 [FFmpeg](https://ffmpeg.org/)、[Gyan](https://www.gyan.dev/ffmpeg/builds/) 和 [.NET WPF](https://github.com/dotnet/wpf) 社区。本项目由社区独立开发，源代码采用 [MIT 许可证](LICENSE)。便携包内的 FFmpeg、.NET 等组件各自适用其许可证，详见包内的 `licenses` 目录。
