using System.Windows;
using System.Windows.Controls;

namespace BydCrop;

public partial class MainWindow
{
    private bool syncing;
    private Job? Current => Queue.SelectedItem as Job;
    private string SkippedText()
    {
        int count = jobs.Count(j => !j.Pending && j.Output == null);
        return count > 0 ? $"  ·  跳过 {count} 段" : "";
    }

    private void Summarize(string prefix = "")
    {
        if (jobs.Count == 0) { Status("等待添加视频"); return; }
        var pending = jobs.Where(j => j.Pending).ToList();
        int quad = pending.Count(j => j.Options!.Layout == VideoLayout.Quad);
        int expected = pending.Sum(j => j.Options!.Count);
        Status(prefix + $"五向 {pending.Count - quad} 段  ·  四宫格 {quad} 段  ·  预计生成 {expected} 个文件" + SkippedText());
    }

    private void RefreshOptions()
    {
        if (Current is not Job { Options: { } options } job)
        {
            ViewTools.Visibility = Visibility.Collapsed;
            PreviewLabel.Text = "自动识别布局";
            LayoutHint.Text = "点选任务后，可在画面上勾选需要的视角";
            return;
        }
        var layout = options.Layout;
        PreviewLabel.Text = $"{layout.Title}   ·   已选 {options.Count} / {layout.Views.Count}";
        LayoutHint.Text = options.Count == 0 ? "未选视角，此任务将跳过。点击画面重新选择。" : layout.Description;
        ViewTools.Visibility = Visibility.Visible;
        ViewTools.IsEnabled = Overlay.IsEnabled = operation == null && job.Editable;
        ShowPreview.IsEnabled = options.Count > 0;
        ApplyButton.IsEnabled = jobs.Any(j => j != job && j.Editable && j.Options?.Layout == layout);
        foreach (CheckBox box in Overlay.Children) box.IsChecked = options.Includes((int)box.Tag);
        AuxCard.Visibility = layout == VideoLayout.Five ? Visibility.Visible : Visibility.Collapsed;
        AuxCard.IsEnabled = options.HasAux;
        syncing = true;
        try
        {
            Wide.IsChecked = options.Framing != Framing.Original;
            FitMode.SelectedIndex = options.Framing == Framing.Fill ? 1 : 0;
            Strip.IsChecked = options.StatusBar;
            AuxSize.Text = !options.HasAux ? "未选副视角" : options.Framing != Framing.Original ?
                "1920 × 1080" : options.StatusBar ? "800 × 580" : "800 × 540";
        }
        finally { syncing = false; }
    }

    private void Change(Func<ExportOptions,ExportOptions> update)
    {
        if (syncing || operation != null || Current is not Job { Editable: true, Options: { } options } job) return;
        job.Configure(update(options));
        Refresh();
        Summarize();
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
            Framing = Wide.IsChecked != true ? Framing.Original :
                FitMode.SelectedIndex == 1 ? Framing.Fill : Framing.Fit,
            StatusBar = Strip.IsChecked == true
        });

    private void FramingChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) OptionsChanged(sender, e);
    }

    private void ApplySimilar(object sender, RoutedEventArgs e)
    {
        if (operation != null || Current is not Job { Editable: true, Options: { } options } job) return;
        var targets = jobs.Where(j => j != job && j.Editable && j.Options?.Layout == options.Layout).ToList();
        foreach (var other in targets) other.Configure(options);
        Refresh();
        Summarize($"已同步 {targets.Count} 段  ·  ");
    }

    private void PreviewResult(object sender, RoutedEventArgs e)
    {
        if (Current is Job { Options: { Count: > 0 } options, Clip: { } clip })
            new OutputPreview(clip, options) { Owner = this }.ShowDialog();
    }

    private void About(object sender, RoutedEventArgs e) =>
        new AboutWindow { Owner = this }.ShowDialog();
}
