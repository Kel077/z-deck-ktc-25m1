using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.Core.Tests;

public class ProfileTests
{
    [Fact]
    public async Task AppliesInSafeOrderAndSkipsUnchangedValuesAfterModeCascades()
    {
        await using var rig = await Rig.Open(f =>
        {
            f.Set(0x14, 1);
            f.AfterWrite = call =>
            {
                if (call.Code == 0xDC) { f.Set(0x10, 9); f.Set(0x12, 47); }
            };
        });
        var sources = new List<string>();
        rig.Controller.StateChanged += (_, change) => sources.Add(change.Source);
        var result = await rig.Controller.ApplySnapshotAsync(new()
        {
            DisplayMode = 3, Mprt = false, AdaptiveSync = true, Dcr = true,
            ColorSpace = 2, ColorTemp = 4, ColorTempRed = 65, ColorTempGreen = 66, ColorTempBlue = 67,
            Gamma = 2, BlueLightFilter = 25, Brightness = 80, Contrast = 47, BlackEqualizer = 70, Sharpness = 7,
            Overdrive = 6, OverdriveUser = 77, SixAxisHue = new() { Green = 22 },
            SixAxisSaturation = new() { Magenta = 12 }, AspectRatio = 1
        });
        Assert.Empty(result.Mismatches);
        Assert.Equal(new byte[] { 0xDC, 0xE1, 0xCF, 0xF3, 0xF1, 0x14, 0x16, 0x18, 0x1A, 0x72, 0xFB,
            0x10, 0x2E, 0x87, 0xE0, 0xBF, 0x9D, 0x5E, 0xDB }, rig.Writes.Select(c => c.Code));
        Assert.Equal(80, result.Features.Brightness);
        Assert.Equal(47, result.Features.Contrast);
        Assert.Equal(22, result.Features.SixAxisHue.Green);
        Assert.Equal(60, result.Features.SixAxisHue.Red);
        Assert.Equal(77, result.Features.OverdriveUser);
        Assert.Equal(new[] { "cascade", "profile_apply" }, sources);
    }

    [Fact]
    public async Task SparseMprtEnableDisengagesVrrFirstAndAnEqualSnapshotSendsNoWrites()
    {
        await using var rig = await Rig.Open(f => { f.Set(0xE1, 0); f.Set(0xCF, 1); });
        var result = await rig.Controller.ApplySnapshotAsync(new() { Mprt = true });
        Assert.Empty(result.Mismatches);
        Assert.Equal(new byte[] { 0xCF, 0xE1 }, rig.Writes.Select(c => c.Code));
        Assert.Equal(new int?[] { 0, 1 }, rig.Writes.Select(c => c.Value));
        rig.Device.Calls.Clear();
        await rig.Controller.ApplySnapshotAsync(result.Features.ToProfileSnapshot());
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task ContradictoryVrrAndMprtRequestsReturnAFinalBooleanMismatch()
    {
        await using var rig = await Rig.Open();
        var result = await rig.Controller.ApplySnapshotAsync(new() { Mprt = true, AdaptiveSync = true });
        var mismatch = Assert.Single(result.Mismatches);
        Assert.Equal("mprt", mismatch.Key);
        Assert.Equal(true, mismatch.Expected);
        Assert.Equal(false, mismatch.Actual);
        Assert.True(result.Features.AdaptiveSync);
    }

    [Fact]
    public async Task MismatchesUseFinalReadbackIncludingLateSideEffectsAndRefusedWrites()
    {
        await using var rig = await Rig.Open(f =>
        {
            f.Accept = c => c.Code != 0x10;
            f.AfterWrite = c => { if (c.Code == 0xDB) f.Set(0x12, 48); };
        });
        var result = await rig.Controller.ApplySnapshotAsync(new()
        {
            Brightness = 31, Contrast = 52, AspectRatio = 1, OverdriveUser = 90
        });
        Assert.Equal(3, result.Mismatches.Count);
        Assert.Contains(new ProfileMismatch("brightness", 31, 80), result.Mismatches);
        Assert.Contains(new ProfileMismatch("contrast", 52, 48), result.Mismatches);
        Assert.Contains(new ProfileMismatch("overdriveUser", 90, null), result.Mismatches);
        Assert.Equal(80, result.Features.Brightness);
        Assert.Equal(48, result.Features.Contrast);
        Assert.DoesNotContain(rig.Writes, c => c.Code == 0xBF);
    }

    [Fact]
    public async Task InvalidLaterSettingPreventsAllPartialWrites()
    {
        await using var rig = await Rig.Open();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Controller.ApplySnapshotAsync(
            new() { DisplayMode = 1, SixAxisSaturation = new() { Blue = 101 } }));
        Assert.Empty(rig.Writes);
    }

    [Fact]
    public async Task RefusedMprtDisableNeverSendsAnUnsafeVrrEnable()
    {
        await using var rig = await Rig.Open(f => f.Accept = c => c.Code != 0xE1);
        var result = await rig.Controller.ApplySnapshotAsync(new() { AdaptiveSync = true, Brightness = 41 });
        Assert.Equal(new ProfileMismatch("adaptiveSync", true, false), Assert.Single(result.Mismatches));
        Assert.DoesNotContain(rig.Writes, c => c.Code == 0xCF);
        Assert.True(result.Features.Mprt);
        Assert.Equal(41, result.Features.Brightness);
    }

    [Fact]
    public async Task CancellingABatchStopsFurtherWritesAndReconcilesAlreadyAppliedSettings()
    {
        await using var rig = await Rig.Open();
        using var cancel = new CancellationTokenSource();
        rig.Device.AfterWrite = c =>
        {
            if (c.Code != 0x10) return;
            rig.Device.Set(0x12, 49);
            cancel.Cancel();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Controller.ApplySnapshotAsync(
            new() { Brightness = 17, Contrast = 44 }, ct: cancel.Token));
        await rig.Controller.RawVcpGetAsync(0xC0);
        Assert.Equal(0x10, Assert.Single(rig.Writes).Code);
        Assert.Equal(17, rig.Controller.CurrentFeatures.Brightness);
        Assert.Equal(49, rig.Controller.CurrentFeatures.Contrast);
    }

    [Fact]
    public async Task ConcurrentUserWriteCannotInterleaveAndReadersSeeCommittedProfileOnly()
    {
        await using var rig = await Rig.Open();
        var midBatch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        rig.Device.Before = c =>
        {
            if (c.Op == "SET" && c.Code == 0x12)
            {
                midBatch.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            }
        };
        var batch = rig.Controller.ApplySnapshotAsync(new() { Brightness = 20, Contrast = 21 });
        await midBatch.Task.WaitAsync(TimeSpan.FromSeconds(5));
        int whileRunning = rig.Controller.CurrentFeatures.Brightness;
        var user = rig.Controller.SetFeatureAsync("brightness", 30);
        release.Set();
        var applied = await batch;
        await user;
        Assert.Equal(80, whileRunning);
        Assert.Equal(20, applied.Features.Brightness);
        Assert.Equal(30, rig.Controller.CurrentFeatures.Brightness);
        Assert.Equal(new byte[] { 0x10, 0x12, 0x10 }, rig.Writes.Select(c => c.Code));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    [InlineData(20)]
    public async Task ColorVibranceScalesSixSaturationAxesAndPreservesHue(int level)
    {
        await using var rig = await Rig.Open(f =>
        {
            for (byte code = 0x59; code <= 0x5E; code++) f.Set(code, 37);
        });
        var result = await rig.Controller.SetColorVibranceAsync(level);
        Assert.Equal(Enumerable.Range(0x59, 6), rig.Writes.Select(c => (int)c.Code));
        Assert.All(rig.Writes, c => Assert.Equal(level * 5, c.Value));
        Assert.Equal(level * 5, result.SixAxisSaturation.Red);
        Assert.Equal(level * 5, result.SixAxisSaturation.Magenta);
        Assert.Equal(60, result.SixAxisHue.Green);
        Assert.All(rig.Writes, set => Assert.Contains(rig.Controller.GetRecentLogs(), l =>
            l.Op == "VERIFY" && l.VcpHex == $"0x{set.Code:X2}" && l.ActualValue == level * 5));
    }

    [Theory]
    [InlineData("hue", 6)]
    [InlineData("saturation", 6)]
    [InlineData("both", 12)]
    public async Task SixAxisResetTouchesOnlyTheSelectedGroup(string target, int count)
    {
        await using var rig = await Rig.Open();
        var result = await rig.Controller.ResetSixAxisAsync(target);
        Assert.Equal(count, rig.Writes.Length);
        Assert.All(rig.Writes, c => Assert.Equal(50, c.Value));
        Assert.Equal(target == "hue" ? 100 : 50, result.SixAxisSaturation.Cyan);
        Assert.Equal(target == "saturation" ? 60 : 50, result.SixAxisHue.Yellow);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => rig.Controller.SetColorVibranceAsync(21));
        await Assert.ThrowsAsync<ArgumentException>(() => rig.Controller.ResetSixAxisAsync("unknown"));
    }

    [Fact]
    public async Task ExpectedDisplayModeMismatchAbortsMidApplyWithoutPollutingNewSlot()
    {
        await using var rig = await Rig.Open(f =>
        {
            f.Set(0xDC, 2);
            int writeCount = 0;
            f.AfterWrite = c =>
            {
                writeCount++;
                if (writeCount == 4) f.Set(0xDC, 3); // User pressed physical button 3 mid-apply.
            };
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Controller.ApplySnapshotAsync(
            new()
            {
                Brightness = 95, Contrast = 60, BlackEqualizer = 65, Sharpness = 8, Gamma = 4,
                SixAxisSaturation = new() { Red = 100, Green = 92, Blue = 100 }
            },
            source: "profile_apply", expectedDisplayMode: 2));
        Assert.DoesNotContain(rig.Writes, c => c.Code == 0x5D);
    }

    [Fact]
    public async Task StaleCacheAfterIdleStillWritesTargetWhenOsdChangedExternally()
    {
        await using var rig = await Rig.Open();
        // Initial brightness is 80; entering idle invalidates non-displayMode cache freshness.
        rig.Controller.SetPollingMode("idle");
        await rig.Controller.RawVcpGetAsync(0xC0); // Flush the low-priority freshness invalidation on bus thread.
        rig.Controller.SetPollingMode("paused");
        // User physically lowered brightness via monitor OSD joystick while in idle mode.
        rig.Device.Set(0x10, 55);
        rig.Device.Calls.Clear();
        // Re-applying brightness 80 must NOT skip the write based on stale cached value 80.
        var result = await rig.Controller.ApplySnapshotAsync(new() { Brightness = 80 });
        Assert.Empty(result.Mismatches);
        Assert.Contains(rig.Writes, c => c.Code == 0x10 && c.Value == 80);
        Assert.Equal(80, result.Features.Brightness);
    }
}
