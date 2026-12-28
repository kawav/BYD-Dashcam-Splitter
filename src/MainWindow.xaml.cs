using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace BydCrop;

// All members keep the same immutable snapshot. Editing a row never changes its peers.
internal sealed record SyncBatch(Job Source, ExportOptions Snapshot);

internal class Job(string path, Clip? clip, string? error) : INotifyPropertyChanged
{
    public Clip? Clip => clip;
    public string Path => path;
    public string Name => System.IO.Path.GetFileName(path);
    public string? Output { get; set; }
    public ExportOptions? Options { get; private set; } = clip?.Supported == true ? ExportOptions.All(clip.Layout!) : null;
    public bool Editable => Options != null && Output == null;
    public bool Pending => Editable && Options!.Count > 0;

    public SyncBatch? Batch { get; private set; }
    public bool Highlighted { get; private set; }
    public bool Modified => Batch != null && Options != Batch.Snapshot;
    public string Badge => Batch == null ? "" :
        Batch.Source == this ? Modified ? L("来源已修改", "Source edited") : L("配置来源", "Source") :
        Modified ? L("已修改", "Edited") : Batch.Source.Modified ? L("上次同步", "Last sync") : L("已同步", "Synced");
    public string Accent => Batch == null ? "Transparent" :
        Modified ? "#AB5808" : Batch.Source == this ? "#1E5CC1" : "#087557";
    public string BadgeBackground => Modified ? "#FFF1DC" : Batch?.Source == this ? "#E0EBFF" : "#DEF6EB";
    public string[] Tags { get; private set; } = [];
    public string Tooltip => Options == null ? Detail : string.Join("\n", new[]
    {
        Detail,
        Batch == null ? null : L($"配置来源 · {Batch.Source.Name}", $"Source · {Batch.Source.Name}"),
        Options.Count == 0 ? L("未选择视角，将跳过", "No views selected. This recording will be skipped.") :
            string.Join("、", Options.Layout.Views.Where((v,i) => Options.Includes(i)).Select(v => v.Label)),
        Options.HasAux ? $"{L("副视角", "Secondary views")} · {FrameLabel} · {(Options.StatusBar ? L("带状态栏", "With status bar") : L("无状态栏", "No status bar"))}" : null
    }.Where(line => line != null));

    private string FrameLabel => Options?.Framing == Framing.Stretch ? L("16:9 拉伸", "16:9 stretch") : L("原始尺寸", "Original size");

    private void BuildTags()
    {
        Tags = [];
        if (Options is not { Count: > 0 } o) return;
        if (Batch == null && o == ExportOptions.All(o.Layout)) return;
        var labels = Enumerable.Range(0, o.Layout.Views.Count).Where(o.Includes)
            .Select(i => (i + 1).ToString("00")).ToList();
        if (o.HasAux && o.Framing != Framing.Original) labels.Add(FrameLabel);
        if (o.HasAux && o.StatusBar) labels.Add(L("状态栏", "Status bar"));
        Tags = labels.ToArray();
    }

    public void SetBatch(SyncBatch? batch)
    {
        Batch = batch;
        Highlighted = batch != null && batch.Source != this;
        if (batch != null && batch.Source != this) Configure(batch.Snapshot);
        else
        {
            BuildTags();
            Notify();
        }
    }

    public void ClearHighlight(SyncBatch batch)
    {
        if (!ReferenceEquals(Batch, batch) || !Highlighted) return;
        Highlighted = false;
        PropertyChanged?.Invoke(this, new(nameof(Highlighted)));
    }

    public void Notify() => PropertyChanged?.Invoke(this, new(null));

    private static string Describe(Clip clip, ExportOptions options) =>
        $"{options.Layout.Title}  ·  {options.Count}/{options.Layout.Views.Count} {L("视角", "views")}  ·  {TimeSpan.FromSeconds(clip.Seconds):hh\\:mm\\:ss}  ·  {(clip.AudioIndex < 0 ? L("无音频", "No audio") : L("含音频", "Audio"))}";
    public void Configure(ExportOptions options)
    {
        if (!Editable || options.Layout != clip!.Layout) return;
        Options = options;
        BuildTags();
        Update(Pending ? "待处理" : "未选择", Describe(clip, options), Pending ? "#45678C" : "#925B12");
    }
    public string State { get; private set; } = error == null ? "待处理" : "已跳过";
    public string StateLabel => !English ? State : State switch
    {
        "待处理" => "Pending", "未选择" => "No views", "已跳过" => "Skipped",
        "已完成" => "Done", "已取消" => "Cancelled", "失败" => "Failed", _ => State
    };

    private string? completedEncoder;
    private double elapsed;
    public void Complete(string directory, string encoder, double seconds)
    {
        Output = directory;
        completedEncoder = encoder;
        elapsed = seconds;
        Update("已完成", CompletedInfo(), "#097662", directory);
    }

    private string CompletedInfo()
    {
        string? encoder = completedEncoder is "CPU（GPU 不可用）" or "CPU (GPU unavailable)"
            ? L("CPU（GPU 不可用）", "CPU (GPU unavailable)") : completedEncoder;
        return $"{Options!.Layout.Title}  ·  {encoder}  ·  " +
            L($"{Options.Count} 个文件  ·  {elapsed:F1} 秒", $"Files {Options.Count}  ·  {elapsed:F1} s");
    }

    public void RefreshLanguage()
    {
        BuildTags();
        if (Clip?.SkipReason is string reason)
        {
            Info = reason;
            Detail = $"{Path}\n{reason}";
        }
        else if (Output != null) Info = CompletedInfo();
        else if (Options != null && State != "失败")
            Info = State == "已取消" ? L("可重新开始", "Ready to retry") : Describe(Clip!, Options);
        Notify();
    }

    public string Detail { get; private set; } = error == null ? path : $"{path}\n{error}";
    public string Info { get; private set; } = error ?? (clip?.Supported == true ?
        Describe(clip, ExportOptions.All(clip.Layout!)) : "");
    public string Color { get; private set; } = error == null ? "#45678C" : "#925B12";
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(string state, string info, string color, string? detail = null)
    {
        State = state;
        Info = info;
        Color = color;
        Detail = detail ?? path;
        Notify();
    }
}

public partial class MainWindow : Window
{
    private readonly ObservableCollection<Job> jobs = [];
    private CancellationTokenSource? operation, preview;
    private string? outputRoot;
    private bool closing;

    public MainWindow(string[] args)
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Queue.ItemsSource = jobs;
        Refresh();
        Loaded += async (_,_) => { if (args.Length > 0) await Import(args); };
    }

    private void Refresh()
    {
        bool free = operation == null;
        int pending = jobs.Count(j => j.Pending);
        Count.Text = L($"{jobs.Count} 个文件  ·  {pending} 待处理", $"Files {jobs.Count}  ·  Pending {pending}");
        Empty.Visibility = jobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LanguageButton.IsEnabled = free;
        Empty.IsEnabled = ImportButtons.IsEnabled = Settings.IsEnabled = free;
        Clear.IsEnabled = free && jobs.Count > 0;
        Start.IsEnabled = !free || pending > 0;
        Start.Content = free ? jobs.Any(j => j.State == "失败") ? L("重试未完成", "Retry unfinished") : L("开始拆分", "Start") : L("取消任务", "Cancel");
        Open.IsEnabled = jobs.Any(j => j.Output != null);
        RefreshOptions();
    }

    private void ToggleLanguage(object sender, RoutedEventArgs e)
    {
        if (operation != null) return;
        bool saved = SwitchLanguage();
        foreach (var item in jobs) item.RefreshLanguage();
        if (Current?.Options is { } options)
            foreach (CheckBox box in Overlay.Children) box.Content = options.Layout.Views[(int)box.Tag].Label;
        if (outputRoot == null) Folder.Text = L("原视频旁的独立文件夹", "Separate folder beside each source");
        Refresh();
        if (jobs.Any(j => j.Output != null) && !jobs.Any(j => j.Pending))
        {
            int complete = jobs.Count(j => j.Output != null);
            int generated = jobs.Where(j => j.Output != null).Sum(j => j.Options!.Count);
            Status(L($"完成 {complete} 段，生成 {generated} 个文件", $"Completed {complete}  ·  Files created {generated}") + SkippedText(), 1);
        }
        else Summarize();
        if (!saved) Status(L("语言已切换，无法保存偏好", "Language changed for this session only."));
    }

    private void Status(string message, double fraction = 0)
    {
        Summary.Text = message;
        Summary.ToolTip = message;
        Bar.Value = Math.Clamp(fraction,0,1);
        Percentage.Text = $"{Math.Floor(Bar.Value * 100)}%";
    }

    private void Done()
    {
        operation?.Dispose();
        operation = null;
        Bar.IsIndeterminate = false;
        Refresh();
        if (closing) Close();
    }

    private async Task Import(string[] paths)
    {
        if (operation != null) return;
        operation = new();
        var ct = operation.Token;
        Refresh();
        Bar.IsIndeterminate = true;
        Status(L("正在查找 MP4 文件…", "Finding MP4 files…"));
        try
        {
            var known = jobs.Select(j => j.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var files = await Task.Run(() => Splitter.Files(paths, ct).Where(known.Add).ToArray(), ct);
            if (files.Length == 0) { Status(L("没有找到新的 MP4 文件，重复项已忽略", "No new MP4 files. Duplicates skipped.")); return; }
            int scanned = 0;
            // Limit concurrent probes; imported items stay in the original order.
            foreach (var batch in files.Chunk(4))
            {
                ct.ThrowIfCancellationRequested();
                var results = await Task.WhenAll(batch.Select(async path =>
                {
                    try
                    {
                        var c = await Media.Inspect(path, ct);
                        return new Job(path, c, c.SkipReason);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        return new Job(path, null, ex.Message);
                    }
                }));
                foreach (var job in results) jobs.Add(job);
                scanned += results.Length;
                Status(L($"正在识别视频  {scanned} / {files.Length}", $"Scanning  {scanned} / {files.Length}"));
                if (Queue.SelectedItem is not Job { Pending: true } && results.FirstOrDefault(j => j.Pending) is Job first)
                {
                    Queue.SelectedItem = first;
                    Queue.ScrollIntoView(first);
                }
                Refresh();
            }
            Summarize();
        }
        catch (OperationCanceledException) { Status(L("已取消导入，保留已识别的任务", "Import cancelled. Scanned entries kept.")); }
        catch (Exception ex) { Status(L("导入失败  ·  ", "Import failed  ·  ") + ex.Message); }
        finally { Done(); }
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        if (operation != null)
        {
            Start.IsEnabled = false;
            operation.Cancel();
            Status(L("正在取消…", "Cancelling…"), Bar.Value);
            return;
        }
        var pending = jobs.Where(j => j.Pending).ToList();
        if (pending.Count == 0) return;
        operation = new();
        var ct = operation.Token;
        var splitter = new Splitter((Mode)Encoder.SelectedIndex);
        Refresh();
        int complete = 0, failed = 0, generated = 0;
        try
        {
            foreach (var job in pending)
            {
                if (ct.IsCancellationRequested) break;
                Queue.SelectedItem = job;
                Queue.ScrollIntoView(job);
                var timer = Stopwatch.StartNew();
                var clip = job.Clip!;
                var options = job.Options!;
                var layout = options.Layout;
                int index = complete + failed;
                bool active = true;
                void Report(double fraction, string encoder)
                {
                    if (!active || ct.IsCancellationRequested) return;
                    double speed = fraction * clip.Seconds / Math.Max(timer.Elapsed.TotalSeconds, .1);
                    string eta = fraction > .02 && fraction < .99 ?
                        L($"  ·  {speed:F1}×  ·  本段剩余约 {Math.Ceiling((1-fraction)*clip.Seconds/speed)} 秒", $"  ·  {speed:F1}×  ·  ~{Math.Ceiling((1-fraction)*clip.Seconds/speed)} s left") : "";
                    job.Update($"{Math.Floor(fraction * 100)}%", $"{layout.Title}  ·  {encoder}", "#175EC4");
                    Status(L($"第 {index+1} / {pending.Count} 段  ·  {encoder}{eta}", $"Video {index+1} / {pending.Count}  ·  {encoder}{eta}"), (index + fraction) / pending.Count);
                }
                try
                {
                    Report(0, L("准备拆分", "Preparing"));
                    var result = await splitter.Split(clip,options,outputRoot,
                        (value,label) => Dispatcher.InvokeAsync(() => Report(value,label)),ct);
                    generated += options.Count;
                    job.Complete(result.Directory, result.Encoder, timer.Elapsed.TotalSeconds);
                    complete++;
                    Refresh();
                }
                catch (OperationCanceledException)
                {
                    job.Update("已取消",L("可重新开始", "Ready to retry"),"#85550F");
                    break;
                }
                catch (Exception ex)
                {
                    job.Update("失败",ex.Message,"#BF3434",ex.Message);
                    failed++;
                }
                finally { active = false; }
            }
            Status((ct.IsCancellationRequested ? L("已取消  ·  ", "Cancelled  ·  ") : "") +
                L($"完成 {complete} 段，生成 {generated} 个文件", $"Completed {complete}  ·  Files created {generated}") + SkippedText() + (failed > 0 ? L($"  ·  {failed} 段失败，可重试", $"  ·  Failed {failed}, retry available") : ""),
                (double)(complete + failed) / pending.Count);
        }
        finally { Done(); }
    }

    private async void SelectClip(object sender, SelectionChangedEventArgs e)
    {
        preview?.Cancel();
        Frame.Source = null;
        Preview.Visibility = Visibility.Collapsed;
        Placeholder.Visibility = Visibility.Visible;
        Overlay.Children.Clear();
        RefreshOptions();
        if (Queue.SelectedItem is not Job { Options: { } options, Clip: { } clip }) return;
        Placeholder.Visibility = Visibility.Collapsed;
        Preview.Visibility = Visibility.Visible;
        var layout = options.Layout;
        Overlay.Width = layout.Width;
        Overlay.Height = layout.Height;
        for (int i = 0; i < layout.Views.Count; i++)
        {
            var view = layout.Views[i];
            var choice = new CheckBox
            {
                Width = view.W, Height = view.H, Style = (Style)FindResource("ViewChoice"),
                Content = view.Label, Tag = i, IsChecked = options.Includes(i),
                FontSize = layout == VideoLayout.Quad ? 82 : 94
            };
            choice.Click += ToggleView;
            Canvas.SetLeft(choice, view.X);
            Canvas.SetTop(choice, view.Y);
            Overlay.Children.Add(choice);
        }
        using var current = new CancellationTokenSource();
        preview = current;
        try
        {
            byte[] data = await Media.Preview(clip.Path, current.Token);
            if (current.IsCancellationRequested) return;
            using var stream = new MemoryStream(data);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            Frame.Source = image;
        }
        catch (Exception) when (current.IsCancellationRequested) { }
        catch (Exception) { PreviewLabel.Text = L("无法预览", "Preview unavailable"); }
        finally { if (preview == current) preview = null; }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        preview?.Cancel();
        if (operation == null) return;
        e.Cancel = true;
        closing = true;
        operation.Cancel();
    }

    private async void Videos(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = L("MP4 视频|*.mp4", "MP4 videos|*.mp4"), Multiselect = true, Title = L("添加五向或 EVT 四宫格视频", "Add five-view or EVT recordings") };
        if (dialog.ShowDialog(this) == true) await Import(dialog.FileNames);
    }
    private void EmptyClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => Videos(sender,e);
    private async void Folders(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("添加文件夹（包含子目录）", "Add folders including subfolders"), Multiselect = true };
        if (dialog.ShowDialog(this) == true) await Import(dialog.FolderNames);
    }
    private void OnDrag(object sender, DragEventArgs e)
    {
        e.Effects = operation == null && e.Data.GetDataPresent(DataFormats.FileDrop) ?
            DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) await Import(paths);
    }
    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("选择保存位置", "Select output folder") };
        if (dialog.ShowDialog(this) == true) Folder.ToolTip = Folder.Text = outputRoot = dialog.FolderName;
    }
    private void ResetFolder(object sender, RoutedEventArgs e)
    {
        outputRoot = null;
        Folder.Text = L("原视频旁的独立文件夹", "Separate folder beside each source");
        Folder.ToolTip = null;
    }
    private void ShowOutput(object sender, RoutedEventArgs e)
    {
        var dest = (Queue.SelectedItem as Job)?.Output ?? jobs.LastOrDefault(j => j.Output != null)?.Output;
        if (!Directory.Exists(dest)) { Status(L("找不到输出目录", "Output folder not found")); return; }
        try { Process.Start(new ProcessStartInfo(dest) { UseShellExecute = true }); }
        catch (Exception ex) { Status(ex.Message); }
    }
    private void Remove(object sender, RoutedEventArgs e)
    {
        if (operation != null || sender is not Button { DataContext: Job job }) return;
        jobs.Remove(job);
        if (job.Batch is { } batch && batch.Source == job)
            foreach (var peer in jobs.Where(j => ReferenceEquals(j.Batch, batch))) peer.SetBatch(null);
        Refresh();
        Summarize();
    }
    private void ClearAll(object sender, RoutedEventArgs e)
    {
        jobs.Clear();
        Refresh();
        Status(L("等待添加视频", "Ready to add videos"));
    }
}
