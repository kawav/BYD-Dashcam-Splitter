using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace BydCrop;

internal sealed record Clip(string Path, int Width, int Height, double Seconds,
    int Frames, int AudioIndex, string AudioCodec, bool Rotated, VideoLayout? Layout)
{
    public bool Supported => Layout != null && !Rotated && Seconds > 0;
    public string? SkipReason => Rotated ? L("不支持旋转视频", "Rotated video is not supported") : Seconds <= 0 ? L("无法读取时长", "Cannot read duration") :
        Layout != null ? null : (Width, Height) == (1920, 1080) ? L("未识别出 EVT 四宫格标识", "No EVT 2×2 signature") : L($"{Size}  ·  不支持的布局", $"{Size}  ·  Unsupported layout");
    public string Size => $"{Width}×{Height}";
}

internal static class Media
{
    internal static string Tool(string name) =>
        Path.Combine(AppContext.BaseDirectory, "tools", name + ".exe");

    private static async Task Run(string name, IEnumerable<string> args, CancellationToken ct,
        Func<Stream,Task> read)
    {
        ct.ThrowIfCancellationRequested();
        string file = Tool(name);
        if (!File.Exists(file)) throw new FileNotFoundException(L($"缺少 tools\\{name}.exe，请完整解压便携包。", $"Missing tools\\{name}.exe. Extract the entire ZIP."));
        using var process = new Process
        {
            StartInfo = new(file)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = AppContext.BaseDirectory
            }
        };
        foreach (string arg in args) process.StartInfo.ArgumentList.Add(arg);
        process.Start();
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        using var cancel = ct.Register(Stop);
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            await read(process.StandardOutput.BaseStream).ConfigureAwait(false);
            await process.WaitForExitAsync().ConfigureAwait(false);
        }
        finally
        {
            Stop();
            await process.WaitForExitAsync().ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }
        string error = (await errors).Trim();
        if (process.ExitCode != 0)
            throw new InvalidDataException(error.Length == 0 ? L($"{name} 返回 {process.ExitCode}", $"{name} exited with code {process.ExitCode}") :
                error[..Math.Min(error.Length, 1200)]);
    }

    private static async Task<byte[]> Capture(string tool, string[] args, CancellationToken ct)
    {
        using var data = new MemoryStream();
        await Run(tool, args, ct, stream => stream.CopyToAsync(data)).ConfigureAwait(false);
        return data.ToArray();
    }

    public static Task<byte[]> Preview(string path, CancellationToken ct) =>
        Capture("ffmpeg", ["-nostdin", "-v", "error", "-i", path, "-map", "0:v:0",
            "-frames:v", "1", "-vf", "scale=1320:-1", "-f", "image2pipe", "-c:v", "mjpeg", "-"], ct);

    public static Task<byte[]> PreviewOutput(string path, ExportPlan plan, CancellationToken ct) =>
        Capture("ffmpeg", ["-nostdin", "-v", "error", "-i", path, "-filter_complex", plan.Graph,
            "-map", plan.Outputs.Single().Label, "-frames:v", "1", "-an", "-f", "image2pipe", "-c:v", "png", "-"], ct);

    public static async Task<Clip> Inspect(string path, CancellationToken ct)
    {
        var bytes = await Capture("ffprobe", ["-v", "error", "-show_streams", "-show_format",
            "-of", "json", path], ct).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(bytes);
        var streams = doc.RootElement.GetProperty("streams").EnumerateArray().ToArray();
        static string Field(JsonElement s, string key) =>
            s.ValueKind == JsonValueKind.Object && s.TryGetProperty(key, out var value) ? value.ToString() : "";
        static int Number(JsonElement s, string key) => int.TryParse(Field(s,key), out int n) ? n : 0;
        var videos = streams.Where(s => Field(s, "codec_type") == "video").ToList();
        if (videos.Count != 1) throw new InvalidDataException(L("需要恰好一条拼接视频流", "Expected one composite video stream"));
        var video = videos[0];
        var audio = streams.FirstOrDefault(s => Field(s, "codec_type") == "audio" &&
            Number(s, "channels") > 0 && Field(s,"codec_name").Length > 0);
        bool rotated = video.TryGetProperty("side_data_list", out var side) &&
            side.EnumerateArray().Any(item => Number(item,"rotation") != 0);
        if (!double.TryParse(Field(video,"duration"), CultureInfo.InvariantCulture, out double seconds))
            double.TryParse(Field(doc.RootElement.GetProperty("format"),"duration"),
                CultureInfo.InvariantCulture, out seconds);
        int width = Number(video,"width"), height = Number(video,"height");
        // Keep renamed original EVT files recognizable without accepting all 1080p MP4s.
        bool recorderMetadata = doc.RootElement.GetProperty("format").TryGetProperty("tags", out var tags)
            && Field(tags, "major_brand") == "mp42" && Field(tags, "com.android.version") != ""
            && video.TryGetProperty("tags", out var videoTags) && Field(videoTags, "handler_name") == "VideoHandle"
            && Field(video, "codec_name") == "h264" && Field(video, "time_base") == "1/90000"
            && seconds > 0 && Math.Abs(Number(video, "nb_frames") / seconds - 30) < 0.5;
        return new(path, width, height, seconds,
            Number(video,"nb_frames"), audio.ValueKind == JsonValueKind.Undefined ? -1 : Number(audio,"index"),
            Field(audio,"codec_name"), rotated, VideoLayout.Detect(path, width, height, recorderMetadata));
    }

    public static Task Encode(IEnumerable<string> args, Action<double> progress, CancellationToken ct) =>
        Run("ffmpeg", args, ct, async stream =>
        {
            using var reader = new StreamReader(stream);
            while (await reader.ReadLineAsync().ConfigureAwait(false) is string line)
                if (line.StartsWith("out_time_us=") && long.TryParse(line.AsSpan(12), out long us))
                    progress(us / 1_000_000d);
        });
}
