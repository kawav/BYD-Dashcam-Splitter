using System.IO;
using System.Text.RegularExpressions;

namespace BydCrop;

internal enum Mode { Auto, Amd, Nvidia, Intel, Cpu }

internal class Splitter(Mode requested)
{
    private record View(string Name, int W, int H, int X, int Y);
    private static readonly View[] Views =
    [
        new("01_主画面.mp4", 1920,1080,0,0),
        new("02_左上.mp4", 800,540,1920,0), new("03_右上.mp4", 800,540,2720,0),
        new("04_左下.mp4", 800,540,1920,540), new("05_右下.mp4", 800,540,2720,540)
    ];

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

    private static readonly string Graph = "[0:v:0]split=5[s0][s1][s2][s3][s4]" +
        string.Concat(Views.Select((v,i) => $";[s{i}]crop={v.W}:{v.H}:{v.X}:{v.Y}[v{i}]"));

    private static List<string> Arguments(Clip clip, Mode mode, string? temp)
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
        args.AddRange(["-i",clip.Path,"-filter_complex",Graph]);
        for (int i = 0; i < Views.Length; i++)
        {
            args.AddRange(["-map",$"[v{i}]","-map_metadata","-1","-map_chapters","-1",
                "-fps_mode","passthrough","-enc_time_base","demux",..codec]);
            if (temp == null) args.AddRange(["-an","-f","null","-"]);
            else
            {
                if (clip.AudioIndex < 0) args.Add("-an");
                else args.AddRange(["-map",$"0:{clip.AudioIndex}","-c:a",clip.AudioCodec == "aac" ? "copy" : "aac"]);
                args.Add(Path.Combine(temp, Views[i].Name));
            }
        }
        return args;
    }

    private Mode? selected;
    public string Encoder => selected switch
    {
        Mode.Amd => "AMD AMF", Mode.Intel => "Intel QSV", Mode.Nvidia => "NVIDIA NVENC",
        Mode.Cpu when requested != Mode.Cpu => "CPU（GPU 不可用）",
        Mode.Cpu => "CPU x264", _ => "检测编码器"
    };

    public async Task<string> Split(Clip clip, string? root, Action<double,string> progress, CancellationToken ct)
    {
        if (!clip.Supported) throw new InvalidDataException("仅支持无旋转的 3520×1080 五向视频");
        root ??= Path.GetDirectoryName(clip.Path)!;
        Directory.CreateDirectory(root);
        if (selected == null)
        {
            Mode[] candidates = requested == Mode.Auto ? [Mode.Amd, Mode.Nvidia, Mode.Intel] :
                requested == Mode.Cpu ? [] : [requested];
            foreach (var mode in candidates)
            {
                progress(0, "检测 GPU");
                try
                {
                    await Media.Encode(Arguments(clip, mode, null), _ => { }, ct);
                    selected = mode;
                    break;
                }
                catch (InvalidDataException) { /* Driver missing or five simultaneous sessions unsupported. */ }
            }
            selected ??= Mode.Cpu;
        }

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var temp = Path.Combine(root, $".byd-{Guid.NewGuid():N}.partial");
            Directory.CreateDirectory(temp);
            try
            {
                progress(0, Encoder);
                await Media.Encode(Arguments(clip, selected.Value, temp),
                    seconds => progress(Math.Clamp(seconds / clip.Seconds, 0, .99), Encoder), ct);
                progress(.99, "校验输出");
                foreach (var v in Views)
                {
                    var result = await Media.Inspect(Path.Combine(temp,v.Name),ct);
                    if (result.Width != v.W || result.Height != v.H ||
                        result.Seconds <= 0 || Math.Abs(result.Seconds - clip.Seconds) > .15 ||
                        (clip.Frames > 0 && result.Frames != clip.Frames) ||
                        (clip.AudioIndex >= 0 && result.AudioIndex < 0))
                        throw new InvalidDataException($"{v.Name} 输出尺寸、时长、帧数或音频不符");
                }
                ct.ThrowIfCancellationRequested();
                var basePath = Path.Combine(root, Path.GetFileNameWithoutExtension(clip.Path) + "_split");
                for (int n = 1; ; n++)
                {
                    string dest = n == 1 ? basePath : $"{basePath} ({n})";
                    if (Directory.Exists(dest) || File.Exists(dest)) continue;
                    try { Directory.Move(temp, dest); return dest; }
                    catch (IOException) when (Directory.Exists(dest) || File.Exists(dest)) { }
                }
            }
            catch (InvalidDataException ex) when (selected != Mode.Cpu && Regex.IsMatch(ex.Message,
                @"h264_(amf|nvenc|qsv)|encoder|编码器|输出尺寸", RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(ex.Message, "space|permission|write error", RegexOptions.IgnoreCase))
            {
                selected = Mode.Cpu;
            }
            finally
            {
                // Only remove the five known outputs in our unique staging folder.
                if (Directory.Exists(temp))
                {
                    foreach (var v in Views) File.Delete(Path.Combine(temp,v.Name));
                    Directory.Delete(temp);
                }
            }
        }
    }
}
