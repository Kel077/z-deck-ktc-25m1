using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace KtcZowiePanel.Core.Models;

public static class IpcJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type != typeof(ProfileSnapshot) && info.Type != typeof(PartialSixAxisValues))
                return;
            foreach (var property in info.Properties)
            {
                property.ShouldSerialize = property.Name == "overdriveUser"
                    ? (instance, _) => ((ProfileSnapshot)instance).HasOverdriveUser
                    : (_, value) => value is not null;
            }
        });
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = resolver
        };
        options.MakeReadOnly();
        return options;
    }
}
