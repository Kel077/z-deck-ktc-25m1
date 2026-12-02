using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KtcZowiePanel.App;

internal sealed partial class MainForm
{
    private const string AppHost = "app.zdeck.local";
    private readonly Label loading = new()
    {
        Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Color.FromArgb(100, 110, 125), BackColor = Canvas,
        Font = new Font("Segoe UI", 11f, FontStyle.Regular),
        Text = "KTC 25M1 · Z-DECK"
    };
    // After the window stays hidden in the tray for 12s (and no preview rollback is active),
    // dispose the WebView2 surface so all Chromium child processes exit (~380 MB RAM reclaimed, zero background overhead in-game).
    private readonly System.Windows.Forms.Timer trayTrimTimer = new() { Interval = 12000 };
    private WebView2? browser;
    private Uri? origin;
    private bool openingBrowser, canRetry, browserLoaded;
    private ulong documentId;

    private bool CanPost
    {
        get
        {
            if (shuttingDown || canRetry || !Visible || !browserLoaded || browser == null || browser.IsDisposed) return false;
            try { return browser.CoreWebView2 is { } core && Trusted(core.Source); }
            catch (Exception ex) when (ex is COMException or InvalidOperationException) { return false; }
        }
    }

    private void InitializeBrowserSurface()
    {
        Controls.Add(loading);
        loading.Click += (_, _) =>
        {
            if (!canRetry) return;
            DisposeBrowserSurface();
            _ = EnsureBrowserAsync();
        };
        trayTrimTimer.Tick += (_, _) =>
        {
            trayTrimTimer.Stop();
            ReleaseBrowserForTray();
        };
    }

    private void ScheduleTrayTrim()
    {
        if (shuttingDown || browser == null || PreviewActive) return;
        trayTrimTimer.Stop();
        trayTrimTimer.Start();
    }

    private void CancelTrayTrimAndSync()
    {
        trayTrimTimer.Stop();
        if (browser != null && !browser.IsDisposed && browserLoaded)
            BeginInvoke(PushHostStateSync);
    }

    private void ReleaseBrowserForTray()
    {
        if (shuttingDown || Visible || PreviewActive || openingBrowser || browser == null) return;
        DisposeBrowserSurface();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
        AppLogger.Info("WebView", "Released WebView2 surface while hidden in tray (zero Chromium processes in background).");
    }

    private void DisposeBrowserSurface()
    {
        browserLoaded = false;
        canRetry = false;
        if (browser == null) return;
        var old = browser;
        browser = null;
        try
        {
            Controls.Remove(old);
            old.Dispose();
        }
        catch (Exception ex)
        {
            AppLogger.Warn("WebView", $"DisposeBrowserSurface warning: {ex.Message}");
        }
    }

    private bool Trusted(string? source) => Uri.TryCreate(source, UriKind.Absolute, out var uri) && origin != null &&
        Uri.Compare(uri, origin, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private async Task EnsureBrowserAsync()
    {
        if (openingBrowser || browser != null || shuttingDown) return;
        openingBrowser = true;
        canRetry = false;
        browserLoaded = false;
        loading.Cursor = Cursors.Default;
        loading.Text = "KTC 25M1 · Z-DECK";
        loading.Show();
        try
        {
            string? dev = Environment.GetEnvironmentVariable("ZDECK_DEV_URL");
            string root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (string.IsNullOrWhiteSpace(dev))
            {
                origin = new Uri($"https://{AppHost}/index.html");
                if (!File.Exists(Path.Combine(root, "index.html")))
                    throw new FileNotFoundException("未找到 wwwroot/index.html，请使用完整发布目录启动。");
            }
            else
            {
                if (!Uri.TryCreate(dev, UriKind.Absolute, out var uri) || !uri.IsLoopback || uri.Scheme is not ("http" or "https"))
                    throw new ArgumentException("ZDECK_DEV_URL 需要本机 HTTP 地址，例如 http://localhost:5179。");
                origin = uri;
            }

            var view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Canvas, BackColor = Canvas };
            browser = view;
            Controls.Add(view);
            loading.BringToFront();
            var options = new CoreWebView2EnvironmentOptions("--disable-gpu --disable-gpu-compositing");
            var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(ProfileStore.DataFolder, "WebView2Data"), options);
            if (shuttingDown || IsDisposed || !ReferenceEquals(view, browser)) return;
            await view.EnsureCoreWebView2Async(environment);
            if (shuttingDown || IsDisposed || !ReferenceEquals(view, browser)) return;
            var core = view.CoreWebView2;
            core.Settings.IsWebMessageEnabled = true;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = !string.IsNullOrWhiteSpace(dev);
            core.Settings.AreDefaultContextMenusEnabled = !string.IsNullOrWhiteSpace(dev);
            core.Settings.IsStatusBarEnabled = false;
            core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light;
            if (Directory.Exists(root))
                core.SetVirtualHostNameToFolderMapping(AppHost, root, CoreWebView2HostResourceAccessKind.Allow);
            core.NavigationStarting += (_, e) =>
            {
                if (!Trusted(e.Uri)) { e.Cancel = true; return; }
                documentId = e.NavigationId;
            };
            core.FrameNavigationStarting += (_, e) => e.Cancel = !Trusted(e.Uri);
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.WebMessageReceived += async (_, e) =>
            {
                if (shuttingDown || !Trusted(e.Source) || !ReferenceEquals(view, browser)) return;
                ulong id = documentId;
                var reply = await router.HandleAsync(e.WebMessageAsJson);
                if (id == documentId && ReferenceEquals(view, browser) && CanPost) PostJson(reply);
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (e.NavigationId != documentId || !ReferenceEquals(view, browser)) return;
                if (e.IsSuccess)
                {
                    browserLoaded = true;
                    loading.Hide();
                    view.BringToFront();
                    if (!Visible) ScheduleTrayTrim();
                }
                else BrowserError($"页面加载失败（{e.WebErrorStatus}）。");
            };
            core.ProcessFailed += (_, e) =>
            {
                AppLogger.Error("WebView", $"ProcessFailed: {e.ProcessFailedKind}");
                if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited)
                {
                    browserLoaded = false;
                    BrowserError("WebView2 渲染进程已关闭。");
                }
            };
            core.Navigate(origin.AbsoluteUri);
        }
        catch (Exception ex)
        {
            AppLogger.Error("WebView", "EnsureBrowserAsync failed", ex);
            if (!shuttingDown && !IsDisposed) BrowserError(ex.Message);
        }
        finally { openingBrowser = false; }
    }

    private void BrowserError(string message)
    {
        if (shuttingDown) return;
        canRetry = true;
        loading.Text = $"{message}{Environment.NewLine}{Environment.NewLine}点击重试";
        loading.Cursor = Cursors.Hand;
        loading.Show();
        loading.BringToFront();
    }

    private void PostJson(string json)
    {
        try { browser?.CoreWebView2?.PostWebMessageAsJson(json); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            AppLogger.Warn("WebView", $"PostJson failed: {ex.Message}");
            if (!shuttingDown && Visible) BrowserError("WebView2 消息通道已断开。");
        }
    }
}
