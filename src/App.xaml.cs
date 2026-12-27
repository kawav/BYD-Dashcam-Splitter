using System.IO;
using System.Windows;

namespace BydCrop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.FirstOrDefault() != "--batch")
        {
            new MainWindow(e.Args).Show();
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try { Shutdown(await Batch(e.Args)); }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); Shutdown(1); }
    }

    // Uses exactly the same discovery, probe, encoder selection and validation as the desktop UI.
    private static async Task<int> Batch(string[] args)
    {
        if (args.Length < 4 || !Enum.TryParse<Mode>(args[1], true, out var mode) || !Enum.IsDefined(mode))
            throw new ArgumentException("--batch Auto|Amd|Nvidia|Intel|Cpu <output folder> <files or directories...>");
        var splitter = new Splitter(mode);
        int completed = 0, errors = 0;
        foreach (var path in Splitter.Files(args.Skip(3), CancellationToken.None))
        {
            try
            {
                var clip = await Media.Inspect(path, CancellationToken.None);
                if (!clip.Supported) { Console.WriteLine($"SKIP {clip.Size} {path}"); continue; }
                var dest = await splitter.Split(clip, Path.GetFullPath(args[2]), (_,_) => { }, CancellationToken.None);
                Console.WriteLine($"OK {splitter.Encoder} {dest}");
                completed++;
            }
            catch (Exception ex) { Console.Error.WriteLine($"{path}: {ex.Message}"); errors++; }
        }
        return errors == 0 && completed > 0 ? 0 : 1;
    }
}
