using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace BydCrop;

internal class Job(string path, Clip? clip, string? error) : INotifyPropertyChanged
{
    public Clip? Clip => clip;
    public string Path => path;
    public string Name => System.IO.Path.GetFileName(path);
    public string? Output { get; set; }
    public ExportOptions? Options { get; private set; } = clip?.Supported == true ? ExportOptions.All(clip.Layout!) : null;
    public bool Editable => Options != null && Output == null;
    public bool Pending => Editable && Options!.Count > 0;

    private static string Describe(Clip clip, ExportOptions options) =>
        $"{options.Layout.Title}  ·  {options.Count}/{options.Layout.Views.Count} 视角  ·  {TimeSpan.FromSeconds(clip.Seconds):hh\\:mm\\:ss}  ·  {(clip.AudioIndex < 0 ? "无音频" : "含音频")}";
    public void Configure(ExportOptions options)
    {
        if (!Editable || options.Layout != clip!.Layout) return;
        Options = options;
        Update(Pending ? "待处理" : "未选择", Describe(clip, options), Pending ? "#45678C" : "#925B12");
    }
    public string State { get; private set; } = error == null ? "待处理" : "已跳过";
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
        PropertyChanged?.Invoke(this, new(null));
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
        Count.Text = $"{jobs.Count} 个文件  ·  {pending} 待处理";
        Empty.Visibility = jobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.IsEnabled = ImportButtons.IsEnabled = Settings.IsEnabled = free;
        Clear.IsEnabled = free && jobs.Count > 0;
        Start.IsEnabled = !free || pending > 0;
        Start.Content = free ? jobs.Any(j => j.State == "失败") ? "重试未完成" : "开始拆分" : "取消任务";
        Open.IsEnabled = jobs.Any(j => j.Output != null);
        RefreshOptions();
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
        Status("正在查找 MP4 文件…");
        try
        {
            var known = jobs.Select(j => j.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var files = await Task.Run(() => Splitter.Files(paths, ct).Where(known.Add).ToArray(), ct);
            if (files.Length == 0) { Status("没有找到新的 MP4 文件，重复项已忽略"); return; }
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
                Status($"正在识别视频  {scanned} / {files.Length}");
                if (Queue.SelectedItem is not Job { Pending: true } && results.FirstOrDefault(j => j.Pending) is Job first)
                {
                    Queue.SelectedItem = first;
                    Queue.ScrollIntoView(first);
                }
                Refresh();
            }
            Summarize();
        }
        catch (OperationCanceledException) { Status("已取消导入，保留已识别的任务"); }
        catch (Exception ex) { Status("导入失败  ·  " + ex.Message); }
        finally { Done(); }
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        if (operation != null)
        {
            Start.IsEnabled = false;
            operation.Cancel();
            Status("正在取消…", Bar.Value);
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
                        $"  ·  {speed:F1}×  ·  本段剩余约 {Math.Ceiling((1-fraction)*clip.Seconds/speed)} 秒" : "";
                    job.Update($"{Math.Floor(fraction * 100)}%", $"{layout.Title}  ·  {encoder}", "#175EC4");
                    Status($"第 {index+1} / {pending.Count} 段  ·  {encoder}{eta}", (index + fraction) / pending.Count);
                }
                try
                {
                    Report(0, "准备拆分");
                    var result = await splitter.Split(clip,options,outputRoot,
                        (value,label) => Dispatcher.InvokeAsync(() => Report(value,label)),ct);
                    job.Output = result.Directory;
                    generated += options.Count;
                    job.Update("已完成",$"{layout.Title}  ·  {result.Encoder}  ·  {options.Count} 个文件  ·  {timer.Elapsed.TotalSeconds:F1} 秒",
                        "#097662",job.Output);
                    complete++;
                    Refresh();
                }
                catch (OperationCanceledException)
                {
                    job.Update("已取消","可重新开始","#85550F");
                    break;
                }
                catch (Exception ex)
                {
                    job.Update("失败",ex.Message,"#BF3434",ex.Message);
                    failed++;
                }
                finally { active = false; }
            }
            Status((ct.IsCancellationRequested ? "已取消  ·  " : "") +
                $"完成 {complete} 段，生成 {generated} 个文件" + SkippedText() + (failed > 0 ? $"  ·  {failed} 段失败，可重试" : ""),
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
        catch (Exception) { PreviewLabel.Text = "无法预览"; }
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
        var dialog = new OpenFileDialog { Filter = "MP4 视频|*.mp4", Multiselect = true, Title = "添加五向或 EVT 四宫格视频" };
        if (dialog.ShowDialog(this) == true) await Import(dialog.FileNames);
    }
    private void EmptyClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => Videos(sender,e);
    private async void Folders(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "添加文件夹（包含子目录）", Multiselect = true };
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
        var dialog = new OpenFolderDialog { Title = "选择保存位置" };
        if (dialog.ShowDialog(this) == true) Folder.ToolTip = Folder.Text = outputRoot = dialog.FolderName;
    }
    private void ResetFolder(object sender, RoutedEventArgs e)
    {
        outputRoot = null;
        Folder.Text = "原视频旁的独立文件夹";
        Folder.ToolTip = null;
    }
    private void ShowOutput(object sender, RoutedEventArgs e)
    {
        var dest = (Queue.SelectedItem as Job)?.Output ?? jobs.LastOrDefault(j => j.Output != null)?.Output;
        if (!Directory.Exists(dest)) { Status("找不到输出目录"); return; }
        try { Process.Start(new ProcessStartInfo(dest) { UseShellExecute = true }); }
        catch (Exception ex) { Status(ex.Message); }
    }
    private void Remove(object sender, RoutedEventArgs e)
    {
        if (operation != null || sender is not Button { DataContext: Job job }) return;
        jobs.Remove(job);
        Refresh();
        Summarize();
    }
    private void ClearAll(object sender, RoutedEventArgs e)
    {
        jobs.Clear();
        Refresh();
        Status("等待添加视频");
    }
}
