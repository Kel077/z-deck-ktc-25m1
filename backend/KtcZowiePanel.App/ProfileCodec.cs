using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;

namespace KtcZowiePanel.App;

internal sealed record ProfileGpuExtensions(int? GpuVibrance, GpuLutConfig? GpuLut, bool? DesktopMhc2Srgb);

internal static class ProfileCodec
{
    private const string Prefix = "KTCZ1:";
    private const int MaxJsonBytes = 128 * 1024;
    private static readonly HashSet<string> ProfileKeys = typeof(ProfileSnapshot).GetProperties()
        .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).ToHashSet(StringComparer.Ordinal);
    private static readonly HashSet<string> GpuExtensionKeys = new(StringComparer.Ordinal)
    {
        "gpuVibrance", "gpuLut", "desktopMhc2Srgb"
    };
    private sealed record SharedSettings(string Format, string Model, string Name, string? GameTag,
        string? Description, string? Author, JsonElement Settings);

    public static void CheckSlot(string? slot)
    {
        if (slot is not (null or "gamer1" or "gamer2" or "gamer3"))
            throw PanelException.Invalid("槽位必须为 gamer1、gamer2、gamer3 或 null。");
    }

    public static void Validate(DisplayProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Id) || string.IsNullOrWhiteSpace(profile.Name))
            throw PanelException.Invalid("配置需要有效的 ID 与名称。");
        CheckSlot(profile.Slot);
        ValidateSettings(profile.Settings);
    }

    public static void ValidateSettings(JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object)
            throw PanelException.Invalid("settings 必须是画质参数对象。");
        HashSet<string> keys = [];
        foreach (var item in settings.EnumerateObject())
        {
            if (!keys.Add(item.Name)) throw PanelException.Invalid($"配置参数重复：{item.Name}");
            if (GpuExtensionKeys.Contains(item.Name))
            {
                ValidateGpuExtension(item.Name, item.Value);
                continue;
            }
            if (!ProfileKeys.Contains(item.Name)) throw PanelException.Invalid($"配置不支持此字段：{item.Name}");
            if (item.Name is "sixAxisHue" or "sixAxisSaturation")
            {
                if (item.Value.ValueKind != JsonValueKind.Object)
                    throw PanelException.Invalid($"{item.Name} 必须是六轴参数对象。");
                HashSet<string> axes = [];
                foreach (var axis in item.Value.EnumerateObject())
                {
                    if (!axes.Add(axis.Name))
                        throw PanelException.Invalid($"无效或重复的色轴：{item.Name}.{axis.Name}");
                    CheckValue($"{item.Name}.{axis.Name}", axis.Value);
                }
            }
            else if (!(item.Name == "overdriveUser" && item.Value.ValueKind == JsonValueKind.Null))
                CheckValue(item.Name, item.Value);
        }
        if (keys.Count == 0) throw PanelException.Invalid("配置中没有画质参数。");
        if (settings.TryGetProperty("mprt", out var mprtNode) && mprtNode.ValueKind == JsonValueKind.True &&
            settings.TryGetProperty("adaptiveSync", out var vrrNode) && vrrNode.ValueKind == JsonValueKind.True)
            throw PanelException.Invalid("MPRT 与 Adaptive-Sync（VRR）在硬件上互斥，不能同时开启。");
    }

    private static void ValidateGpuExtension(string name, JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Null) return;
        switch (name)
        {
            case "gpuVibrance":
                if (node.ValueKind != JsonValueKind.Number || !node.TryGetInt32(out int dv) || dv < 0 || dv > 100)
                    throw PanelException.Invalid("gpuVibrance 必须为 0–100 的整数。");
                break;
            case "desktopMhc2Srgb":
                if (node.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw PanelException.Invalid("desktopMhc2Srgb 必须为布尔值。");
                break;
            case "gpuLut":
                if (node.ValueKind != JsonValueKind.Object)
                    throw PanelException.Invalid("gpuLut 必须为对象。");
                var lut = node.Deserialize<GpuLutConfig>(PanelJson.Wire);
                if (lut == null || lut.ShadowLift is < 0 or > 30 || lut.ContrastCurve is < -20 or > 30 || lut.Gamma is < 0.75 or > 1.35)
                    throw PanelException.Invalid("gpuLut 参数超出合法范围（shadowLift 0–30，contrastCurve -20–30，gamma 0.75–1.35）。");
                break;
        }
    }

    public static ProfileGpuExtensions ExtractGpuExtensions(JsonElement settings)
    {
        if (settings.ValueKind != JsonValueKind.Object) return new(null, null, null);
        int? dvc = settings.TryGetProperty("gpuVibrance", out var dvNode) && dvNode.ValueKind == JsonValueKind.Number && dvNode.TryGetInt32(out int v)
            ? Math.Clamp(v, 0, 100) : null;
        GpuLutConfig? lut = settings.TryGetProperty("gpuLut", out var lutNode) && lutNode.ValueKind == JsonValueKind.Object
            ? lutNode.Deserialize<GpuLutConfig>(PanelJson.Wire) : null;
        bool? mhc2 = settings.TryGetProperty("desktopMhc2Srgb", out var mhcNode) && mhcNode.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? mhcNode.GetBoolean() : null;
        return new(dvc, lut, mhc2);
    }

    private static void CheckValue(string key, JsonElement node)
    {
        if (!Ktc25M1VcpMap.ByKey.TryGetValue(key, out var field) || !field.IsWritable)
            throw PanelException.Invalid($"未知画质参数：{key}");
        if (field.IsBoolean)
        {
            if (node.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw PanelException.Invalid($"{key} 必须为布尔值。");
            return;
        }
        if (node.ValueKind != JsonValueKind.Number || !node.TryGetInt32(out int value) ||
            value < field.Min || value > field.Max || (value - field.Min) % field.Step != 0)
            throw PanelException.Invalid($"{key} 的范围为 {field.Min}–{field.Max}，步进 {field.Step}。");
    }

    public static ProfileSnapshot Snapshot(JsonElement settings)
    {
        ValidateSettings(settings);
        return settings.Deserialize<ProfileSnapshot>(PanelJson.Wire)!;
    }

    public static JsonElement FromHardware(ProfileSnapshot snapshot, ProfileGpuExtensions? gpuExt = null)
    {
        var fields = JsonSerializer.SerializeToNode(snapshot, PanelJson.Wire)!.AsObject();
        foreach (var key in fields.Where(pair => pair.Value is null && pair.Key != "overdriveUser").Select(pair => pair.Key).ToArray())
            fields.Remove(key);
        SanitizeObject(fields);
        if (gpuExt != null)
        {
            if (gpuExt.GpuVibrance.HasValue) fields["gpuVibrance"] = JsonValue.Create(Math.Clamp(gpuExt.GpuVibrance.Value, 0, 100));
            if (gpuExt.GpuLut != null && !gpuExt.GpuLut.IsIdentity) fields["gpuLut"] = JsonSerializer.SerializeToNode(gpuExt.GpuLut, PanelJson.Wire);
            if (gpuExt.DesktopMhc2Srgb.HasValue) fields["desktopMhc2Srgb"] = JsonValue.Create(gpuExt.DesktopMhc2Srgb.Value);
        }
        return JsonSerializer.SerializeToElement(fields, PanelJson.Wire);
    }

    private static void SanitizeObject(JsonObject obj)
    {
        foreach (var key in obj.Select(pair => pair.Key).ToArray())
        {
            if (key is "sixAxisHue" or "sixAxisSaturation" && obj[key] is JsonObject axes)
            {
                foreach (var axis in axes.Select(pair => pair.Key).ToArray())
                    SanitizeNode(axes, axis, $"{key}.{axis}");
            }
            else if (!(key == "overdriveUser" && obj[key] is null))
            {
                SanitizeNode(obj, key, key);
            }
        }
        // Hardware cannot reliably enforce both MPRT and VRR at once; prefer VRR if both read back true.
        if (obj["mprt"]?.GetValueKind() == JsonValueKind.True && obj["adaptiveSync"]?.GetValueKind() == JsonValueKind.True)
            obj["mprt"] = JsonValue.Create(false);
    }

    private static void SanitizeNode(JsonObject container, string propName, string fieldKey)
    {
        if (!Ktc25M1VcpMap.ByKey.TryGetValue(fieldKey, out var field) || !field.IsWritable || field.IsBoolean) return;
        if (container[propName] is JsonValue val && val.TryGetValue<int>(out int current))
        {
            int clamped = Math.Clamp(current, field.Min, field.Max);
            if (field.Step > 1)
                clamped = field.Min + (int)Math.Round((clamped - field.Min) / (double)field.Step) * field.Step;
            clamped = Math.Clamp(clamped, field.Min, field.Max);
            if (clamped != current) container[propName] = JsonValue.Create(clamped);
        }
    }

    // A failed unrelated OSD/telemetry register must not prevent capturing a complete picture profile.
    // When the bulk sync is degraded, verify each profile field directly and discard cached values.
    public static async Task<ProfileSnapshot> ReadLiveSettingsAsync(IMonitorController monitor, CancellationToken ct)
    {
        var settings = new JsonObject();
        foreach (var field in Ktc25M1VcpMap.All)
        {
            var key = field.Key.Split('.');
            if (!ProfileKeys.Contains(key[0])) continue;
            if (field.Key == "overdriveUser") continue; // KTC 25M1 firmware does not expose 0xBF for DDC readback.
            var reading = await monitor.RawVcpGetAsync(field.Code, ct);
            JsonNode? value = field.IsBoolean ? JsonValue.Create(reading.Current != 0) : JsonValue.Create(reading.Current);
            if (key.Length == 1) settings[key[0]] = value;
            else
            {
                settings[key[0]] ??= new JsonObject();
                settings[key[0]]![key[1]] = value;
            }
        }
        SanitizeObject(settings);
        return Snapshot(JsonSerializer.SerializeToElement(settings, PanelJson.Wire));
    }

    public static (string ShareCode, string Json, string Filename) Export(DisplayProfile profile)
    {
        var shared = new SharedSettings("ktcz-v1", "KTC-25M1", profile.Name, profile.GameTag, profile.Description,
            profile.Author, profile.Settings);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(shared, PanelJson.Wire);
        if (bytes.Length > MaxJsonBytes) throw PanelException.Invalid("配置超过分享码的大小限制。");
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.SmallestSize, true))
            gzip.Write(bytes);
        string encoded = Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var invalid = Path.GetInvalidFileNameChars();
        string name = new(profile.Name.Take(100).Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return (Prefix + encoded, JsonSerializer.Serialize(shared, PanelJson.Pretty), $"KTC-{name}.ktcz");
    }

    public static DisplayProfile Parse(string input)
    {
        input = input.Trim().TrimStart('\uFEFF');
        if (input.Length == 0 || input.Length > MaxJsonBytes * 2)
            throw PanelException.Invalid("分享内容为空或超过大小限制。");
        try
        {
            byte[] json = input.StartsWith(Prefix, StringComparison.Ordinal)
                ? Inflate(input[Prefix.Length..])
                : Encoding.UTF8.GetBytes(input);
            if (json.Length > MaxJsonBytes) throw PanelException.Invalid("配置 JSON 过大。");
            var shared = JsonSerializer.Deserialize<SharedSettings>(json, PanelJson.Wire)
                ?? throw PanelException.Invalid("分享内容缺少配置。");
            if (shared.Format is not (null or "ktcz-v1") || shared.Model is not (null or "KTC-25M1"))
                throw PanelException.Invalid("分享格式或显示器型号与 KTC 25M1 不匹配。");
            var now = DateTimeOffset.UtcNow;
            var profile = new DisplayProfile
            {
                Id = Guid.NewGuid().ToString("N"), Name = shared.Name, GameTag = shared.GameTag,
                Description = shared.Description, Author = shared.Author, Slot = null,
                CreatedAt = now, UpdatedAt = now, Settings = shared.Settings
            };
            Validate(profile);
            return profile;
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or JsonException)
        {
            throw PanelException.Invalid("分享码或 .ktcz JSON 格式无效，请复制完整配置。");
        }
    }

    private static byte[] Inflate(string data)
    {
        if (data.Length == 0 || data.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
            throw new FormatException();
        string b64 = data.Replace('-', '+').Replace('_', '/').PadRight((data.Length + 3) / 4 * 4, '=');
        byte[] bytes = Convert.FromBase64String(b64);
        // Early browser builds shared the same portable JSON as plain base64url.
        if (!bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x1f, 0x8b])) return bytes;
        using var compressed = new MemoryStream(bytes);
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var output = new MemoryStream();
        byte[] buffer = new byte[4096];
        int count;
        while ((count = gzip.Read(buffer)) > 0)
        {
            if (output.Length + count > MaxJsonBytes) throw PanelException.Invalid("分享码解压后超过大小限制。");
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }
}
