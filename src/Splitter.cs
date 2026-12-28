using System.IO;
using System.Text.RegularExpressions;

namespace BydCrop;

internal enum Mode { Auto, Amd, Nvidia, Intel, Cpu }

internal class Splitter(Mode requested)
{
    public static IEnumerable<string> Files(IEnumerable<string> paths, CancellationToken ct)
    {
        var pending = new Stack<string>(paths.Reverse());
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden };
        while (pending.TryPop(out var input))
        {
            ct.ThrowIfCancellationRequested();
            string path = Path.GetFullPath(input);
            if (!seen.Add(path)) continue;
            if (Directory.Exists(path))
            {
                if (Regex.IsMatch(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)),
                    @"(_split( \(\d+\))?|\.partial)$", RegexOptions.IgnoreCase)) continue;
                foreach (var entry in Directory.EnumerateFileSystemEntries(path, "*", options)
                    .OrderDescending(StringComparer.OrdinalIgnoreCase)) pending.Push(entry);
            }
            else if (path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) yield return path;
        }
    }

    private static List<string> Arguments(Clip clip, ExportPlan plan, Mode mode, string? temp)
    {
        string[] codec = mode switch
        {
            Mode.Amd => ["-c:v","h264_amf","-quality","speed","-rc","cqp","-qp_i","22",
                "-qp_p","22","-qp_b","22","-pix_fmt","nv12"],
            Mode.Nvidia => ["-c:v","h264_nvenc","-preset","p4","-rc","vbr","-cq","21","-b:v","0"],
            Mode.Intel => ["-c:v","h264_qsv","-global_quality","21","-pix_fmt","nv12"],
            _ => ["-c:v","libx264","-preset","veryfast","-crf","18"]
        };
        var args = new List<string> { "-hide_banner","-nostdin","-v","error","-xerror","-n",
            "-nostats","-progress","pipe:1" };
        if (temp == null) args.AddRange(["-t","0.24"]);
        args.AddRange(["-i",clip.Path,"-filter_complex",plan.Graph]);
        foreach (var output in plan.Outputs)
        {
            args.AddRange(["-map",output.Label,"-map_metadata","-1","-map_chapters","-1",
                "-fps_mode","passthrough","-enc_time_base","filter",..codec]);
            if (temp == null) args.AddRange(["-an","-f","null","-"]);
            else
            {
                if (clip.AudioIndex < 0) args.Add("-an");
                else args.AddRange(["-map",$"0:{clip.AudioIndex}","-c:a",clip.AudioCodec == "aac" ? "copy" : "aac"]);
                args.Add(Path.Combine(temp, output.Name));
            }
        }
        return args;
    }

    // Hardware may support four simultaneous sessions but fail on the fifth.
    private readonly Dictionary<ExportOptions, Mode> encoders = [];
    private string EncoderName(Mode selected) => selected switch
    {
        Mode.Amd => "AMD AMF", Mode.Intel => "Intel QSV", Mode.Nvidia => "NVIDIA NVENC",
        Mode.Cpu when requested != Mode.Cpu => L("CPU（GPU 不可用）", "CPU (GPU unavailable)"),
        Mode.Cpu => "CPU x264", _ => L("检测编码器", "Checking encoder")
    };

    public async Task<(string Directory, string Encoder)> Split(Clip clip, ExportOptions options, string? root, Action<double,string> progress, CancellationToken ct)
    {
        if (!clip.Supported || clip.Layout is not { } layout) throw new InvalidDataException(clip.SkipReason);
        if (options.Layout != layout) throw new ArgumentException(L("导出选项与视频布局不符", "Options do not match layout"));
        var plan = FilterGraphBuilder.Build(options);
        root ??= Path.GetDirectoryName(clip.Path)!;
        Directory.CreateDirectory(root);
        if (!encoders.TryGetValue(options, out var selected))
        {
            selected = Mode.Cpu;
            Mode[] candidates = requested == Mode.Auto ? [Mode.Amd, Mode.Nvidia, Mode.Intel] :
                requested == Mode.Cpu ? [] : [requested];
            foreach (var mode in candidates)
            {
                progress(0, L("检测 GPU", "Checking GPU"));
                try
                {
                    await Media.Encode(Arguments(clip, plan, mode, null), _ => { }, ct);
                    selected = mode;
                    break;
                }
                catch (InvalidDataException) { /* Try the next available encoder. */ }
            }
            encoders[options] = selected;
        }

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var temp = Path.Combine(root, $".byd-{Guid.NewGuid():N}.partial");
            Directory.CreateDirectory(temp);
            try
            {
                string encoder = EncoderName(selected);
                progress(0, encoder);
                await Media.Encode(Arguments(clip, plan, selected, temp),
                    seconds => progress(Math.Clamp(seconds / clip.Seconds, 0, .99), encoder), ct);
                progress(.99, L("校验输出", "Verifying outputs"));
                foreach (var v in plan.Outputs)
                {
                    var result = await Media.Inspect(Path.Combine(temp,v.Name),ct);
                    if (result.Width != v.Width || result.Height != v.Height ||
                        result.Seconds <= 0 || Math.Abs(result.Seconds - clip.Seconds) > .15 ||
                        (clip.Frames > 0 && result.Frames != clip.Frames) ||
                        (clip.AudioIndex >= 0 && result.AudioIndex < 0))
                        throw new InvalidDataException(L($"{v.Name} 输出尺寸、时长、帧数或音频不符", $"{v.Name} output mismatch in size, duration, frames or audio"));
                }
                ct.ThrowIfCancellationRequested();
                var basePath = Path.Combine(root, Path.GetFileNameWithoutExtension(clip.Path) + "_split");
                for (int n = 1; ; n++)
                {
                    string dest = n == 1 ? basePath : $"{basePath} ({n})";
                    if (Directory.Exists(dest) || File.Exists(dest)) continue;
                    try { Directory.Move(temp, dest); return (dest, encoder); }
                    catch (IOException) when (Directory.Exists(dest) || File.Exists(dest)) { }
                }
            }
            catch (InvalidDataException ex) when (selected != Mode.Cpu && Regex.IsMatch(ex.Message,
                @"h264_(amf|nvenc|qsv)|encoder|输出尺寸|output mismatch|编码器", RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(ex.Message, "space|permission|write error", RegexOptions.IgnoreCase))
            {
                encoders[options] = selected = Mode.Cpu;
            }
            finally
            {
                // Only remove this layout's known outputs in our unique staging folder.
                if (Directory.Exists(temp))
                {
                    foreach (var v in plan.Outputs) File.Delete(Path.Combine(temp,v.Name));
                    Directory.Delete(temp);
                }
            }
        }
    }
}
