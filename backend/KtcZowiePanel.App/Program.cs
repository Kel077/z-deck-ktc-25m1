using System.Diagnostics;
using System.Runtime.InteropServices;
using KtcZowiePanel.Core.Engine;

namespace KtcZowiePanel.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        EventWaitHandle? wake = null;
        Mutex? mutex = null;
        bool first = false;
        try
        {
            // Scope single-instance handles to the current user session so elevated/other-session instances do not collide.
            wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\KtcZDeck_Activate");
            mutex = new Mutex(true, @"Local\KtcZDeck_SingleInstance", out first);
        }
        catch (Exception ex)
        {
            wake?.Dispose();
            mutex?.Dispose();
            MessageBox.Show($"无法初始化单实例锁（可能已以管理员权限运行）：{ex.Message}", "KTC 25M1 · Z-DECK", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using (wake)
        using (mutex)
        {
            if (!first)
            {
                using var self = Process.GetCurrentProcess();
                foreach (var other in Process.GetProcessesByName(self.ProcessName))
                {
                    using (other)
                    {
                        try { if (other.Id != self.Id && other.SessionId == self.SessionId) AllowSetForegroundWindow(other.Id); }
                        catch (InvalidOperationException) { }
                    }
                }
                wake.Set();
                return;
            }

            Environment.SetEnvironmentVariable("WEBVIEW2_DEFAULT_BACKGROUND_COLOR", "FFEEF2F7");
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => Trace.TraceError("WinForms ThreadException: {0}", e.Exception);
            try
            {
                var store = new ProfileStore(ProfileStore.DataFolder);
                var controller = MonitorController.CreateDefault();
                try
                {
                    using var form = new MainForm(controller, store);
                    using var context = new ApplicationContext();
                    form.FormClosed += (_, _) => context.ExitThread();
                    _ = form.Handle;
                    bool hidden = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase) || store.Preferences.StartMinimizedToTray;
                    form.BeginInvoke(() => form.Start(hidden));
                    var listener = ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => form.OnUiThread(form.ShowPanel),
                        null, Timeout.Infinite, false);
                    try { Application.Run(context); }
                    finally { listener.Unregister(null); }
                }
                finally { Task.Run(async () => await controller.DisposeAsync()).GetAwaiter().GetResult(); }
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "KTC 25M1 · Z-DECK", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            finally
            {
                try { mutex.ReleaseMutex(); }
                catch (ApplicationException) { }
            }
        }
    }
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
}
