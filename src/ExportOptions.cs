using System.Numerics;

namespace BydCrop;

internal enum Framing { Original, Fit, Stretch, Fill } // Fill is retained for v1.2.0 CLI callers.

// Immutable per-job snapshot. Bits are the original view numbers, never re-numbered on export.
internal sealed record ExportOptions(VideoLayout Layout, int Mask, Framing Framing = Framing.Original,
    bool StatusBar = false)
{
    public static ExportOptions All(VideoLayout layout) => new(layout, (1 << layout.Views.Count) - 1);
    public bool Includes(int index) => (Mask & (1 << index)) != 0;
    public int Count => BitOperations.PopCount((uint)Mask);
    public bool HasAux => Layout == VideoLayout.Five && (Mask & ~1) != 0;
    public ExportOptions Only(int index) => this with { Mask = 1 << index };

    public static int ParseMask(VideoLayout layout, string value)
    {
        if (value == "all") return All(layout).Mask;
        if (value == "none") return 0;
        int mask = 0;
        foreach (var item in value.Split(','))
        {
            if (!int.TryParse(item, out int n) || n < 1 || n > layout.Views.Count)
                throw new ArgumentException($"无效的{layout.Title}视角编号 {item}");
            mask |= 1 << (n - 1);
        }
        return mask;
    }
}
