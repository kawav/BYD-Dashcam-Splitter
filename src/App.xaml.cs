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
        var splitter = new Splitter(mode);
        int completed = 0, errors = 0;
        foreach (var path in Splitter.Files(args.Skip(inspect ? 1 : 3), CancellationToken.None))
        {
            try
            {
                var clip = await Media.Inspect(path, CancellationToken.None);
                if (!clip.Supported) { Console.WriteLine($"SKIP {clip.SkipReason} {path}"); continue; }
                if (inspect) Console.WriteLine($"MATCH {clip.Layout!.Views.Count} {clip.Size} {path}");
                else
                {
                    var result = await splitter.Split(clip, Path.GetFullPath(args[2]), (_,_) => { }, CancellationToken.None);
                    Console.WriteLine($"OK {clip.Layout!.Views.Count} {result.Encoder} {result.Directory}");
                }
                completed++;
            }
            catch (Exception ex) { Console.Error.WriteLine($"{path}: {ex.Message}"); errors++; }
        }
        return errors == 0 && completed > 0 ? 0 : 1;
    }
}
