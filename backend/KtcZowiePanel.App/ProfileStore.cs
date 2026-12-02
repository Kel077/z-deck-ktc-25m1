using System.Text.Json;
using System.Text.Json.Nodes;

namespace KtcZowiePanel.App;

internal sealed class ProfileStore
{
    private const int CurrentBuiltInVersion = 6;
    public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KtcZDeck");
    private readonly string directory;
    private ProfileLibrary library;
    public DisplayProfile[] Profiles => library.Profiles;
    public string? ActiveProfileId => library.ActiveProfileId;
    public AutoGameRule[] Rules { get; private set; }
    public HotkeyBinding[] Hotkeys { get; private set; }
    public AppPreferences Preferences { get; private set; }
    public Dictionary<string, string> CapabilitiesCache { get; private set; }

    public ProfileStore(string directory, Func<HotkeyBinding[]> defaultHotkeys)
    {
        this.directory = directory;
        Directory.CreateDirectory(directory);
        library = LoadOrCreate("profiles.json", () => new ProfileLibrary(BuiltIns(), null, CurrentBuiltInVersion));
        if (library.Profiles == null)
        {
            BackupCorruptFile("profiles.json");
            library = Write("profiles.json", new ProfileLibrary(BuiltIns(), null, CurrentBuiltInVersion));
        }
        else
        {
            library = SanitizeLoadedLibrary(library);
        }
        if (library.BuiltInVersion < CurrentBuiltInVersion)
            library = MigrateBuiltIns(library);
        Preferences = LoadOrCreate("preferences.json", () => new AppPreferences
        {
            DefaultDesktopProfileId = "builtin-desktop",
            DisplayModeLabels = DefaultModeLabels()
        });
        bool prefDirty = false;
        if (NeedsModeLabelMigration(Preferences.DisplayModeLabels))
        {
            Preferences = Preferences with { DisplayModeLabels = DefaultModeLabels() };
            prefDirty = true;
        }
        if (Preferences.DefaultDesktopProfileId is { } desktopId && !Profiles.Any(p => p.Id == desktopId))
        {
            Preferences = Preferences with { DefaultDesktopProfileId = Profiles.Any(p => p.Id == "builtin-desktop") ? "builtin-desktop" : null };
            prefDirty = true;
        }
        if (prefDirty) Preferences = Write("preferences.json", Preferences);
        Rules = LoadOrCreate<AutoGameRule[]>("autogame.json", () => [
            new("rule-cs2", "cs2.exe", null, "Counter-Strike 2", "builtin-cs2-official", true),
            new("rule-val", "VALORANT-Win64-Shipping.exe", null, "VALORANT", "builtin-val", true)
        ]);
        Hotkeys = LoadOrCreate("hotkeys.json", defaultHotkeys);
        CapabilitiesCache = LoadOrCreate("capabilities.json", () => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
    }

    public void SaveCachedCapabilities(string monitorId, string capabilitiesRaw)
    {
        if (string.IsNullOrWhiteSpace(monitorId) || string.IsNullOrWhiteSpace(capabilitiesRaw)) return;
        var next = new Dictionary<string, string>(CapabilitiesCache, StringComparer.OrdinalIgnoreCase)
        {
            [monitorId] = capabilitiesRaw
        };
        CapabilitiesCache = Write("capabilities.json", next);
    }

    private ProfileLibrary SanitizeLoadedLibrary(ProfileLibrary loaded)
    {
        var valid = new List<DisplayProfile>(loaded.Profiles.Length);
        bool hadInvalid = false;
        foreach (var profile in loaded.Profiles)
        {
            if (profile == null) { hadInvalid = true; continue; }
            try
            {
                ProfileCodec.Validate(profile);
                valid.Add(profile);
            }
            catch
            {
                hadInvalid = true;
            }
        }
        if (!hadInvalid) return loaded;
        BackupCorruptFile("profiles.json", keepOriginal: true);
        if (valid.Count == 0) valid.AddRange(BuiltIns());
        string? active = loaded.ActiveProfileId != null && valid.Any(p => p.Id == loaded.ActiveProfileId)
            ? loaded.ActiveProfileId : null;
        return Write("profiles.json", loaded with { Profiles = [.. valid], ActiveProfileId = active });
    }

    private static Dictionary<string, string> DefaultModeLabels() => new()
    {
        ["1"] = "Player 1 玩家1",
        ["2"] = "Player 2 玩家2",
        ["3"] = "Player 3 玩家3",
        ["4"] = "Standard 标准",
        ["5"] = "Movie 影院",
        ["6"] = "RTS 即时战略",
        ["7"] = "FPS 1 射击1",
        ["8"] = "FPS 2 射击2"
    };

    private static bool NeedsModeLabelMigration(Dictionary<string, string>? labels) =>
        labels == null || labels.Count == 0 ||
        (labels.GetValueOrDefault("1") == "Standard 标准" && labels.GetValueOrDefault("2") == "Player 1 玩家1");

    private ProfileLibrary MigrateBuiltIns(ProfileLibrary existing)
    {
        var fresh = BuiltIns(existing.BuiltInVersion).ToDictionary(p => p.Id, StringComparer.Ordinal);
        var deleted = new HashSet<string>(existing.DeletedBuiltInIds ?? [], StringComparer.Ordinal);
        var merged = new List<DisplayProfile>(existing.Profiles.Length);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in existing.Profiles)
        {
            if (profile.IsBuiltIn && !profile.UserModified && fresh.TryGetValue(profile.Id, out var updated))
            {
                merged.Add(updated with { Slot = profile.Slot, CreatedAt = profile.CreatedAt });
                seen.Add(profile.Id);
            }
            else
            {
                merged.Add(profile);
                seen.Add(profile.Id);
            }
        }
        foreach (var item in fresh.Values)
        {
            if (seen.Contains(item.Id) || deleted.Contains(item.Id)) continue;
            var slot = item.Slot != null && merged.Any(p => p.Slot == item.Slot) ? null : item.Slot;
            merged.Add(item with { Slot = slot });
        }
        return Write("profiles.json", existing with { Profiles = [.. merged], BuiltInVersion = CurrentBuiltInVersion });
    }

    public DisplayProfile? FindByDisplayMode(int displayMode)
    {
        string? slot = displayMode switch { 1 => "gamer1", 2 => "gamer2", 3 => "gamer3", _ => null };
        return slot == null ? null : Profiles.FirstOrDefault(p => p.Slot == slot);
    }

    private void BackupCorruptFile(string filename, bool keepOriginal = false)
    {
        try
        {
            string path = Path.Combine(directory, filename);
            if (!File.Exists(path)) return;
            string backup = $"{path}.corrupt-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
            if (keepOriginal) File.Copy(path, backup, true);
            else File.Move(path, backup, true);
        }
        catch { }
    }

    private T LoadOrCreate<T>(string filename, Func<T> defaults) where T : class
    {
        string path = Path.Combine(directory, filename);
        if (File.Exists(path))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), PanelJson.Wire);
                if (loaded != null) return loaded;
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException)
            {
                // Corrupt or truncated config file: preserve a backup copy and fall back to defaults instead of crashing startup.
            }
            BackupCorruptFile(filename);
        }
        return Write(filename, defaults());
    }

    private T Write<T>(string filename, T value)
    {
        string path = Path.Combine(directory, filename);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, value, PanelJson.Pretty);
                file.Flush(true);
            }
            try { if (File.Exists(path)) File.Copy(path, path + ".bak", true); }
            catch { }
            File.Move(temp, path, true);
            return value;
        }
        finally { File.Delete(temp); }
    }

    public DisplayProfile Get(string id) => Profiles.FirstOrDefault(p => p.Id == id)
        ?? throw new PanelException("PROFILE_NOT_FOUND", $"找不到配置：{id}");

    public DisplayProfile Save(DisplayProfile profile, bool activate = false, bool markUserModified = true)
    {
        ProfileCodec.Validate(profile);
        var previous = Profiles.FirstOrDefault(p => p.Id == profile.Id);
        var now = DateTimeOffset.UtcNow;
        bool isBuiltIn = previous?.IsBuiltIn ?? false;
        bool userModified = isBuiltIn && (markUserModified || (previous?.UserModified ?? false));
        var saved = profile with
        {
            Name = profile.Name.Trim(), CreatedAt = previous?.CreatedAt ?? profile.CreatedAt,
            UpdatedAt = now, IsBuiltIn = isBuiltIn, UserModified = userModified
        };
        var list = Profiles.Select(p => p.Id == saved.Id ? saved :
            saved.Slot != null && p.Slot == saved.Slot ? p with { Slot = null, UpdatedAt = now } : p).ToList();
        if (previous == null) list.Add(saved);
        var deleted = library.DeletedBuiltInIds?.Where(d => d != saved.Id).ToArray();
        library = Write("profiles.json", library with
        {
            Profiles = [.. list],
            ActiveProfileId = activate ? saved.Id : ActiveProfileId,
            DeletedBuiltInIds = deleted is { Length: > 0 } ? deleted : null
        });
        return saved;
    }

    public DisplayProfile AssignSlot(string id, string? slot) =>
        Save(Get(id) with { Slot = slot }, activate: false, markUserModified: false);

    public DisplayProfile ResetBuiltIn(string id)
    {
        var existing = Get(id);
        var defaultBuiltIn = BuiltIns().FirstOrDefault(p => p.Id == id)
            ?? throw PanelException.Invalid("该配置不是内置预设，无法恢复官方默认。");
        var restored = defaultBuiltIn with
        {
            Slot = existing.Slot,
            CreatedAt = existing.CreatedAt,
            UpdatedAt = DateTimeOffset.UtcNow,
            IsBuiltIn = true,
            UserModified = false
        };
        var list = Profiles.Select(p => p.Id == id ? restored : p).ToArray();
        library = Write("profiles.json", library with { Profiles = list });
        return restored;
    }

    public void Delete(string id)
    {
        var existing = Get(id);
        // Remove references first so an interrupted delete is retryable and leaves no dangling target.
        if (Rules.Any(r => r.ProfileId == id)) SaveRules(Rules.Where(r => r.ProfileId != id).ToArray());
        if (Preferences.DefaultDesktopProfileId == id) SavePreferences(Preferences with { DefaultDesktopProfileId = null });
        string[]? deleted = library.DeletedBuiltInIds;
        if (existing.IsBuiltIn)
            deleted = (deleted ?? []).Append(id).Distinct(StringComparer.Ordinal).ToArray();
        library = Write("profiles.json", library with
        {
            Profiles = Profiles.Where(p => p.Id != id).ToArray(),
            ActiveProfileId = ActiveProfileId == id ? null : ActiveProfileId,
            DeletedBuiltInIds = deleted is { Length: > 0 } ? deleted : null
        });
    }

    public void SetActive(string? id)
    {
        if (id != ActiveProfileId) library = Write("profiles.json", library with { ActiveProfileId = id });
    }

    public void SaveRule(AutoGameRule rule)
    {
        Get(rule.ProfileId);
        if (string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.DisplayName) ||
            string.IsNullOrWhiteSpace(rule.ProcessName))
            throw PanelException.Invalid("游戏规则需要 ID、显示名和 .exe 进程名。");
        string exe = rule.ProcessName.Trim();
        if (exe.IndexOfAny(['/', '\\']) >= 0 || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw PanelException.Invalid("进程名应为 cs2.exe 这样的文件名，完整路径请填在路径字段。");
        rule = rule with { ProcessName = exe, ExecutablePath = string.IsNullOrWhiteSpace(rule.ExecutablePath) ? null : rule.ExecutablePath.Trim() };
        int index = Array.FindIndex(Rules, r => r.Id == rule.Id);
        var updated = Rules.ToList();
        if (index < 0) updated.Add(rule); else updated[index] = rule;
        SaveRules([.. updated]);
    }

    public void DeleteRule(string id) => SaveRules(Rules.Where(r => r.Id != id).ToArray());
    private void SaveRules(AutoGameRule[] rules) => Rules = Write("autogame.json", rules);
    public void SaveHotkeys(HotkeyBinding[] bindings) => Hotkeys = Write("hotkeys.json", bindings);
    public void SavePreferences(AppPreferences preferences) => Preferences = Write("preferences.json", preferences);

    public AppPreferences MergePreferences(JsonElement patch)
    {
        var next = JsonSerializer.SerializeToNode(Preferences, PanelJson.Wire)!.AsObject();
        foreach (var field in patch.EnumerateObject())
        {
            if (!next.ContainsKey(field.Name)) throw PanelException.Invalid($"未知偏好字段：{field.Name}");
            next[field.Name] = JsonNode.Parse(field.Value.GetRawText());
        }
        var value = next.Deserialize<AppPreferences>(PanelJson.Wire)!;
        if (value.HudToastPosition is not ("top-right" or "bottom-right" or "top-center") || value.HudToastDurationMs <= 0)
            throw PanelException.Invalid("HUD 位置无效或显示时长未大于零。");
        if (value.Language is not ("zh-CN" or "en-US")) throw PanelException.Invalid("不支持此界面语言。");
        if (value.DisplayModeLabels == null || value.DisplayModeLabels.Any(p =>
            p.Key.Length != 1 || p.Key[0] is < '1' or > '8' || string.IsNullOrWhiteSpace(p.Value)))
            throw PanelException.Invalid("硬件模式标签必须使用 1–8 的编号和有效名称。");
        if (value.DefaultDesktopProfileId is { } id) Get(id);
        if (value.DesktopRefreshHz is not (0 or 120 or 165 or 180 or 200 or 240 or 300 or 360 or 400))
            throw PanelException.Invalid("桌面刷新率必须为 0（不切换）或 120/165/180/200/240/300/360/400 Hz。");
        return value;
    }

    private sealed record BuiltInTemplate(int Revision, string Id, string Name, string GameTag, string? Slot,
        string Description, JsonElement Settings);

    internal static DisplayProfile[] BuiltIns(int newerThan = 0)
    {
        using var stream = typeof(ProfileStore).Assembly.GetManifestResourceStream("built-in-profiles.json")!;
        var templates = JsonSerializer.Deserialize<BuiltInTemplate[]>(stream, PanelJson.Wire)!;
        var now = DateTimeOffset.UtcNow;
        return templates.Where(p => p.Revision > newerThan).Select(p => new DisplayProfile
        {
            Id = p.Id, Name = p.Name, GameTag = p.GameTag, Slot = p.Slot, Description = p.Description,
            Author = "Z-DECK", IsBuiltIn = true, CreatedAt = now, UpdatedAt = now, Settings = p.Settings
        }).ToArray();
    }
}
