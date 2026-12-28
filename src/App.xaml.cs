using System.IO;
using System.Windows;

namespace BydCrop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() is not ("--batch" or "--inspect"))
        {
            LoadLanguage();
            new MainWindow(e.Args).Show();
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try { Shutdown(await Batch(e.Args)); }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); Shutdown(1); }
    }

    // Uses exactly the same discovery, probe, encoder selection and validation as the desktop UI.
    private static async Task<int> Batch(string[] args)
    {
        bool inspect = args[0] == "--inspect";
        Mode mode = Mode.Auto;
        if (inspect ? args.Length < 2 : args.Length < 4 || !Enum.TryParse(args[1], true, out mode) || !Enum.IsDefined(mode))
            throw new ArgumentException("--inspect <inputs...> | --batch Auto|Amd|Nvidia|Intel|Cpu <output folder> <inputs...>");
        var five = ExportOptions.All(VideoLayout.Five);
        var quad = ExportOptions.All(VideoLayout.Quad);
        int first = inspect ? 1 : 3;
        while (first < args.Length && args[first].StartsWith("--"))
        {
            var arg = args[first++];
            if (arg == "--") break;
            if (arg.StartsWith("--five="))
                five = five with { Mask = ExportOptions.ParseMask(five.Layout, arg[7..]) };
            else if (arg.StartsWith("--quad="))
                quad = quad with { Mask = ExportOptions.ParseMask(quad.Layout, arg[7..]) };
            else if (arg == "--bar") five = five with { StatusBar = true };
            else if (arg == "--wide=fit") five = five with { Framing = Framing.Fit };
            else if (arg == "--wide=stretch") five = five with { Framing = Framing.Stretch };
            else if (arg == "--wide=fill") five = five with { Framing = Framing.Fill };
            else throw new ArgumentException($"未知选项 {arg}");
        }
        if (first == args.Length) throw new ArgumentException("请指定输入文件或目录");
        var splitter = new Splitter(mode);
        int completed = 0, errors = 0;
        foreach (var path in Splitter.Files(args.Skip(first), CancellationToken.None))
        {
            try
            {
                var clip = await Media.Inspect(path, CancellationToken.None);
                if (!clip.Supported) { Console.WriteLine($"SKIP {clip.SkipReason} {path}"); continue; }
                var options = clip.Layout == VideoLayout.Five ? five : quad;
                if (options.Count == 0) { Console.WriteLine($"SKIP 未选择视角 {path}"); continue; }
                if (inspect) Console.WriteLine($"MATCH {clip.Layout!.Views.Count} {clip.Size} {path}");
                else
                {
                    var result = await splitter.Split(clip, options, Path.GetFullPath(args[2]), (_,_) => { }, CancellationToken.None);
                    Console.WriteLine($"OK {options.Count} {result.Encoder} {result.Directory}");
                }
                completed++;
            }
            catch (Exception ex) { Console.Error.WriteLine($"{path}: {ex.Message}"); errors++; }
        }
        return errors == 0 && completed > 0 ? 0 : 1;
    }
}
