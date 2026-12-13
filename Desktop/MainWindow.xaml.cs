using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace DayZAIO.Desktop;

public partial class MainWindow : Window
{
    /// <summary>The app's own page is served from https://app.dayzmodmaker/ (a folder on this PC, never the internet).</summary>
    internal const string Host = "app.dayzmodmaker";

    /// <summary>Whether uri is a page of the app itself: the only page the window shows and listens to.</summary>
    internal static bool IsAppPage(string? uri) => uri != null && uri.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase);
    private readonly string? _startupFile;
    private Bridge? _bridge;
    private Core.RealMap.MapTiles? _tiles;
    private bool _dirty;
    private string _otherUnsaved = "";
    private bool _allowClose;
    private string _docTitle = "Untitled";

    public MainWindow(string? startupFile)
    {
        _startupFile = startupFile;
        InitializeComponent();
        Loaded += async (_, _) => await InitWebAsync();
        Closing += OnClosing;
    }

    private async Task InitWebAsync()
    {
        try
        {
            var env = await CoreWebView2Environment.CreateAsync(
                userDataFolder: Path.Combine(App.LocalDir, "WebView2"));
            await Web.EnsureCoreWebView2Async(env);
            var core = Web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false; // no F5 reload, Ctrl+P print, zoom keys…
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.AreHostObjectsAllowed = false; // the page talks to the app only through messages

            var ui = UiFiles.Extract(Path.Combine(App.LocalDir, "ui"));
            core.SetVirtualHostNameToFolderMapping(Host, ui, CoreWebView2HostResourceAccessKind.Deny);

            // The Real-world map page's satellite pictures and heights come through the app, which keeps them on disk
            // (https://tiles.dayzaio/..., see MapTiles: nothing else is downloaded for those addresses).
            _tiles = new Core.RealMap.MapTiles(Path.Combine(Core.AppSettings.DefaultFolder, "map downloads"));
            core.AddWebResourceRequestedFilter($"https://{Core.RealMap.MapTiles.Host}/*", CoreWebView2WebResourceContext.All,
                CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += (_, a) => OnTileRequested(core, a);

            // Links to other sites open in the normal browser, never inside the app.
            core.NewWindowRequested += (_, a) => { a.Handled = true; OpenExternal(a.Uri); };
            // Only the app's own pages load in the window; anything else opens in the browser (http and https only).
            core.NavigationStarting += (_, a) =>
            {
                if (!IsAppPage(a.Uri))
                {
                    a.Cancel = true;
                    OpenExternal(a.Uri);
                }
            };
            // The page has no frames, asks for no permissions (camera, location...) and downloads nothing here
            // (it saves through the app), so none of those are allowed.
            core.FrameNavigationStarting += (_, a) => { if (!IsAppPage(a.Uri)) a.Cancel = true; };
            core.PermissionRequested += (_, a) => a.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, a) => a.Cancel = true;
            core.NavigationCompleted += (_, _) => Status.Visibility = Visibility.Collapsed;

            _bridge = new Bridge(this, core, _startupFile);
            core.WebMessageReceived += _bridge.OnMessage;
            Web.Source = new Uri($"https://{Host}/index.html");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Status.Text = "DayZ AIO needs the Microsoft Edge WebView2 Runtime, which is missing on this PC.\n\n" +
                          "It comes with Windows 10 and 11. Install it from Microsoft (search \"WebView2 Runtime\"), " +
                          "then open DayZ AIO again.";
        }
    }

    private async void OnTileRequested(CoreWebView2 core, CoreWebView2WebResourceRequestedEventArgs a)
    {
        if (_tiles == null || !a.Request.Uri.StartsWith($"https://{Core.RealMap.MapTiles.Host}/", StringComparison.OrdinalIgnoreCase)) return;
        var deferral = a.GetDeferral();
        try
        {
            var t = a.Request.Method == "GET" ? await _tiles.GetAsync(a.Request.Uri) : new(405, "Method Not Allowed", "text/plain", null);
            var headers = $"Content-Type: {t.ContentType}\r\nAccess-Control-Allow-Origin: https://{Host}\r\n" +
                $"Cache-Control: {(t.Status == 200 ? "max-age=604800" : "no-store")}";
            a.Response = core.Environment.CreateWebResourceResponse(t.Body == null ? null : new MemoryStream(t.Body, false), t.Status, t.Reason, headers);
        }
        catch (Exception)
        {
            // the window is closing, or a problem with the copy on disk: the page just doesn't get this tile
            try { a.Response = core.Environment.CreateWebResourceResponse(null, 500, "Internal Server Error", "Cache-Control: no-store"); }
            catch (Exception) { /* gone */ }
        }
        finally
        {
            try { deferral.Complete(); } catch (Exception) { /* gone */ }
        }
    }

    private static void OpenExternal(string uri)
    {
        if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    }

    /// <summary>
    /// Called by the editor whenever the project's name or saved state changes. other: unsaved work outside the
    /// project (a mod's settings file, loot tiers), which closing would lose.
    /// </summary>
    public void SetDocState(string title, bool dirty, string other = "")
    {
        _docTitle = string.IsNullOrWhiteSpace(title) ? "Untitled" : title;
        _dirty = dirty;
        _otherUnsaved = other.Length > 300 ? other[..300] : other;
        Title = $"{(dirty ? "● " : "")}{_docTitle} – DayZ AIO";
    }

    public void CloseWithoutAsking()
    {
        _allowClose = true;
        Dispatcher.BeginInvoke(Close);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || _bridge == null) return;
        if (_otherUnsaved.Length > 0)
        {
            // these are saved on their own pages, so the question is only whether to lose them
            var lose = MessageBox.Show(this, $"You haven't saved {_otherUnsaved}. Close DayZ AIO anyway? Those changes are lost.", "DayZ AIO",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
            if (lose != MessageBoxResult.Yes) { e.Cancel = true; return; }
        }
        if (!_dirty) return;
        var r = MessageBox.Show(this, $"Save changes to {_docTitle} before closing?", "DayZ AIO",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.No) return;
        e.Cancel = true;
        if (r == MessageBoxResult.Yes) _bridge.SendEvent("saveAndClose"); // the editor saves, then asks to close
    }
}
