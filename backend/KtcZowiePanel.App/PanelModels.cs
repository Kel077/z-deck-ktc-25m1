using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace KtcZowiePanel.App;

internal static class PanelJson
{
    internal static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };
    internal static readonly JsonSerializerOptions Pretty = new(Wire) { WriteIndented = true };
}

internal sealed class PanelException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public static PanelException Invalid(string message) => new("INVALID_PARAMS", message);
}

internal sealed record DisplayProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? GameTag { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Description { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Author { get; init; }
    public string? Slot { get; init; }
    public bool IsBuiltIn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool UserModified { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; init; }
    public required JsonElement Settings { get; init; }
}

internal sealed record ProfileLibrary(DisplayProfile[] Profiles, string? ActiveProfileId, int BuiltInVersion = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? DeletedBuiltInIds = null);
internal sealed record AutoGameRule(string Id, string ProcessName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ExecutablePath,
    string DisplayName, string ProfileId, bool Enabled);
internal sealed record RunningApp(string ProcessName, string WindowTitle, string ExecutablePath);
internal sealed record HotkeyBinding(string Action, string Accelerator, bool Enabled);
internal sealed record HotkeyConflict(string Action, string Reason);

internal sealed record AppPreferences
{
    public bool LaunchAtStartup { get; init; }
    public bool StartMinimizedToTray { get; init; }
    public bool CloseToTray { get; init; } = true;
    public bool AlwaysOnTop { get; init; }
    public bool HudToastEnabled { get; init; } = true;
    public string HudToastPosition { get; init; } = "top-right";
    public int HudToastDurationMs { get; init; } = 1600;
    public bool OsdSyncEnabled { get; init; } = true;
    public bool SyncPhysicalSlots { get; init; } = true;
    public bool AutoGameModeEnabled { get; init; }
    public string? DefaultDesktopProfileId { get; init; }
    public Dictionary<string, string> DisplayModeLabels { get; init; } = [];
    public string Language { get; init; } = "zh-CN";
    public int? WindowWidth { get; init; }
    public int? WindowHeight { get; init; }
}
