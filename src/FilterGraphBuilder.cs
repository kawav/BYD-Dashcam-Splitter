namespace BydCrop;

internal sealed record OutputView(int Index, string Name, int Width, int Height)
{
    public string Label => $"[v{Index}]";
}

internal sealed record ExportPlan(string Graph, IReadOnlyList<OutputView> Outputs);

internal static class FilterGraphBuilder
{
    // The preview and encoder both consume this graph. The status strip is a live
    // branch of the original video, including when the main output is deselected.
    public static ExportPlan Build(ExportOptions options)
    {
        var layout = options.Layout;
        var indices = Enumerable.Range(0, layout.Views.Count).Where(options.Includes).ToArray();
        if (indices.Length == 0) throw new ArgumentException("请至少选择一个视角");
        bool wide = options.Framing != Framing.Original;
        bool bar = options.HasAux && options.StatusBar;
        var inputs = indices.Select(i => $"[s{i}]").ToList();
        if (bar) inputs.Add("[top]");
        var graph = new List<string> { "[0:v:0]" + FanOut(inputs) };
        if (bar)
        {
            var labels = indices.Where(i => i != 0).Select(i => $"[bar{i}]").ToList();
            string scale = wide ? "" : ",scale=800:40";
            graph.Add($"[top]crop=1920:96:0:0{scale},setsar=1," + FanOut(labels));
        }

        var outputs = new List<OutputView>();
        foreach (int i in indices)
        {
            var v = layout.Views[i];
            bool aux = layout == VideoLayout.Five && i != 0;
            int width = v.W, height = v.H;
            string body = $"[s{i}]crop={v.W}:{v.H}:{v.X}:{v.Y}";
            if (aux && wide)
            {
                width = 1920;
                height = 1080;
                // Even offsets keep 4:2:0 chroma aligned. Reserve 96 lines for the strip.
                body += (options.Framing, bar) switch
                {
                    (Framing.Fit, false) => ",scale=1600:1080,pad=1920:1080:160:0:black",
                    (Framing.Fit, true)  => ",scale=1440:972,pad=1920:984:240:6:black",
                    (Framing.Stretch, _) => bar ? ",scale=1920:984" : ",scale=1920:1080",
                    (Framing.Fill, false) => ",crop=800:450:0:44,scale=1920:1080",
                    (Framing.Fill, true) => ",crop=800:410:0:64,scale=1920:984",
                    _ => throw new ArgumentOutOfRangeException(nameof(options))
                };
            }
            if (aux && bar)
            {
                if (!wide) height += 40;
                graph.Add(body + $",setsar=1[body{i}]");
                body = $"[bar{i}][body{i}]vstack=inputs=2";
            }
            var output = new OutputView(i, v.Name, width, height);
            graph.Add(body + ",setsar=1" + output.Label);
            outputs.Add(output);
        }
        return new(string.Join(';', graph), outputs);
    }

    private static string FanOut(List<string> labels) =>
        (labels.Count == 1 ? "null" : $"split={labels.Count}") + string.Concat(labels);
}
