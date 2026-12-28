using System.Windows;
using System.Windows.Controls;

namespace BydCrop;

public partial class MainWindow
{
    private Job? Current => Queue.SelectedItem as Job;
    private string SkippedText()
    {
        int count = jobs.Count(j => !j.Pending && j.Output == null);
        return count > 0 ? L($"  ·  跳过 {count} 段", $"  ·  Skipped {count}") : "";
    }

    private void Summarize(string prefix = "")
    {
        if (jobs.Count == 0) { Status(L("等待添加视频", "Ready to add videos")); return; }
        var pending = jobs.Where(j => j.Pending).ToList();
        int quad = pending.Count(j => j.Options!.Layout == VideoLayout.Quad);
        int expected = pending.Sum(j => j.Options!.Count);
        Status(prefix + L($"五向 {pending.Count - quad} 段  ·  四宫格 {quad} 段  ·  预计生成 {expected} 个文件", $"Five-view {pending.Count - quad}  ·  EVT {quad}  ·  Expected files {expected}") + SkippedText());
    }

    private void RefreshOptions()
    {
        if (Current is not Job { Options: { } options } job)
        {
            ViewTools.Visibility = Visibility.Collapsed;
            PreviewLabel.Text = L("自动识别布局", "Auto-detect layout");
            LayoutHint.Text = L("点选任务后，可在画面上勾选需要的视角", "Select a recording, then click a view to include it");
            return;
        }
        var layout = options.Layout;
        PreviewLabel.Text = L($"{layout.Title}   ·   已选 {options.Count} / {layout.Views.Count}", $"{layout.Title}   ·   {options.Count} / {layout.Views.Count} selected");
        LayoutHint.Text = options.Count == 0 ? L("未选视角，此任务将跳过。点击画面重新选择。", "No views selected. Click a view to include this recording.") : layout.Description;
        ViewTools.Visibility = Visibility.Visible;
        ViewTools.IsEnabled = Overlay.IsEnabled = operation == null && job.Editable;
        ShowPreview.IsEnabled = options.Count > 0;
        ApplyButton.IsEnabled = jobs.Any(j => j != job && j.Editable && j.Options?.Layout == layout);
        foreach (CheckBox box in Overlay.Children) box.IsChecked = options.Includes((int)box.Tag);
        AuxCard.Visibility = layout == VideoLayout.Five ? Visibility.Visible : Visibility.Collapsed;
        AuxCard.IsEnabled = options.HasAux;
        Wide.IsChecked = options.Framing == Framing.Stretch;
        Strip.IsChecked = options.StatusBar;
        AuxSize.Text = !options.HasAux ? L("未选副视角", "No secondary views") : options.Framing != Framing.Original ?
            "1920 × 1080" : options.StatusBar ? "800 × 580" : "800 × 540";
    }

    private void Change(Func<ExportOptions,ExportOptions> update)
    {
        if (operation != null || Current is not Job { Editable: true, Options: { } options } job) return;
        var changed = update(options);
        if (changed == options) return;
        job.Configure(changed);
        bool source = job.Batch?.Source == job;
        if (source)
            foreach (var peer in jobs.Where(j => j != job && ReferenceEquals(j.Batch, job.Batch))) peer.Notify();
        Refresh();
        Summarize(source && job.Modified ? L("来源已修改，需重新应用  ·  ", "Source changed. Apply again.  ·  ") : "");
    }

    private void SelectAll(object sender, RoutedEventArgs e) =>
        Change(o => o with { Mask = ExportOptions.All(o.Layout).Mask });

    private void Invert(object sender, RoutedEventArgs e) =>
        Change(o => o with { Mask = ExportOptions.All(o.Layout).Mask ^ o.Mask });

    private void ToggleView(object sender, RoutedEventArgs e) =>
        Change(o => o with { Mask = o.Mask ^ (1 << (int)((CheckBox)sender).Tag) });

    private void OptionsChanged(object sender, RoutedEventArgs e) =>
        Change(o => o with
        {
            Framing = Wide.IsChecked == true ? Framing.Stretch : Framing.Original,
            StatusBar = Strip.IsChecked == true
        });

    private async void ApplySimilar(object sender, RoutedEventArgs e)
    {
        if (operation != null || Current is not Job { Editable: true, Options: { } options } job) return;
        var targets = jobs.Where(j => j != job && j.Editable && j.Options?.Layout == options.Layout).ToList();
        if (targets.Count == 0) return;
        var batch = new SyncBatch(job, options);
        job.SetBatch(batch);
        foreach (var other in targets) other.SetBatch(batch);
        Refresh();
        int total = jobs.Where(j => j.Pending).Sum(j => j.Options!.Count);
        Status(L($"已应用到另外 {targets.Count} 段{options.Layout.Title}录像  ·  预计生成 {total} 个文件", $"Applied to {targets.Count} other recordings  ·  Expected files {total}") + SkippedText());
        await Task.Delay(1000);
        foreach (var other in targets) other.ClearHighlight(batch);
    }

    private void PreviewResult(object sender, RoutedEventArgs e)
    {
        if (Current is Job { Options: { Count: > 0 } options, Clip: { } clip })
            new OutputPreview(clip, options) { Owner = this }.ShowDialog();
    }

    private void About(object sender, RoutedEventArgs e) =>
        new AboutWindow { Owner = this }.ShowDialog();
}
