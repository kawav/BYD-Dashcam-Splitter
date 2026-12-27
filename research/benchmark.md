# 五向视频拆分实测

## 结论

建议首版将 AMD AMF 的 speed、CQP 22 作为本机「快速」档候选，以 x264 veryfast、CRF 18 作为兼容档。实测 AMD 方案对一段约两分钟的录像用时约 21 秒。最终默认值应在对比夜间车牌、暗部噪点、时间水印和色阶后确定。不同编码器的 QP 与 CRF 数值不能直接比较画质。

### 全片测试

取六个 V5IN1H 文件中按文件名排序的第一个，原片 225.77 MB、120.033 秒、3001 帧。FFmpeg 9.0.2 Essentials，输入和输出均在本地磁盘。每项单次测量，计时包含启动进程、读写和编码，不含前置探测及事后校验。MB 按十进制计算。

| 编码方式 | 耗时 | 处理速度 | 五个 MP4 合计 |
| --- | ---: | ---: | ---: |
| AMD AMF speed，CQP 22 | 20.84 秒 | 5.76 倍实时 | 274.56 MB |
| AMD AMF speed，CQP 18 | 21.45 秒 | 5.60 倍实时 | 421.00 MB |
| CPU x264 veryfast，CRF 18 | 44.21 秒 | 2.72 倍实时 | 302.58 MB |

三组共 15 个文件均按预期分辨率输出，通过完整解码。对每路的显示时间戳（PTS）排序并换算为秒后，3001 个值均与源片逐项相同。AMF 结果的容器视频时长为 120.03333 秒，与源片相差约 0.33 毫秒。其余五个样例仅做短片测试。六个样例各取前 4 秒用 AMF CQP 18 测试，30 个输出均通过解码和每路 100 个时间戳校验。

### 为什么只启动一个 FFmpeg

[上游脚本](https://github.com/pingxinwen/BYD-EVT-Crop/blob/4f43b4dcb44c632fbe9c998bdc3bd8e77b6962e1/crop_v5in1.py) 逐个视角调用 FFmpeg。下面用同一原片前 15 秒做对照，统一时间戳策略并忽略空音轨。串行组用独立脚本模拟上游调度方式，未直接运行上游脚本。

| 调度方式 | 编码参数 | 耗时 | 五路合计 |
| --- | --- | ---: | ---: |
| 五次串行 | x264 medium，CRF 18 | 20.21 秒 | 40.55 MB |
| 五次串行 | x264 veryfast，CRF 18 | 10.27 秒 | 38.77 MB |
| 一次五路 | x264 veryfast，CRF 18 | 6.42 秒 | 38.77 MB |
| 一次五路 | AMF speed，CQP 18 | 3.18 秒 | 53.83 MB |

固定 veryfast 参数后，共享解码把耗时缩短约 37%。每个源文件只含一条拼接视频流，直接复制码流无法分离画面。用 [FFmpeg split 和 crop](https://ffmpeg.org/ffmpeg-filters.html#split_002c-asplit) 共享解码，再分别编码五个区域。上述方案都会重新压缩视频，原始录像应保留。

## 样例中的两个兼容性问题

- 六个五向源片的音轨均为未知编码、零声道、零音频包。测试显式使用 `-an`。正式版建议只映射有效音轨，MP4 支持的音频按需复制，其他可解码音频可转 AAC。当前样例无法验证带声音的流程。
- 五向源片显示平均约 25 fps，FFmpeg 同时报告 30 tbr。测试按输出分别设置 `-fps_mode passthrough -enc_time_base demux`，避免强制按 30 fps 补帧。源为全范围 YUV，AMF 输入使用 NV12，发布前另查色彩转换。参数见 [FFmpeg 文档](https://ffmpeg.org/ffmpeg.html)。

## 本地复测

在仓库根目录打开 PowerShell，使用 uv 和 Python 3.12。首次运行会下载脚本声明的 PyAV 和 imageio-ffmpeg。后者提供测试用 FFmpeg，可通过 `IMAGEIO_FFMPEG_EXE` 指定其他构建。演示命令使用当前用户「视频」目录下的第一段五向样片。也可把 `$src` 直接设为自己的完整文件路径。

```powershell
$root = Join-Path ([Environment]::GetFolderPath('MyVideos')) 'BYD'
$src = Get-ChildItem -LiteralPath $root -Recurse -File -Filter 'V5IN1H*.mp4' |
    Sort-Object Name | Select-Object -First 1 -ExpandProperty FullName

uv run --python 3.12 research/benchmark.py "$src" --encoder veryfast --seconds 15 --serial
uv run --python 3.12 research/benchmark.py "$src" --encoder veryfast --seconds 15
uv run --python 3.12 research/benchmark.py "$src" --encoder amf --quality 22
```

脚本仅用于这些无有效音轨、从零开始计时的样例。会拒绝非 3520×1080 的视频。每次运行在系统临时目录创建独立文件夹，验证后自动清除输出，不在源目录写文件。首次试跑建议限制时长。全片测试需为五个输出预留磁盘空间，此样本最大一组合计约 421 MB，其他内容可能更大。
