using System.Collections.Frozen;
using System.Text.Json;
using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.Core.Protocol;

public enum VcpGroup { Fast, Color, Gaming, System, Telemetry, Action }
public enum VcpAccess { ReadWrite, Conditional, ReadOnly, Action }

[Flags]
public enum KtcInputCapabilities
{
    OsdStyle = 1 << 6,
    Mprt = 1 << 7,
    HdrOptions = 1 << 12,
    ProfessionalColorTempLimit = 1 << 14
}

public sealed class VcpFeatureDescriptor
{
    internal VcpFeatureDescriptor(string key, byte code, VcpGroup group, VcpAccess access,
        int min, int max, int step = 1, bool boolean = false, string[]? labels = null,
        Func<MonitorFeatures, int?>? get = null, Action<MonitorFeatures, int?>? set = null)
    {
        Key = key;
        Code = code;
        Group = group;
        Access = access;
        Min = min;
        Max = max;
        Step = step;
        IsBoolean = boolean;
        Labels = (labels ?? []).Select((label, i) => KeyValuePair.Create(min + i * step, label))
            .Where(entry => entry.Value.Length > 0).ToFrozenDictionary();
        GetValue = get;
        SetValue = set;
    }

    public string Key { get; }
    public byte Code { get; }
    public VcpGroup Group { get; }
    public VcpAccess Access { get; }
    public int Min { get; }
    public int Max { get; }
    public int Step { get; }
    public bool IsBoolean { get; }
    public IReadOnlyDictionary<int, string> Labels { get; }
    public bool IsWritable => Access is VcpAccess.ReadWrite or VcpAccess.Conditional;
    public bool IsReadable => Access != VcpAccess.Action;
    internal Func<MonitorFeatures, int?>? GetValue { get; }
    internal Action<MonitorFeatures, int?>? SetValue { get; }

    internal object? ToWire(int? value) => value is null ? null : IsBoolean ? value != 0 : (object)value.Value;

    internal int Validate(object value)
    {
        int integer = value switch
        {
            bool b when IsBoolean => b ? 1 : 0,
            int i => i,
            uint u when u <= int.MaxValue => (int)u,
            JsonElement { ValueKind: JsonValueKind.Number } j when j.TryGetInt32(out var i) => i,
            JsonElement { ValueKind: JsonValueKind.True or JsonValueKind.False } j when IsBoolean => j.GetBoolean() ? 1 : 0,
            _ => throw new ArgumentException($"无效的 {Key} 值类型。", nameof(value))
        };
        if (integer < Min || integer > Max || (integer - Min) % Step != 0)
            throw new ArgumentOutOfRangeException(nameof(value), integer, $"{Key} 范围 {Min}..{Max}，步进 {Step}。");
        return integer;
    }
}
