using System.IO;

namespace BydCrop;

internal sealed record View(string Name, int W, int H, int X, int Y)
{
    public string Label => Path.GetFileNameWithoutExtension(Name).Replace("_", "  ");
}

// Coordinates are shared by the preview, FFmpeg, validation and staging cleanup.
internal sealed class VideoLayout(string title, int width, string description, params View[] views)
{
    public string Title => title;
    public int Width => width;
    public int Height => 1080;
    public string Description => description;
    public IReadOnlyList<View> Views => views;
    public string Graph { get; } = $"[0:v:0]split={views.Length}" +
        string.Concat(views.Select((_,i) => $"[s{i}]")) +
        string.Concat(views.Select((v,i) => $";[s{i}]crop={v.W}:{v.H}:{v.X}:{v.Y}[v{i}]"));

    public static readonly VideoLayout Five = new("五向", 3520, "主画面 1920 × 1080    /    其余四路各 800 × 540",
        new("01_主画面.mp4", 1920,1080,0,0),
        new("02_左上.mp4", 800,540,1920,0), new("03_右上.mp4", 800,540,2720,0),
        new("04_左下.mp4", 800,540,1920,540), new("05_右下.mp4", 800,540,2720,540));

    public static readonly VideoLayout Quad = new("四宫格", 1920, "四路各 960 × 540    /    左上、右上、左下、右下",
        new("01_左上.mp4", 960,540,0,0), new("02_右上.mp4", 960,540,960,0),
        new("03_左下.mp4", 960,540,0,540), new("04_右下.mp4", 960,540,960,540));

    public static VideoLayout? Detect(string path, int width, int height, bool recorderMetadata)
    {
        if (width == Five.Width && height == Five.Height) return Five;
        // A 1080p main view exported from a five-view recording must not be split again.
        if (width == Quad.Width && height == Quad.Height &&
            (Path.GetFileNameWithoutExtension(path).StartsWith("EVT", StringComparison.OrdinalIgnoreCase)
             || recorderMetadata))
            return Quad;
        return null;
    }
}
