using KtcZowiePanel.Core.Engine;
using KtcZowiePanel.Core.Models;
using KtcZowiePanel.Core.Transport;

namespace KtcZowiePanel.Core.Tests;

public class ControllerTests
{
    [Fact]
    public async Task FullSyncReadsActualStateAndIdentityWithoutAnyWrites()
    {
        await using var rig = await Rig.Open();
        IMonitorController controller = rig.Controller;
        Assert.Equal(399.98, controller.CurrentMonitor.RefreshRateHz);
        Assert.Equal(688, controller.CurrentMonitor.UsageHours);
        Assert.Contains("(monitor)", controller.CurrentMonitor.CapabilitiesRaw);
        Assert.Equal("DisplayPort", controller.CurrentMonitor.ConnectorType);
        Assert.True(controller.CurrentMonitor.DdcAvailable);
        Assert.Equal("synced", controller.CurrentTelemetry.SyncState);
        Assert.NotNull(controller.CurrentTelemetry.LastFullSyncAt);
        Assert.Equal(80, controller.CurrentFeatures.Brightness);
        Assert.True(controller.CurrentFeatures.Mprt);
        Assert.Null(controller.CurrentFeatures.OverdriveUser);
        Assert.Null(controller.CurrentFeatures.InputSource);
        Assert.Empty(rig.Writes);
        Assert.DoesNotContain(rig.Device.Calls, c => c.Code is 0x04 or 0x0A or 0xBF);
        var raw = await controller.RawVcpGetAsync(0x60);
        Assert.Equal(20672, raw.Max);
        rig.Device.Set(0x60, 15);
        rig.Device.Set(0xE0, 6);
        rig.Device.Fail("GET", 0xBF, 3);
        var synced = await controller.SyncAllAsync(force: true);
        Assert.Equal(15, synced.Features.InputSource);
        Assert.Null(synced.Features.OverdriveUser);
        synced.Features.SixAxisHue.Red = 0;
        Assert.Equal(60, controller.CurrentFeatures.SixAxisHue.Red);
    }

    [Fact]
    public async Task SelectionPrefersEdidThenPrivateIdOverAnUnrelatedMonitor()
    {
        var unknown = new DdcMonitor("DISPLAY2", "unknown", "Generic", 0, true);
        var ktcById = new DdcMonitor("DISPLAY3", "anonymous", "Generic", 0, true);
        await using var rig = await Rig.Open(f =>
        {
            f.Devices = [unknown, ktcById];
            f.Set(0xBD, 1428, ktcById.DeviceId, 32224);
        });
        Assert.Equal("anonymous", rig.Controller.CurrentMonitor.Id);
        Assert.True(rig.Controller.CurrentMonitor.IsKtc25M1);
        Assert.Equal("SKG", rig.Controller.CurrentMonitor.Manufacturer);
        Assert.DoesNotContain(rig.Device.Calls, c => c.DeviceId == "unknown" && c.Code != 0xBD);
        rig.Device.Devices = [unknown, FakeDdcTransport.Ktc];
        var switched = await rig.Controller.SyncAllAsync(force: true);
        Assert.Equal(FakeDdcTransport.Ktc.DeviceId, switched.Monitor.Id);
        rig.Device.Devices = [];
        var unplugged = await rig.Controller.SyncAllAsync(force: true);
        Assert.False(unplugged.Monitor.Connected);
        Assert.Equal("disconnected", unplugged.Telemetry.SyncState);
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task FirmwareRefusalGetsTwoVerificationCyclesAndReportsActualContext()
    {
        await using var rig = await Rig.Open(f =>
        {
            f.Set(0xE9, 1);
            f.Set(0xF3, 1);
            f.Accept = c => c.Code != 0x10;
        });
        var events = new List<MonitorStateChangedEventArgs>();
        rig.Controller.StateChanged += (_, e) => events.Add(e);
        var rejected = await rig.Controller.SetFeatureAsync("brightness", 20);
        Assert.False(rejected.Accepted);
        Assert.Equal(80, rejected.ActualValue);
        Assert.Equal(80, rejected.Features.Brightness);
        Assert.Equal(20, rejected.RequestedValue);
        Assert.Equal(2, rig.Writes.Length);
        var hint = rig.Controller.CurrentTelemetry.HardwareLocks["brightness"];
        Assert.Equal(rejected.LockedReason, hint.Reason);
        foreach (var context in new[] { "MPRT", "HDR", "DCR", "#2" }) Assert.Contains(context, hint.Reason);
        Assert.Contains(events, e => e.Source == "write_verify" && e.Features.Brightness == 80);
        rig.Device.Accept = _ => true;
        var accepted = await rig.Controller.SetFeatureAsync("brightness", 30);
        Assert.True(accepted.Accepted);
        Assert.Equal(30, rig.Controller.CurrentFeatures.Brightness);
        Assert.Empty(rig.Controller.CurrentTelemetry.HardwareLocks);
    }

    [Fact]
    public async Task SecondSuccessfulVerificationDoesNotLeaveAHardwareLock()
    {
        await using var rig = await Rig.Open();
        int attempts = 0;
        rig.Device.Accept = _ => ++attempts > 1;
        var result = await rig.Controller.SetFeatureAsync("contrast", 1);
        Assert.True(result.Accepted);
        Assert.Equal(1, result.ActualValue);
        Assert.Equal(2, attempts);
        Assert.Empty(rig.Controller.CurrentTelemetry.HardwareLocks);
    }

    [Fact]
    public async Task ChangingLockContextExpiresTheOldFirmwareHint()
    {
        await using var rig = await Rig.Open(f => f.Accept = c => c.Code != 0x10);
        await rig.Controller.SetFeatureAsync("brightness", 20);
        Assert.Contains("MPRT", rig.Controller.CurrentTelemetry.HardwareLocks["brightness"].Reason);
        await rig.Controller.SetFeatureAsync("mprt", false);
        Assert.DoesNotContain("brightness", rig.Controller.CurrentTelemetry.HardwareLocks.Keys);
    }

    [Fact]
    public async Task InvalidInputReadbackDoesNotReplayAnUnverifiableSourceSwitch()
    {
        await using var rig = await Rig.Open(f => f.Accept = c => c.Code != 0x60);
        var result = await rig.Controller.SetFeatureAsync("inputSource", 17);
        Assert.False(result.Accepted);
        Assert.Equal(0, result.ActualValue);
        Assert.Null(result.Features.InputSource);
        Assert.Empty(rig.Controller.CurrentTelemetry.HardwareLocks);
        Assert.Single(rig.Writes);
    }

    [Fact]
    public async Task UnknownOverdriveModeNeverProbesTheConditionalUserRegister()
    {
        await using var rig = await Rig.Open(f => f.Fail("GET", 0xE0, 3));
        Assert.Null(rig.Controller.CurrentFeatures.OverdriveUser);
        Assert.DoesNotContain(rig.Device.Calls, c => c.Code == 0xBF);
        Assert.Equal("degraded", rig.Controller.CurrentTelemetry.SyncState);
    }

    [Fact]
    public async Task CancellingAfterSetStillPublishesVerifiedHardwareValue()
    {
        await using var rig = await Rig.Open(timings: Rig.Fast with { VerifyMs = 25 });
        using var cancel = new CancellationTokenSource();
        rig.Device.AfterWrite = _ => cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Controller.SetFeatureAsync("brightness", 20, cancel.Token));
        await rig.Controller.RawVcpGetAsync(0xC0); // Wait behind the in-flight verification.
        Assert.Equal(20, rig.Controller.CurrentFeatures.Brightness);
        Assert.Contains(rig.Controller.GetRecentLogs(), l => l.Op == "VERIFY" && l.ActualValue == 20);
    }

    [Fact]
    public async Task MasterWritePublishesVerifiedAndCascadedHardwareValues()
    {
        await using var rig = await Rig.Open(f => f.AfterWrite = call =>
        {
            if (call.Code == 0xE1) { f.Set(0x10, 42); f.Set(0xCF, 1); }
        });
        var events = new List<MonitorStateChangedEventArgs>();
        rig.Controller.StateChanged += (_, e) => events.Add(e);
        var result = await rig.Controller.SetFeatureAsync("mprt", false);
        Assert.True(result.Accepted);
        Assert.Equal(false, result.ActualValue);
        Assert.Equal(42, result.Features.Brightness);
        Assert.True(result.Features.AdaptiveSync);
        Assert.Equal(new[] { "write_verify", "cascade" }, events.Select(e => e.Source));
        Assert.Contains("adaptiveSync", events[1].ChangedKeys);
        Assert.Contains("brightness", events[1].ChangedKeys);
        Assert.Equal(new[] { "0xCF", "0x10", "0xF3", "0xE9", "0xE0" },
            rig.Controller.GetRecentLogs().Where(l => l.Op == "CASCADE").Select(l => l.VcpHex));
    }

    [Theory]
    [InlineData(0x04)]
    [InlineData(0xD6)]
    [InlineData(0x0A)]
    [InlineData(0xBD)]
    [InlineData(0x01)]
    [InlineData(0xCC)]
    public async Task RawDiagnosticWritesEnforceTheAllowlist(byte code)
    {
        await using var rig = await Rig.Open();
        var raw = await rig.Controller.RawVcpSetAsync(code, 1);
        Assert.False(raw.Ok);
        Assert.NotNull(raw.Error);
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task OnlyConfirmedDedicatedResetCanWriteFactoryCode()
    {
        await using var rig = await Rig.Open(f => f.AfterWrite = call => f.Set(0x10, 17));
        await Assert.ThrowsAsync<ArgumentException>(() => rig.Controller.FactoryResetAsync(false));
        await Assert.ThrowsAsync<ArgumentException>(() => rig.Controller.SetFeatureAsync("factoryReset", 1));
        Assert.Empty(rig.Writes);
        var reset = await rig.Controller.FactoryResetAsync(true); // Fake transport only.
        Assert.Equal(17, reset.Brightness);
        Assert.Equal("RESET", Assert.Single(rig.Writes).Op);
        Assert.Equal(0x04, rig.Writes[0].Code);
        Assert.Contains(rig.Controller.GetRecentLogs(), l => l.Op == "CASCADE" && l.VcpHex == "0xC0");
        await rig.Controller.ResetCurrentModeAsync();
        Assert.Equal(0x0A, rig.Writes[1].Code);
    }

    [Fact]
    public async Task RejectsInvalidStepsAndRangesBeforeTouchingTheBus()
    {
        await using var rig = await Rig.Open();
        rig.Device.Calls.Clear();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Controller.SetFeatureAsync("blackEqualizer", 64));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Controller.SetFeatureAsync("inputSource", 0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Controller.SetFeatureAsync("gameTimer", 6));
        var bad = await rig.Controller.RawVcpSetAsync(0xFB, 1);
        Assert.False(bad.Ok);
        Assert.Empty(rig.Device.Calls);
        var good = await rig.Controller.RawVcpSetAsync(0xFB, 25);
        Assert.True(good.Ok);
        Assert.Equal(25, good.ReadbackCurrent);
        Assert.Equal(25, rig.Controller.CurrentFeatures.BlueLightFilter);
    }

    [Fact]
    public async Task OnDemandCapabilitiesAndFastSyncSkipRedundantTelemetry()
    {
        var fake = new FakeDdcTransport();
        await using var controller = new MonitorController(fake, new FakeDisplayInfoProvider(), Rig.Fast)
        {
            AutoReadCapabilities = false,
            IncludeRedundantTelemetryInSync = false
        };
        controller.SetPollingMode("paused");
        await controller.InitializeAsync();
        Assert.Null(controller.CurrentMonitor.CapabilitiesRaw);
        Assert.Equal(688, controller.CurrentMonitor.UsageHours);
        Assert.DoesNotContain(fake.Calls, c => c.Code is 0x22 or 0x32 or 0xAE or 0x7C or 0xD6 or 0xCB);

        // Second non-forced sync skips 0xC0 usageHours since it is already known.
        fake.Calls.Clear();
        await controller.SyncAllAsync(force: false);
        Assert.DoesNotContain(fake.Calls, c => c.Code == 0xC0);

        // Explicit on-demand capabilities read populates MonitorIdentity.
        string? raw = await controller.ReadCapabilitiesAsync();
        Assert.Contains("(monitor)", raw);
        Assert.Contains("(monitor)", controller.CurrentMonitor.CapabilitiesRaw);
    }

    [Fact]
    public async Task SeededCapabilitiesAreRestoredWithoutIssuingCapabilitiesRead()
    {
        var fake = new FakeDdcTransport();
        await using var controller = new MonitorController(fake, new FakeDisplayInfoProvider(), Rig.Fast)
        {
            AutoReadCapabilities = true
        };
        controller.SeedCachedCapabilities(FakeDdcTransport.Ktc.DeviceId, "(cached-caps)");
        controller.SetPollingMode("paused");
        await controller.InitializeAsync();
        Assert.Equal("(cached-caps)", controller.CurrentMonitor.CapabilitiesRaw);
        Assert.DoesNotContain(fake.Calls, c => c.Op == "CAPS");
    }

    [Fact]
    public async Task InvalidHandleErrorTriggersInPlaceRediscoveryAndRecoversWrite()
    {
        await using var rig = await Rig.Open();
        bool threwOnce = false;
        rig.Device.Before = call =>
        {
            if (call.Op == "SET" && call.Code == 0x10 && !threwOnce)
            {
                threwOnce = true;
                throw new System.ComponentModel.Win32Exception(unchecked((int)0xC0262583), "Invalid physical monitor handle");
            }
        };
        var result = await rig.Controller.SetFeatureAsync("brightness", 66);
        Assert.True(result.Accepted);
        Assert.Equal(66, result.ActualValue);
        Assert.Equal(66, rig.Controller.CurrentFeatures.Brightness);
    }

    [Fact]
    public async Task ApplySnapshotSkipsRedundantVerifyForUntouchedFieldsWhenNoMasterChanges()
    {
        await using var rig = await Rig.Open();
        rig.Controller.SetPollingMode("active");
        // Perform a sync so cache is fresh, then apply a snapshot changing only contrast while brightness matches.
        await rig.Controller.SyncAllAsync();
        rig.Device.Calls.Clear();

        var snap = new ProfileSnapshot { Brightness = 80, Contrast = 62 };
        var res = await rig.Controller.ApplySnapshotAsync(snap);

        Assert.Empty(res.Mismatches);
        Assert.Equal(62, rig.Controller.CurrentFeatures.Contrast);
        // Brightness was already 80 in fresh cache and no cascade master changed -> zero GET/SET on 0x10!
        Assert.DoesNotContain(rig.Device.Calls, c => c.Code == 0x10);
        // Contrast changed -> SET + VERIFY(GET) on 0x12.
        Assert.Contains(rig.Device.Calls, c => c.Op == "SET" && c.Code == 0x12);
        Assert.Contains(rig.Device.Calls, c => c.Op == "GET" && c.Code == 0x12);
    }

    [Fact]
    public async Task ApplySnapshotRetriesBurstDroppedRegisterAndConverges()
    {
        int setAttempts = 0;
        var fastWithVerify = Rig.Fast with { VerifyMs = 1 };
        await using var rig = await Rig.Open(fake =>
        {
            fake.Accept = call =>
            {
                if (call.Op == "SET" && call.Code == 0x10)
                {
                    setAttempts++;
                    // Simulate MStar MCU silently dropping the first write in a burst.
                    return setAttempts > 1;
                }
                return true;
            };
        }, timings: fastWithVerify);

        var res = await rig.Controller.ApplySnapshotAsync(new ProfileSnapshot { Brightness = 64, Contrast = 58 });

        Assert.Empty(res.Mismatches);
        Assert.Equal(2, setAttempts);
        Assert.Equal(64, rig.Controller.CurrentFeatures.Brightness);
        Assert.Equal(58, rig.Controller.CurrentFeatures.Contrast);
    }

    [Fact]
    public async Task ApplySnapshotGroupsStalePreReadsBeforeBurstWritesWithoutInterleaving()
    {
        var fastWithVerify = Rig.Fast with { VerifyMs = 1 };
        await using var rig = await Rig.Open(timings: fastWithVerify);
        // Simulate returning from idle so non-mode cache is stale.
        rig.Controller.SetPollingMode("idle");
        rig.Controller.SetPollingMode("active");
        rig.Device.Calls.Clear();

        var res = await rig.Controller.ApplySnapshotAsync(new ProfileSnapshot
        {
            Brightness = 70,
            Contrast = 56,
            BlackEqualizer = 50,
            Sharpness = 7
        });

        Assert.Empty(res.Mismatches);
        var calls = rig.Device.Calls.ToArray();
        int firstSetIdx = Array.FindIndex(calls, c => c.Op == "SET");
        int lastSetIdx = Array.FindLastIndex(calls, c => c.Op == "SET");
        Assert.True(firstSetIdx >= 4, $"Expected all 4 stale pre-read GETs before first SET, got firstSetIdx={firstSetIdx}");
        // Between first SET and last SET, zero GETs should be interleaved.
        var midCalls = calls[firstSetIdx..(lastSetIdx + 1)];
        Assert.All(midCalls, c => Assert.Equal("SET", c.Op));
    }

    [Fact]
    public async Task BlackLevelRgbRegistersSupportReadWriteAndBatchApply()
    {
        await using var rig = await Rig.Open();
        Assert.Equal(50, rig.Controller.CurrentFeatures.BlackLevelRed);
        Assert.Equal(50, rig.Controller.CurrentFeatures.BlackLevelGreen);
        Assert.Equal(50, rig.Controller.CurrentFeatures.BlackLevelBlue);

        var res = await rig.Controller.ApplySnapshotAsync(new ProfileSnapshot
        {
            BlackLevelRed = 54,
            BlackLevelGreen = 48,
            BlackLevelBlue = 52
        });

        Assert.Empty(res.Mismatches);
        Assert.Equal(54, rig.Controller.CurrentFeatures.BlackLevelRed);
        Assert.Equal(48, rig.Controller.CurrentFeatures.BlackLevelGreen);
        Assert.Equal(52, rig.Controller.CurrentFeatures.BlackLevelBlue);
    }

    [Fact]
    public async Task TimingReportDecodesStatusFlagsAndFrequencies()
    {
        await using var rig = await Rig.Open();
        rig.Device.TimingReportValue = new(44440, 39502, 0x03);
        var stable = await rig.Controller.GetTimingReportAsync();
        Assert.NotNull(stable);
        Assert.True(stable.Value.Stable);
        Assert.False(stable.Value.Unstable);
        Assert.False(stable.Value.OutOfRange);
        Assert.Equal(444.40, stable.Value.HorizontalKhz);
        Assert.Equal(395.02, stable.Value.VerticalHz);

        rig.Device.TimingReportValue = new(27270, 23837, 0x43);
        var settling = await rig.Controller.GetTimingReportAsync();
        Assert.True(settling!.Value.Unstable);
        Assert.False(settling.Value.Stable);

        rig.Device.TimingReportValue = new(50000, 40000, 0x83);
        var oor = await rig.Controller.GetTimingReportAsync();
        Assert.True(oor!.Value.OutOfRange);
        Assert.False(oor.Value.Stable);
    }

    [Fact]
    public async Task InvalidateFreshCacheForcesLiveReadAfterNvramReload()
    {
        var fastWithVerify = Rig.Fast with { VerifyMs = 1 };
        await using var rig = await Rig.Open(timings: fastWithVerify);
        rig.Controller.SetPollingMode("active");
        await rig.Controller.SyncAllAsync();

        // Simulate 25M1 reloading NVRAM brightness=90 behind our back after a refresh-rate switch.
        rig.Device.Set(0x10, 90);
        rig.Controller.InvalidateFreshCache();

        var res = await rig.Controller.ApplySnapshotAsync(new ProfileSnapshot { Brightness = 80 });
        Assert.Empty(res.Mismatches);
        Assert.Equal(80, rig.Controller.CurrentFeatures.Brightness);
        Assert.Contains(rig.Device.Calls, c => c.Op == "SET" && c.Code == 0x10 && c.Value == 80);
    }
}
