# BYD Dashcam Splitter · BYD 行车录像拆分

[简体中文](README.md) · **English**

Split BYD five-view and EVT 2×2 dashcam recordings into separate H.264 MP4 files on Windows. Mix layouts in one batch, select views in the preview, and use GPU encoding. Your recordings stay on your computer and the originals remain untouched.

将比亚迪五向和 EVT 四宫格行车录像拆分成独立的 H.264 MP4。支持混合批量导入、在预览中勾选视角和 GPU 加速。录像在本机处理，程序不会上传或改写原片。

**[Download v1.2.1 for Windows x64](https://github.com/kawav/BYD-Dashcam-Splitter/releases/download/v1.2.1/BYD-EVT-Crop-GUI-v1.2.1-win-x64.zip)** · [SHA256 checksum](https://github.com/kawav/BYD-Dashcam-Splitter/releases/download/v1.2.1/BYD-EVT-Crop-GUI-v1.2.1-win-x64.zip.sha256) · [Latest release and notes](https://github.com/kawav/BYD-Dashcam-Splitter/releases/latest)

Portable ZIP · About 130 MB · [MIT](LICENSE) · [Build and tests (Chinese)](docs/README.md)

## Quick start

The app starts in Simplified Chinese. Click **English** in the top bar to switch without losing your queue or view selections. Click **中文** to switch back. Language switching is available while idle. If the app folder is writable, `language.local` remembers your choice. Windows file dialogs follow the system language.

1. Extract the entire ZIP and double-click `BYD-EVT-Crop-GUI.exe`. Keep the `tools` and `licenses` folders beside the executable. The portable package includes .NET and FFmpeg.
2. Drag MP4 files or folders into the window or onto the EXE. The app scans subfolders and skips duplicate paths and existing output folders.
3. Select a recording and click a view in the preview to include or exclude it. All views start selected. Excluded views are dimmed. If you clear every view, the app skips that recording.
4. Click **Apply to same layout** to copy your selection and secondary-view settings to the other unfinished recordings of that layout. Files added later start with all views selected.
5. Click **Preview** to check the first frame of each selected view. Check the destination and expected file count, then click **Start**. When processing finishes, click **Open output folder**.

### Check which recordings were updated

After you apply settings, the affected rows briefly light up. Blue **Source** marks the source, green **Synced** marks copies, and orange **Edited** marks a copy you edited separately. Tags show the selected view numbers, 16:9 stretching and the status bar when enabled.

Settings are copied once. Changing the source leaves the copies on their previous settings (**Last sync**) until you apply again. Removing the source clears the badges and keeps the copied settings.

The screenshots use synthetic footage. The first two recordings have three views each. The third excludes the main view and keeps two. The four EVT tiles remain selected, giving twelve files in total.

![Source, synced and individually edited recordings alongside an unchanged EVT recording](https://raw.githubusercontent.com/kawav/BYD-Dashcam-Splitter/v1.2.1/docs/images/sync-views-en.jpg)

[View selection · Full size](https://raw.githubusercontent.com/kawav/BYD-Dashcam-Splitter/v1.2.1/docs/images/sync-views-en.jpg) · [View in repository](docs/images/sync-views-en.jpg)

## Preparing secondary views for a 1080p timeline

Select **Export as 16:9** to stretch each 800×540 secondary view to 1920×1080. This keeps the entire scene without adding black bars or cropping the edges. Objects will look wider. Clear the checkbox to keep the original proportions. The main view and EVT tiles are unaffected.

| Secondary view | Without status bar | With status bar |
| --- | --- | --- |
| Original size (default) | 800×540 | 800×580 |
| 16:9 Stretch | 1920×1080 | 1920×1080 |

**Include time and vehicle status** is off by default. When enabled, the app copies the top 96 pixels of the main view from each frame and places the strip above the secondary view. The strip can include some background from the main view. It works even if you exclude the main view from the export. With 16:9 enabled, the status bar retains its proportions and only the picture below it stretches.

![Top-left secondary view stretched to fill the frame beneath the simulated vehicle status bar at 1920×1080](https://raw.githubusercontent.com/kawav/BYD-Dashcam-Splitter/v1.2.1/docs/images/preview-stretch-en.jpg)

[Output preview · Full size](https://raw.githubusercontent.com/kawav/BYD-Dashcam-Splitter/v1.2.1/docs/images/preview-stretch-en.jpg) · [View in repository](docs/images/preview-stretch-en.jpg)

## Inputs and outputs

| Layout | Detection | Output names and sizes |
| --- | --- | --- |
| Five views | 3520×1080 | `01_主画面` (main) at 1920×1080, followed by `02_左上`, `03_右上`, `04_左下`, and `05_右下` at 800×540 by default |
| EVT 2×2 | 1920×1080 with an `EVT` filename prefix or [matching recorder metadata](docs/README.md#自动识别与裁剪) | `01_左上`, `02_右上`, `03_左下`, and `04_右下` at 960×540 each |

- Use unrotated MP4 files with a single video stream. Output filenames stay the same in both languages. Tile names refer to positions in the frame, in order from top left to bottom right. Standard 1080p video has the same dimensions as EVT footage. Check the preview before exporting. If a renamed EVT file is no longer recognized, confirm it contains four tiles and add the `EVT_` prefix to a copy.
- By default, each recording gets a folder named `<original name>_split` beside the original file. Name conflicts get a numeric suffix. Exported views keep their original numbers. Choose another destination if your card is read-only. Cancelling keeps completed recordings.
- Automatic mode tries AMD AMF, NVIDIA NVENC and Intel QSV, with CPU fallback. You can also select an encoder manually. Each file gets the first usable audio track. AAC is copied, other decodable audio is converted to AAC, and empty tracks are skipped.
- Splitting requires re-encoding. Keep your originals and allow enough free space for outputs that may exceed the source size.

## Building and licensing

Run the following command from the repository root on Windows x64 with PowerShell 7.2 or later. The build creates the portable folder, ZIP and checksum in `dist/`.

```powershell
pwsh -NoProfile -File .\docs\build.ps1
```

Further reading in Chinese includes [Windows dependencies and tests](docs/README.md), the [portable user guide](docs/使用说明.txt) and [encoder benchmarks](research/benchmark.md).

Thanks to [pingxinwen/BYD-EVT-Crop](https://github.com/pingxinwen/BYD-EVT-Crop) for the five-view layout reference, and to [FFmpeg](https://ffmpeg.org/), [Gyan](https://www.gyan.dev/ffmpeg/builds/) and the [.NET WPF](https://github.com/dotnet/wpf) community. This independent community project uses the [MIT license](LICENSE). Bundled components, including FFmpeg and .NET, retain their respective licenses in the portable package’s `licenses` directory.

<details>
<summary>Show the About window and credits</summary>

![Credits with project names, authors and links in the About window](https://raw.githubusercontent.com/kawav/BYD-Dashcam-Splitter/v1.2.1/docs/images/about-121-en.jpg)

[View in repository](docs/images/about-121-en.jpg)

</details>
