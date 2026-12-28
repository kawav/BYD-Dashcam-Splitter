global using static BydCrop.Ui;
using System.IO;
using System.Windows;

namespace BydCrop;

internal static class Ui
{
    private static readonly string Preference = Path.Combine(AppContext.BaseDirectory, "language.local");
    public static bool English { get; private set; }
    public static string L(string zh, string en) => English ? en : zh;

    public static void LoadLanguage()
    {
        bool english = false;
        try { english = File.Exists(Preference) && File.ReadAllText(Preference).Trim() == "en"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        SetLanguage(english);
    }

    public static bool SwitchLanguage()
    {
        SetLanguage(!English);
        try { File.WriteAllText(Preference, English ? "en" : "zh"); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void SetLanguage(bool english)
    {
        English = english;
        var strings = Application.Current.Resources;
        strings["Text.Language"] = L("English", "中文");
        strings["Text.AppTitle"] = L("BYD 行车录像拆分", "BYD Dashcam Splitter");
        strings["Text.AddFolders"] = L("添加文件夹", "Add folders");
        strings["Text.AddFiles"] = L("添加视频", "Add videos");
        strings["Text.About"] = L("关于", "About");
        strings["Text.Clear"] = L("清空列表", "Clear list");
        strings["Text.Queue"] = L("任务列表", "Queue");
        strings["Text.Remove"] = L("移除任务", "Remove");
        strings["Text.Drop"] = L("拖入视频或文件夹", "Drop videos or folders here");
        strings["Text.Browse"] = L("也可以点击此处，批量选择 MP4 文件", "Or click here to select MP4 files");
        strings["Text.Mixed"] = L("可混合添加五向和 EVT 四宫格录像", "Mix five-view and EVT 2×2 recordings in one batch");
        strings["Text.SelectViews"] = L("选择导出视角", "Select views");
        strings["Text.Detection"] = L("自动识别布局", "Auto-detect layout");
        strings["Text.FiveSize"] = L("五向   ·   3520 × 1080", "Five views   ·   3520 × 1080");
        strings["Text.QuadSize"] = L("四宫格   ·   1920 × 1080", "EVT 2×2   ·   1920 × 1080");
        strings["Text.Pick"] = L("点选任务后，可在画面上勾选需要的视角", "Select a recording, then click a view to include it");
        strings["Text.Preview"] = L("预览导出效果", "Preview");
        strings["Text.All"] = L("全选", "Select all");
        strings["Text.Invert"] = L("反选", "Invert");
        strings["Text.Apply"] = L("应用到同类型", "Apply to same layout");
        strings["Text.ApplyTip"] = L("将视角和副视角设置复制到同一布局的其他未完成任务", "Copy these settings to unfinished recordings of this layout");
        strings["Text.Secondary"] = L("五向副视角", "Secondary views");
        strings["Text.Wide"] = L("导出为 16:9", "Export as 16:9");
        strings["Text.WideTip"] = L("拉伸填满，不裁切、不加黑边。车辆和人物会显得更宽，状态栏比例不变。", "Stretch without cropping or adding black bars. Objects look wider. The status bar keeps its proportions.");
        strings["Text.Stretch"] = L("拉伸填充，保留完整视野", "Stretch to fill, no cropping");
        strings["Text.Bar"] = L("携带主画面的时间和车辆状态栏", "Include time and vehicle status");
        strings["Text.BarTip"] = L("逐帧提取主画面顶部 96 像素，即使不导出主画面也能使用", "Copy the top 96 pixels of each frame, even if the main view is excluded");
        strings["Text.Encoder"] = L("视频编码", "Encoder");
        strings["Text.Auto"] = L("自动选择 · 优先 GPU", "Auto · Prefer GPU");
        strings["Text.Reset"] = L("恢复默认", "Reset");
        strings["Text.Folder"] = L("保存位置", "Save to");
        strings["Text.Change"] = L("更改", "Change");
        strings["Text.DefaultFolder"] = L("原视频旁的独立文件夹", "Separate folder beside each source");
        strings["Text.Hint"] = L("仅导出勾选的视角，重名时自动编号", "Only selected views are saved. Duplicate names are numbered.");
        strings["Text.Start"] = L("开始拆分", "Start");
        strings["Text.Open"] = L("打开输出目录", "Open output folder");
        strings["Text.Idle"] = L("等待添加视频", "Ready to add videos");
        strings["Text.Result"] = L("导出效果", "Output preview");
        strings["Text.Close"] = L("关闭", "Close");
        strings["Text.FirstFrame"] = L("原片首帧预览，实际导出时保留动态画面。", "First frame only. Exported videos retain motion.");
        strings["Text.Description"] = L("本地拆分五向与 EVT 四宫格录像。可按视角批量导出，并为五向副视角开启 16:9 拉伸、保留原车时间和车辆状态栏。", "Split five-view and EVT 2×2 recordings locally. Choose views, stretch secondary views to 16:9 and include the original timestamp and vehicle status.");
        strings["Text.Project"] = L("项目仓库", "Project repository");
        strings["Text.Credits"] = L("感谢", "Credits");
        strings["Text.Name"] = L("名称", "Name");
        strings["Text.Author"] = L("作者 / 维护团队", "Author / Maintainer");
        strings["Text.Url"] = L("网址", "URL");
        strings["Text.License"] = L("© 2026 kawav  ·  项目源代码使用 MIT 许可证。随附工具按各自许可证分发，详见 licenses 目录。本项目由社区独立开发。", "© 2026 kawav  ·  An independent community project under the MIT license. Bundled tools retain their own licenses. See the licenses folder.");
    }
}
