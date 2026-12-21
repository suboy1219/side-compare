using System.IO;
using System.Windows;

namespace SideCompare;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settings = AppSettings.Load();
        ColorTheme.Initialize(settings);

        Window window;
        string? first = e.Args.Length > 0 ? e.Args[0] : null;
        string? second = e.Args.Length > 1 ? e.Args[1] : null;

        if (first != null && second != null && File.Exists(first) && File.Exists(second))
        {
            window = new FileCompareWindow(first, second)
            {
                WindowState = WindowState.Maximized
            };
        }
        else if (first != null && Directory.Exists(first))
        {
            string? right = second != null && Directory.Exists(second) ? second : null;
            window = new MainWindow(first, right);
        }
        else
        {
            window = new MainWindow();
        }

        MainWindow = window;
        window.Show();
    }
}
