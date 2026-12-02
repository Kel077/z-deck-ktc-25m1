using System.Text.Json;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;

if (args.Length == 0 || args[0] is not ("probe" or "sync" or "watch") ||
    (args[0] != "watch" && args.Length != 1) || args.Length > 2)
    return Usage();
int seconds = 0;
if (args.Length == 2 && (!int.TryParse(args[1], out seconds) || seconds is <= 0 or > 4294967))
    return Usage();

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
await using var controller = MonitorController.CreateDefault();
try
{
    if (args[0] == "watch")
    {
        controller.StateChanged += (_, change) =>
        {
            if (change.Source == "osd_external") Print(change);
        };
        await controller.InitializeAsync(stop.Token);
        if (!controller.CurrentMonitor.DdcAvailable)
        {
            Console.Error.WriteLine("未找到可读的 DDC/CI 显示器。请在 Windows 交互桌面运行。");
            return 2;
        }
        if (seconds > 0) stop.CancelAfter(TimeSpan.FromSeconds(seconds));
        await Task.Delay(Timeout.Infinite, stop.Token);
    }
    else
    {
        var (monitor, features, telemetry) = await controller.SyncAllAsync(ct: stop.Token);
        if (args[0] == "sync") Print(new { monitor, features, telemetry });
        else
        {
            var reads = controller.GetRecentLogs(300).Where(e => e.Op == "GET")
                .GroupBy(e => e.VcpHex).ToDictionary(group => group.Key, group => group.Last());
            var vcp = Ktc25M1VcpMap.All.Select(field =>
            {
                string hex = $"0x{field.Code:X2}";
                var log = reads.GetValueOrDefault(hex);
                string status = !field.IsReadable ? "write_only" : log?.Ok == true ? "ok" :
                    field.Code == 0xBF && monitor.DdcAvailable && features.Overdrive != 6 ? "inactive" : "unavailable";
                return new { key = field.Key, vcpHex = hex, status, current = log?.ActualValue, max = log?.MaxValue, error = log?.Note };
            });
            Print(new { monitor, capabilities = monitor.CapabilitiesRaw, vcp });
        }
        return monitor.DdcAvailable ? 0 : 2;
    }
}
catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
return 0;

static void Print<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value, IpcJson.Options));
static int Usage()
{
    Console.Error.WriteLine("KtcZowiePanel.Cli probe | sync | watch [seconds]");
    return 1;
}
