using System.Diagnostics;
using System.Text.Json;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Protocol;

namespace KtcZowiePanel.App;

internal sealed class RpcRouter(IMonitorController monitor, ProfileStore store, HardwareSession hardware,
    AutoGameModeService autoGame, GlobalHotkeyService keys, MainForm window, CancellationToken ct)
{
    private static readonly JsonElement Empty = JsonSerializer.SerializeToElement(new { });

    public async Task<string> HandleAsync(string message)
    {
        string id = "", method = "";
        try
        {
            using var outer = JsonDocument.Parse(message);
            // WebView2 wraps postMessage(JSON.stringify(request)) in a JSON string.
            using var inner = outer.RootElement.ValueKind == JsonValueKind.String
                ? JsonDocument.Parse(outer.RootElement.GetString()!) : null;
            var request = inner?.RootElement ?? outer.RootElement;
            if (request.ValueKind != JsonValueKind.Object) throw PanelException.Invalid("RPC 请求必须是对象。");
            id = Text(request, "id");
            if (Text(request, "kind") != "request") throw PanelException.Invalid("无法识别此 RPC 消息类型。");
            var args = request.TryGetProperty("params", out var p) ? p : Empty;
            if (args.ValueKind != JsonValueKind.Object) throw PanelException.Invalid("params 必须是对象。");
            ct.ThrowIfCancellationRequested();
            method = Text(request, "method");
            object result = await DispatchAsync(method, args);
            return JsonSerializer.Serialize(new { kind = "response", id, ok = true, result }, PanelJson.Wire);
        }
        catch (Exception ex)
        {
            AppLogger.Warn("RPC", $"{method} failed: {ex.GetType().Name}: {ex.Message}");
            bool ddc = method.StartsWith("monitor.", StringComparison.Ordinal) ||
                method is "profiles.captureCurrent" or "profiles.apply" or "profiles.previewStart" or "profiles.previewRevert";
            string code = ex switch
            {
                PanelException e => e.Code,
                JsonException or ArgumentException or FormatException or OverflowException => "INVALID_PARAMS",
                TimeoutException => "DDC_TIMEOUT",
                OperationCanceledException => "CANCELLED",
                IOException when ddc && !monitor.CurrentMonitor.DdcAvailable => "MONITOR_NOT_FOUND",
                System.ComponentModel.Win32Exception { NativeErrorCode: 121 or 1460 } when ddc => "DDC_TIMEOUT",
                System.ComponentModel.Win32Exception when ddc => "DDC_ERROR",
                IOException => "IO_ERROR",
                _ => "HOST_ERROR"
            };
            return JsonSerializer.Serialize(new { kind = "response", id, ok = false,
                error = new { code, message = ex.Message } }, PanelJson.Wire);
        }
    }

    private async Task<object> DispatchAsync(string method, JsonElement p)
    {
        switch (method)
        {
            case "monitor.getBootstrap":
                return new
                {
                    monitor = monitor.CurrentMonitor, features = monitor.CurrentFeatures, telemetry = monitor.CurrentTelemetry,
                    store.Profiles, store.ActiveProfileId, applyingProfileId = window.ApplyingProfileId,
                    autoGameRules = store.Rules, hotkeys = keys.Bindings,
                    store.Preferences, recentLogs = monitor.GetRecentLogs(),
                    previewActive = hardware.PreviewActive, previewLabel = hardware.PreviewLabel,
                    currentMatchedProcess = autoGame.CurrentMatchedProcess,
                    isMaximized = window.IsWindowMaximized
                };
            case "monitor.syncAll":
            {
                var (identity, features, telemetry) = await hardware.Run(() => monitor.SyncAllAsync(Bool(p, "force", false), ct), exclusive: true, ct);
                return new { monitor = identity, features, telemetry };
            }
            case "monitor.readCapabilities":
            {
                if (monitor is not MonitorController concrete)
                    throw new PanelException("HOST_ERROR", "当前控制器不支持按需读取 Capabilities。");
                string? raw = await hardware.Run(() => concrete.ReadCapabilitiesAsync(ct), exclusive: true, ct);
                if (!string.IsNullOrWhiteSpace(raw) && !string.IsNullOrWhiteSpace(monitor.CurrentMonitor.Id))
                    store.SaveCachedCapabilities(monitor.CurrentMonitor.Id, raw);
                return new { monitor = monitor.CurrentMonitor, capabilitiesRaw = raw };
            }
            case "monitor.setFeature":
            {
                string key = Text(p, "key");
                if (!Ktc25M1VcpMap.ByKey.TryGetValue(key, out var field) || !field.IsWritable)
                    throw PanelException.Invalid($"未知或不可写的硬件字段：{key}");
                var node = Required(p, "value");
                object value = node.ValueKind is JsonValueKind.True or JsonValueKind.False ? node.GetBoolean() : Integer(p, "value");
                if (field.Code is 0xE3 or 0x60) window.ExtendDdcQuiet(4000);
                var result = await hardware.Write(() => monitor.SetFeatureAsync(key, value, ct), ct: ct);
                if (key == "displayMode" && result.Accepted && !result.Superseded)
                    window.NotifyManualDisplayModeChanged(Convert.ToInt32(result.ActualValue));
                return result;
            }
            case "monitor.setColorVibrance":
                return new { features = await hardware.Write(() => monitor.SetColorVibranceAsync(Integer(p, "level", 0, 20), ct), ct: ct) };
            case "monitor.resetSixAxis":
            {
                string target = Text(p, "target");
                if (target is not ("hue" or "saturation" or "both")) throw PanelException.Invalid("未知的六轴重置目标。");
                return new { features = await hardware.Write(() => monitor.ResetSixAxisAsync(target, ct), ct: ct) };
            }
            case "monitor.resetCurrentMode":
            {
                var features = await hardware.Write(async () =>
                {
                    await hardware.DiscardForHardwareChangeAsync();
                    return await monitor.ResetCurrentModeAsync(ct);
                }, exclusive: true, ct);
                return new { features };
            }
            case "monitor.factoryReset":
            {
                if (!Bool(p, "confirmed")) throw PanelException.Invalid("恢复出厂设置需要明确确认。");
                var features = await hardware.Write(async () =>
                {
                    await hardware.DiscardForHardwareChangeAsync();
                    return await monitor.FactoryResetAsync(true, ct);
                }, exclusive: true, ct);
                return new { features };
            }
            case "monitor.rawVcpGet":
                return await hardware.Run(() => monitor.RawVcpGetAsync((byte)Integer(p, "vcpCode", 0, 255), ct), ct: ct);
            case "monitor.rawVcpSet":
            {
                byte code = (byte)Integer(p, "vcpCode", 0, 255);
                if (!Ktc25M1VcpMap.ByCode.TryGetValue(code, out var field) || !field.IsWritable)
                    throw PanelException.Invalid($"寄存器 0x{code:X2} 不允许直接写入。");
                int value = Integer(p, "value", field.Min, field.Max);
                if ((value - field.Min) % field.Step != 0) throw PanelException.Invalid($"该寄存器的步进为 {field.Step}。");
                if (code is 0xE3 or 0x60) window.ExtendDdcQuiet(4000);
                var result = await hardware.Write(() => monitor.RawVcpSetAsync(code, (uint)value, ct), ct: ct);
                if (!result.Ok && result.Error != null && result.ReadbackCurrent == null)
                    throw new PanelException("DDC_WRITE_REJECTED", result.Error);
                return result;
            }
            case "profiles.list":
                return new { store.Profiles, store.ActiveProfileId };
            case "profiles.save":
            {
                var saved = store.Save(Read<DisplayProfile>(p, "profile"));
                return new { store.Profiles, saved };
            }
            case "profiles.captureCurrent":
            {
                bool? includeMode = MaybeBool(p, "includeDisplayMode");
                bool? includeAspectVrr = MaybeBool(p, "includeAspectAndVrr");
                bool includeGpu = Bool(p, "includeGpuSettings", false);
                var saved = await hardware.CaptureAsync(Text(p, "name"), MaybeText(p, "gameTag"), p.TryGetProperty("slot", out _),
                    MaybeText(p, "slot"), MaybeText(p, "overwriteProfileId"), ct, includeMode, includeAspectVrr,
                    includeGpu ? window.CaptureCurrentGpuExtensions : null);
                return new { store.Profiles, saved };
            }
            case "profiles.resetBuiltIn":
            {
                var restored = store.ResetBuiltIn(Text(p, "id"));
                return new { store.Profiles, restored };
            }
            case "profiles.delete":
                store.Delete(Text(p, "id"));
                autoGame.Refresh(evaluateNow: false);
                return new { store.Profiles };
            case "profiles.assignSlot":
                Required(p, "slot");
                store.AssignSlot(Text(p, "id"), MaybeText(p, "slot"));
                return new { store.Profiles };
            case "profiles.apply":
            {
                string id = Text(p, "id");
                var result = await window.ApplyProfileAsync(id, Bool(p, "showHud", true));
                return new { appliedId = id, result.Mismatches, result.Features };
            }
            case "profiles.previewStart":
                return new
                {
                    previewActive = true,
                    features = await hardware.PreviewAsync(Required(p, "settings"), ct, MaybeText(p, "label"),
                        HardwareSession.IsGameProfile(MaybeText(p, "gameTag"), MaybeText(p, "slot")))
                };
            case "profiles.previewCommit":
                return new { previewActive = false, features = await hardware.CommitPreviewAsync(ct) };
            case "profiles.previewDiscard":
                return new { previewActive = false, features = await hardware.CommitPreviewAsync(ct) };
            case "profiles.previewRevert":
            {
                var features = await hardware.RevertAsync(ct);
                autoGame.Refresh(evaluateNow: false);
                return new { previewActive = false, features };
            }
            case "profiles.exportCode":
            {
                var (shareCode, json, filename) = ProfileCodec.Export(store.Get(Text(p, "id")));
                return new { shareCode, json, filename };
            }
            case "profiles.parseShareCode":
                return new { profile = ProfileCodec.Parse(Text(p, "input")) };
            case "autogame.listRules":
                return new { enabled = store.Preferences.AutoGameModeEnabled, store.Preferences.DefaultDesktopProfileId,
                    autoGame.CurrentMatchedProcess, store.Rules };
            case "autogame.saveRule":
                store.SaveRule(Read<AutoGameRule>(p, "rule"));
                autoGame.Refresh(evaluateNow: false);
                return new { store.Rules };
            case "autogame.deleteRule":
                store.DeleteRule(Text(p, "id"));
                autoGame.Refresh(evaluateNow: false);
                return new { store.Rules };
            case "autogame.setEnabled":
            {
                var desktop = p.TryGetProperty("defaultDesktopProfileId", out _)
                    ? MaybeText(p, "defaultDesktopProfileId") : store.Preferences.DefaultDesktopProfileId;
                if (desktop != null) store.Get(desktop);
                window.SetPreferences(store.Preferences with { AutoGameModeEnabled = Bool(p, "enabled"), DefaultDesktopProfileId = desktop });
                return new { enabled = store.Preferences.AutoGameModeEnabled, store.Preferences.DefaultDesktopProfileId };
            }
            case "autogame.listRunningApps":
                return new { apps = await Task.Run(AutoGameModeService.ListRunningApps, ct) };
            case "hotkeys.list":
                return new { hotkeys = keys.Bindings };
            case "hotkeys.update":
            {
                var old = keys.Bindings;
                var conflicts = keys.Register(Read<HotkeyBinding[]>(p, "hotkeys"));
                try { store.SaveHotkeys(keys.Bindings); }
                catch { keys.Register(old); throw; }
                return new { hotkeys = keys.Bindings, conflicts };
            }
            case "preferences.update":
                window.SetPreferences(store.MergePreferences(p));
                return new { store.Preferences };
            case "window.control":
                window.ControlWindow(Text(p, "command"));
                return new { ok = true };
            case "hud.test":
                window.ShowHud(MaybeText(p, "title") ?? "Z-DECK · HUD", MaybeText(p, "subtitle") ?? "KTC 25M1 · 悬浮提示预览", force: true);
                return new { ok = true };
            case "features.resetBlackLevel":
                return new { features = await window.ResetBlackLevelAsync() };
            case "display.getLinkHealth":
                return new
                {
                    health = await window.GetLinkHealthAsync(ct),
                    qftPresets = NvApiService.BuiltInPresets,
                    modePresets = DisplayModeService.EsportsPresets
                };
            case "display.setGpuVibrance":
                return await window.SetGpuVibranceAsync(Integer(p, "level", 0, 100));
            case "display.setGpuLut":
            {
                var cfg = Read<GpuLutConfig>(p, "config");
                return await window.SetGpuLutAsync(cfg, Bool(p, "persistDesktop", true));
            }
            case "display.resetGpuLut":
                return await window.ResetGpuLutAsync(Bool(p, "persistDesktop", true));
            case "display.setMhc2Srgb":
                return await window.SetMhc2SrgbAsync(Bool(p, "enabled"), Bool(p, "persistDesktop", true));
            case "display.applyMode":
            {
                string? presetId = MaybeText(p, "presetId");
                if (presetId != null)
                {
                    var preset = DisplayModeService.EsportsPresets.FirstOrDefault(m => m.Id == presetId)
                        ?? throw PanelException.Invalid($"未知显示模式预设：{presetId}");
                    return await window.ApplyDisplayModeAsync(preset.Width, preset.Height, preset.RefreshHz, preset.GpuStretched);
                }
                return await window.ApplyDisplayModeAsync(
                    Integer(p, "width", 640, 3840),
                    Integer(p, "height", 480, 2160),
                    Integer(p, "refreshHz", 50, 480),
                    Bool(p, "gpuStretched", false));
            }
            case "display.restoreNativeMode":
                return await window.RestoreNativeDisplayModeAsync();
            case "display.qftStartTrial":
                return await window.StartQftTrialAsync(Text(p, "presetId"), p.TryGetProperty("rollbackSeconds", out _) ? Integer(p, "rollbackSeconds", 8, 30) : 15);
            case "display.qftConfirmTrial":
                return await window.ConfirmQftTrialAsync(Bool(p, "saveToDriver", false));
            case "display.qftRevertTrial":
                return await window.RevertQftTrialAsync();
            case "display.setCircadian":
                return await window.SetCircadianConfigAsync(Read<CircadianConfig>(p, "config"));
            case "display.triggerSelfHeal":
                return new { health = await window.TriggerSelfHealNowAsync(MaybeText(p, "reason") ?? "manual") };
            case "diagnostics.getAppLogs":
                return new { lines = AppLogger.GetRecentLines(), logPath = AppLogger.LogFilePath };
            case "diagnostics.openLogFolder":
            {
                Directory.CreateDirectory(AppLogger.LogDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", AppLogger.LogDirectory) { UseShellExecute = true });
                return new { ok = true, path = AppLogger.LogDirectory };
            }
            default:
                throw new PanelException("METHOD_NOT_FOUND", $"未知 RPC 方法：{method}");
        }
    }

    private static JsonElement Required(JsonElement p, string key) =>
        p.TryGetProperty(key, out var node) ? node : throw PanelException.Invalid($"缺少字段：{key}");
    private static string? MaybeText(JsonElement p, string key)
    {
        if (!p.TryGetProperty(key, out var node) || node.ValueKind == JsonValueKind.Null) return null;
        return node.ValueKind == JsonValueKind.String ? node.GetString() : throw PanelException.Invalid($"{key} 必须为字符串。");
    }
    private static string Text(JsonElement p, string key) =>
        MaybeText(p, key) is { Length: > 0 } value ? value : throw PanelException.Invalid($"{key} 缺少有效文本。");
    private static T Read<T>(JsonElement p, string key) where T : class =>
        Required(p, key).Deserialize<T>(PanelJson.Wire) ?? throw PanelException.Invalid($"{key} 不能为空。");
    private static bool? MaybeBool(JsonElement p, string key)
    {
        if (!p.TryGetProperty(key, out var node) || node.ValueKind == JsonValueKind.Null) return null;
        if (node.ValueKind is JsonValueKind.True or JsonValueKind.False) return node.GetBoolean();
        throw PanelException.Invalid($"{key} 必须为布尔值。");
    }
    private static bool Bool(JsonElement p, string key, bool? fallback = null)
    {
        if (!p.TryGetProperty(key, out var node) && fallback.HasValue) return fallback.Value;
        if (node.ValueKind is JsonValueKind.True or JsonValueKind.False) return node.GetBoolean();
        throw PanelException.Invalid($"{key} 必须为布尔值。");
    }
    private static int Integer(JsonElement p, string key, int min = int.MinValue, int max = int.MaxValue)
    {
        var node = Required(p, key);
        if (node.ValueKind == JsonValueKind.Number && node.TryGetInt32(out int value) && value >= min && value <= max) return value;
        throw PanelException.Invalid($"{key} 必须是 {min}–{max} 范围内的整数。");
    }
}
