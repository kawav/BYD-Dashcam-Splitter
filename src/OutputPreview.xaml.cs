using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace BydCrop;

public partial class OutputPreview : Window
{
    private readonly Clip clip;
    private readonly ExportOptions options;
    private readonly int[] indices;
    private CancellationTokenSource? request;

    internal OutputPreview(Clip clip, ExportOptions options)
    {
        InitializeComponent();
        this.clip = clip;
        this.options = options;
        indices = Enumerable.Range(0, options.Layout.Views.Count).Where(options.Includes).ToArray();
        Choices.ItemsSource = indices.Select(i => options.Layout.Views[i].Label);
        Closed += (_,_) => request?.Cancel();
        Choices.SelectedIndex = options.HasAux && (options.StatusBar || options.Framing != Framing.Original)
            ? Array.FindIndex(indices, i => i != 0) : 0;
    }

    private async void Choose(object sender, SelectionChangedEventArgs e)
    {
        if (Choices.SelectedIndex < 0) return;
        request?.Cancel();
        using var current = new CancellationTokenSource();
        request = current;
        Picture.Source = null;
        Message.Text = L("正在生成预览…", "Generating preview…");
        try
        {
            var plan = FilterGraphBuilder.Build(options.Only(indices[Choices.SelectedIndex]));
            var output = plan.Outputs.Single();
            SizeLabel.Text = $"{output.Width} × {output.Height}";
            byte[] bytes = await Media.PreviewOutput(clip.Path, plan, current.Token);
            if (current.IsCancellationRequested) return;
            using var stream = new MemoryStream(bytes);
            Picture.Source = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Message.Text = "";
        }
        catch (Exception) when (current.IsCancellationRequested) { }
        catch (Exception ex) { Message.Text = L("预览失败  ", "Preview failed  ") + ex.Message; }
        finally { if (request == current) request = null; }
    }
}
