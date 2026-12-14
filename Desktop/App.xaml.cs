using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace DayZAIO.Desktop;

public partial class App : Application
{
    /// <summary>%LocalAppData%\DayZAIO: unpacked UI and the WebView2 profile (the editor's autosave), moved from %LocalAppData%\DayZModMaker.</summary>
    public static string LocalDir { get; } =
        Core.AppFolders.Pick(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DayZAIO", Core.AppFolders.OldName);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        // DayZAIO.exe "C:\path\MyMod.dzmod" opens that project (used when a .dzmod file is double-clicked).
        string? file = e.Args.FirstOrDefault(a => File.Exists(a));
        var win = new MainWindow(file);
        MainWindow = win;
        win.Show();
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Core.Diagnostics.LogError(Core.AppSettings.DefaultFolder, "app", e.Exception.Message, e.Exception.ToString());
        MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message +
                        "\n\nYour work is autosaved. If this keeps happening, restart DayZ AIO. The Debug page has the details.",
            "DayZ AIO", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
