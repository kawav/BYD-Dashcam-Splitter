using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace BydCrop;

public partial class AboutWindow : Window
{
    private sealed record Credit(string Name, string Author, string Url);

    public AboutWindow()
    {
        InitializeComponent();
        Credits.ItemsSource = new Credit[]
        {
            new("BYD-EVT-Crop", "pingxinwen", "https://github.com/pingxinwen/BYD-EVT-Crop"),
            new("FFmpeg", L("FFmpeg 开发团队", "FFmpeg developers"), "https://ffmpeg.org/"),
            new(L("FFmpeg Windows 构建", "FFmpeg for Windows"), "Gyan Doshi", "https://www.gyan.dev/ffmpeg/builds/"),
            new(".NET Runtime", L("Microsoft 与社区贡献者", "Microsoft & community"), "https://github.com/dotnet/runtime"),
            new("WPF", L("Microsoft 与社区贡献者", "Microsoft & community"), "https://github.com/dotnet/wpf")
        };
        VersionText.Text = "v" + typeof(App).Assembly.GetName().Version?.ToString(3);
    }

    private void Visit(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, L("无法打开链接", "Unable to open link")); }
    }
}
