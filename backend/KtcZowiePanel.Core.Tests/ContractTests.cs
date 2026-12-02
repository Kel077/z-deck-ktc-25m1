using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Protocol;
using KtcZowiePanel.Core.Transport;

namespace KtcZowiePanel.Core.Tests;

public class ContractTests
{
    private static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value, IpcJson.Options);

    private static void Fields(JsonElement item, string names) =>
        Assert.Equal(names.Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(), item.EnumerateObject().Select(p => p.Name).Order());

    [Fact]
    public void PublicControllerMatchesHostSignaturesAndOptionalDefaults()
    {
        var api = typeof(IMonitorController);
        Assert.True(typeof(IAsyncDisposable).IsAssignableFrom(api));
        Assert.True(api.IsAssignableFrom(typeof(MonitorController)));
        Assert.NotNull(typeof(MonitorController).GetConstructor([typeof(IDdcTransport), typeof(IDisplayInfoProvider)]));
        Assert.Equal(typeof(MonitorController), typeof(MonitorController).GetMethod("CreateDefault", Type.EmptyTypes)!.ReturnType);
        Assert.Equal(typeof(MonitorIdentity), api.GetProperty("CurrentMonitor")!.PropertyType);
        Assert.Equal(typeof(MonitorFeatures), api.GetProperty("CurrentFeatures")!.PropertyType);
        Assert.Equal(typeof(SyncTelemetry), api.GetProperty("CurrentTelemetry")!.PropertyType);
        Assert.Equal(typeof(EventHandler<BusLogEntry>), api.GetEvent("BusLogAdded")!.EventHandlerType);
        Assert.Equal(typeof(EventHandler<MonitorStateChangedEventArgs>), api.GetEvent("StateChanged")!.EventHandlerType);
        Assert.Equal(typeof(EventHandler<MonitorConnectionChangedEventArgs>), api.GetEvent("ConnectionChanged")!.EventHandlerType);

        var ct = typeof(CancellationToken);
        void Method(string name, Type result, params Type[] args) =>
            Assert.Equal(result, api.GetMethod(name, args)!.ReturnType);
        Method("GetRecentLogs", typeof(IReadOnlyList<BusLogEntry>), typeof(int));
        Method("InitializeAsync", typeof(Task), ct);
        Method("SetPollingMode", typeof(void), typeof(string));
        Method("SyncAllAsync", typeof(Task<(MonitorIdentity, MonitorFeatures, SyncTelemetry)>), typeof(bool), ct);
        Method("SetFeatureAsync", typeof(Task<SetFeatureResult>), typeof(string), typeof(object), ct);
        Method("SetColorVibranceAsync", typeof(Task<MonitorFeatures>), typeof(int), ct);
        Method("ResetSixAxisAsync", typeof(Task<MonitorFeatures>), typeof(string), ct);
        Method("ApplySnapshotAsync", typeof(Task<ApplySnapshotResult>), typeof(ProfileSnapshot), typeof(string), ct);
        Method("ResetCurrentModeAsync", typeof(Task<MonitorFeatures>), ct);
        Method("FactoryResetAsync", typeof(Task<MonitorFeatures>), typeof(bool), ct);
        Method("RawVcpGetAsync", typeof(Task<RawVcpReadResult>), typeof(byte), ct);
        Method("RawVcpSetAsync", typeof(Task<RawVcpWriteResult>), typeof(byte), typeof(uint), ct);
        var sync = api.GetMethod("SyncAllAsync")!;
        Assert.Equal(new[] { "Monitor", "Features", "Telemetry" },
            sync.ReturnParameter.GetCustomAttribute<TupleElementNamesAttribute>()!.TransformNames);
        Assert.Equal(false, sync.GetParameters()[0].DefaultValue);
        Assert.Equal(200, api.GetMethod("GetRecentLogs")!.GetParameters()[0].DefaultValue);
        Assert.Equal("profile_apply", api.GetMethod("ApplySnapshotAsync")!.GetParameters()[1].DefaultValue);
        Assert.All(api.GetMethods().Where(m => m.Name.EndsWith("Async")).Select(m => m.GetParameters()[^1]),
            token => { Assert.Equal("ct", token.Name); Assert.True(token.IsOptional); });
    }

    [Fact]
    public void IdentityFeaturesAndTelemetryMatchTheWireContract()
    {
        var identity = Json(new MonitorIdentity());
        Fields(identity, "id modelName displayTitle manufacturer devicePath isKtc25M1 connected ddcAvailable width height targetWidth targetHeight refreshRateHz pixelClockHz hTotal vTotal vBlankUs bitsPerPixel bitsPerChannel colorEncoding scalingMode hdrSupported windowsHdrEnabled wcgSupported wcgActive sdrWhiteLevelNits connectorType usageHours capabilitiesRaw");
        Assert.Equal(JsonValueKind.Null, identity.GetProperty("capabilitiesRaw").ValueKind);
        Assert.Equal(JsonValueKind.Null, identity.GetProperty("usageHours").ValueKind);

        var features = Json(new MonitorFeatures());
        Fields(features, "displayMode brightness contrast blackEqualizer sharpness overdrive overdriveUser mprt colorTemp colorTempRed colorTempGreen colorTempBlue blackLevelRed blackLevelGreen blackLevelBlue gamma colorSpace colorDomain blueLightFilter dcr hdr hdrActive sixAxisHue sixAxisSaturation adaptiveSync overclock fpsCounter gameTimer crosshair inputSource aspectRatio volume mute indicatorLight osdHPos osdVPos osdTimeout osdTransparency osdStyle osdLanguage");
        foreach (string key in "mprt dcr hdrActive adaptiveSync overclock fpsCounter mute indicatorLight".Split(' '))
            Assert.Equal(JsonValueKind.False, features.GetProperty(key).ValueKind);
        Assert.Equal(JsonValueKind.Number, features.GetProperty("hdr").ValueKind);
        Assert.Equal(JsonValueKind.Null, features.GetProperty("inputSource").ValueKind);
        Assert.Equal(JsonValueKind.Null, features.GetProperty("overdriveUser").ValueKind);
        Fields(features.GetProperty("sixAxisHue"), "red yellow green cyan blue magenta");
        Assert.All(features.GetProperty("sixAxisSaturation").EnumerateObject(), p => Assert.Equal(50, p.Value.GetInt32()));

        var telemetry = Json(new SyncTelemetry());
        Fields(telemetry, "syncState lastFullSyncAt lastExternalOsdChangeAt lastExternalChangedKeys avgBusLatencyMs queueDepth pollingMode hardwareLocks");
        Assert.Equal(JsonValueKind.Null, telemetry.GetProperty("lastExternalOsdChangeAt").ValueKind);
        Fields(Json(new FeatureLockInfo()), "key reason detectedAt");
        Fields(Json(new MonitorStateChangedEventArgs("cascade", [], new(), new())), "source changedKeys features telemetry");
        Fields(Json(new MonitorConnectionChangedEventArgs(new(), new())), "monitor telemetry");
    }

    [Fact]
    public void OptionalDiagnosticAndResultFieldsHaveExactNamesAndPresence()
    {
        Fields(Json(new BusLogEntry()), "id timestamp op vcpHex featureKey latencyMs ok");
        Fields(Json(new BusLogEntry { RequestedValue = 0, ActualValue = 0, MaxValue = 100, Note = "" }),
            "id timestamp op vcpHex featureKey requestedValue actualValue maxValue latencyMs ok note");
        Fields(Json(new SetFeatureResult()), "accepted key requestedValue actualValue features");
        Fields(Json(new SetFeatureResult { LockedReason = "locked" }), "accepted key requestedValue actualValue lockedReason features");
        Fields(Json(new RawVcpReadResult(16, 20, 100, 0, 3)), "vcpCode current max vcpType latencyMs");
        Fields(Json(new RawVcpWriteResult { Ok = false, Error = "details" }), "ok");
        Fields(Json(new RawVcpWriteResult { Ok = true, ReadbackCurrent = 0 }), "ok readbackCurrent");
        Fields(Json(new ApplySnapshotResult([], new())), "mismatches features");
        Fields(Json(new ProfileMismatch("brightness", 0, null)), "key expected actual");
    }

    [Fact]
    public void SparseProfileRoundTripsNullFalseZeroAndPartialAxes()
    {
        const string input = """{"brightness":0,"mprt":false,"overdriveUser":null,"sixAxisHue":{"red":0}}""";
        var sparse = JsonSerializer.Deserialize<ProfileSnapshot>(input, IpcJson.Options)!;
        var output = Json(sparse);
        Fields(output, "brightness mprt overdriveUser sixAxisHue");
        Fields(output.GetProperty("sixAxisHue"), "red");
        Assert.Equal(JsonValueKind.Null, output.GetProperty("overdriveUser").ValueKind);
        Assert.False(output.GetProperty("mprt").GetBoolean());
        Fields(Json(new ProfileSnapshot()), "");
        var features = new MonitorFeatures();
        var capture = features.ToProfileSnapshot();
        Fields(Json(capture), "displayMode brightness contrast blackEqualizer sharpness overdrive overdriveUser mprt colorTemp colorTempRed colorTempGreen colorTempBlue blackLevelRed blackLevelGreen blackLevelBlue gamma colorSpace blueLightFilter dcr adaptiveSync aspectRatio sixAxisHue sixAxisSaturation");
        features.SixAxisHue.Red = 7;
        Assert.Equal(50, capture.SixAxisHue!.Red);
        var clone = features.DeepClone();
        clone.SixAxisSaturation.Yellow = 1;
        Assert.Equal(50, features.SixAxisSaturation.Yellow);
    }

    [Fact]
    public void SpecRegisterNumbersAndAccessAreComplete()
    {
        const string pairs = """
            DC:displayMode 10:brightness 12:contrast 2E:blackEqualizer 87:sharpness E0:overdrive BF:overdriveUser E1:mprt
            14:colorTemp 16:colorTempRed 18:colorTempGreen 1A:colorTempBlue 6C:blackLevelRed 6E:blackLevelGreen 70:blackLevelBlue 72:gamma F1:colorSpace FD:colorDomain FB:blueLightFilter F3:dcr E9:hdr 01:hdrActive
            9B:sixAxisHue.red 9C:sixAxisHue.yellow 9D:sixAxisHue.green 9E:sixAxisHue.cyan 9F:sixAxisHue.blue A0:sixAxisHue.magenta
            59:sixAxisSaturation.red 5A:sixAxisSaturation.yellow 5B:sixAxisSaturation.green 5C:sixAxisSaturation.cyan 5D:sixAxisSaturation.blue 5E:sixAxisSaturation.magenta
            CF:adaptiveSync E3:overclock E4:fpsCounter AF:gameTimer D8:crosshair
            60:inputSource DB:aspectRatio 63:volume 8D:mute EA:indicatorLight 90:osdHPos AD:osdVPos 3F:osdTimeout A7:osdTransparency BE:osdStyle CB:osdLanguage
            22:resWidth 32:resHeight C0:usageHours BD:deviceId 0A:resetCurrentMode 04:factoryReset D6:powerMode AE:verticalFrequency 7C:displayFrequency
            """;
        var expected = pairs.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Order();
        Assert.Equal(expected, Ktc25M1VcpMap.All.Select(f => $"{f.Code:X2}:{f.Key}").Order());
        Assert.Equal(5, Ktc25M1VcpMap.ByKey["blackEqualizer"].Step);
        Assert.Equal(25, Ktc25M1VcpMap.ByKey["blueLightFilter"].Step);
        Assert.Equal(5, Ktc25M1VcpMap.ByKey["osdTimeout"].Step);
        Assert.Equal("FPS2", Ktc25M1VcpMap.ByCode[0xDC].Labels[8]);
        Assert.Equal("User", Ktc25M1VcpMap.ByCode[0xE0].Labels[6]);
        Assert.Equal(new[] { 15, 16, 17, 18 }, Ktc25M1VcpMap.ByCode[0x60].Labels.Keys.Order());
        Assert.Equal(20672, (int)(KtcInputCapabilities.OsdStyle | KtcInputCapabilities.Mprt |
            KtcInputCapabilities.HdrOptions | KtcInputCapabilities.ProfessionalColorTempLimit));
        Assert.All(Ktc25M1VcpMap.All.Where(f => f.Group is VcpGroup.Action or VcpGroup.Telemetry), f => Assert.False(f.IsWritable));
    }

    [Theory]
    [InlineData(0xE1, 1, "CF 10 F3 E9 E0", 300)]
    [InlineData(0xCF, 1, "E1 DB", 300)]
    [InlineData(0xE9, 1, "01 10 12 2E E1 F1 72 14", 600)]
    [InlineData(0xF1, 1, "DC E1 10 12 2E 87 14 16 18 1A 72 FB 9B 9C 9D 9E 9F A0 59 5A 5B 5C 5D 5E", 300)]
    [InlineData(0x14, 4, "16 18 1A FB", 300)]
    [InlineData(0xF3, 1, "10 12 E1", 300)]
    [InlineData(0xE0, 6, "BF", 0)]
    [InlineData(0xE0, 3, "", 0)]
    public void CascadeMatchesHardwareMatrix(byte code, int value, string hex, int delay)
    {
        Assert.Equal(hex, string.Join(" ", CascadeMatrix.Get(code, value).Select(f => $"{f.Code:X2}")));
        Assert.Equal(delay, CascadeMatrix.DelayMilliseconds(code));
    }

    [Fact]
    public void ModeAndResetCascadesCoverTheirEntireGroups()
    {
        var mode = Ktc25M1VcpMap.All.Where(f => f.Group is VcpGroup.Fast or VcpGroup.Color or VcpGroup.Gaming);
        Assert.Equal(mode, CascadeMatrix.Get(0xDC, 1));
        foreach (byte code in new byte[] { 0x04, 0x0A })
        {
            Assert.Equal(Ktc25M1VcpMap.All.Where(f => f.IsReadable), CascadeMatrix.Get(code, 1));
            Assert.Equal(1000, CascadeMatrix.DelayMilliseconds(code));
        }
    }
}
