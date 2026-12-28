using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;

namespace BydCrop;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        VersionText.Text = "v" + typeof(App).Assembly.GetName().Version?.ToString(3);
    }

    private void Visit(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法打开链接"); }
    }
}
