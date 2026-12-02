using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KtcZowiePanel.App;
using KtcZowiePanel.Core.Models;

namespace KtcZowiePanel.Core.Tests;

public sealed class FlagshipProfileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("zdeck-library-").FullName;
    private string LibraryPath => Path.Combine(directory, "profiles.json");
    private ProfileStore Open() => new(directory, () => []);
    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void AllEightFactoryProfilesValidateAndRoundTripThroughBothShareFormats()
    {
        var profiles = Open().Profiles;
        Assert.Equal(8, profiles.Length);
        Assert.Equal(8, profiles.Select(p => p.Id).Distinct().Count());
        foreach (var profile in profiles)
        {
            Assert.True(profile.IsBuiltIn);
            ProfileCodec.Validate(profile);
            var (code, json, _) = ProfileCodec.Export(profile);
            Assert.StartsWith("KTCZ1:", code);
            foreach (var input in new[] { code, json })
            {
                var imported = ProfileCodec.Parse(input);
                Assert.Equal(profile.Name, imported.Name);
                Assert.Equal(profile.GameTag, imported.GameTag);
                Assert.Equal(profile.Description, imported.Description);
                Assert.Equal(profile.Author, imported.Author);
                Assert.Null(imported.Slot);
                Assert.False(imported.IsBuiltIn);
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse(profile.Settings.GetRawText()), JsonNode.Parse(imported.Settings.GetRawText())));
                Assert.Equal(ProfileCodec.Snapshot(profile.Settings), ProfileCodec.Snapshot(imported.Settings));
                Assert.Equal(ProfileCodec.ExtractGpuExtensions(profile.Settings), ProfileCodec.ExtractGpuExtensions(imported.Settings));
            }
        }
    }

    [Fact]
    public void V5MigrationOnlyAppendsUnboundFlagshipsAndIsIdempotent()
    {
        var defaults = ProfileStore.BuiltIns();
        var desktop = defaults.Single(p => p.Id == "builtin-desktop");
        var userSettings = JsonNode.Parse(desktop.Settings.GetRawText())!.AsObject();
        userSettings["blueLightFilter"] = 50;
        userSettings["brightness"] = 76;
        var original = defaults.Where(p => !p.Id.StartsWith("builtin-lab-")).Select(p => p.Id switch
        {
            "builtin-desktop" => p with { UserModified = true, Settings = JsonSerializer.SerializeToElement(userSettings) },
            "builtin-cs2-vivid" => p with { Slot = "gamer1" },
            "builtin-cs2-official" => p with { Slot = "gamer2" },
            _ => p
        }).ToArray();
        var library = new ProfileLibrary(original, desktop.Id, 5, ["builtin-previously-deleted"]);
        File.WriteAllText(LibraryPath, JsonSerializer.Serialize(library, PanelJson.Pretty));

        var migrated = Open();
        var saved = File.ReadAllText(LibraryPath);
        var disk = JsonSerializer.Deserialize<ProfileLibrary>(saved, PanelJson.Wire)!;
        Assert.Equal(6, disk.BuiltInVersion);
        Assert.Equal(library.DeletedBuiltInIds, disk.DeletedBuiltInIds);
        Assert.Equal(desktop.Id, migrated.ActiveProfileId);
        Assert.Equal(8, migrated.Profiles.Length);
        Assert.Equal(JsonSerializer.Serialize(original, PanelJson.Wire),
            JsonSerializer.Serialize(migrated.Profiles.Take(5), PanelJson.Wire));
        Assert.Equal(new[] { "builtin-cs2-vivid", "builtin-cs2-official", "builtin-cs2-crisp" },
            Enumerable.Range(1, 3).Select(i => migrated.FindByDisplayMode(i)!.Id));
        Assert.All(migrated.Profiles.Skip(5), p =>
        {
            Assert.StartsWith("builtin-lab-", p.Id);
            Assert.Null(p.Slot);
            Assert.False(p.Settings.TryGetProperty("displayMode", out _));
            Assert.False(p.Settings.TryGetProperty("aspectRatio", out _));
        });
        Assert.False(migrated.Get("builtin-lab-srgb").Settings.TryGetProperty("adaptiveSync", out _));
        _ = Open();
        Assert.Equal(saved, File.ReadAllText(LibraryPath));
    }

    private sealed class RecordingGpu : IProfileGpu
    {
        public ProfileGpuExtensions State = new(57, new() { Enabled = true, ShadowLift = 2 }, null);
        public bool GameContext;
        public bool RejectMhc2;
        public Task RestoreDelay = Task.CompletedTask;
        public readonly TaskCompletionSource RestoreStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Func<Task> CaptureGpuRollback()
        {
            var original = State;
            return async () =>
            {
                RestoreStarted.TrySetResult();
                await RestoreDelay;
                State = original;
            };
        }
        public Task<List<ProfileMismatch>> ApplyProfileGpuExtensions(ProfileGpuExtensions extensions, bool isGameContext)
        {
            (State, GameContext) = (extensions, isGameContext);
            return Task.FromResult<List<ProfileMismatch>>(RejectMhc2 && extensions.DesktopMhc2Srgb == true ? [new("desktopMhc2Srgb", true, false)] : []);
        }
    }

    [Fact]
    public async Task PreviewChainRestoresOriginalGpuBlackOwnershipAndActiveId()
    {
        await using var rig = await Rig.Open(f => f.Set(0x70, 54));
        var store = Open();
        store.SetActive("builtin-desktop");
        var gpu = new RecordingGpu();
        var prior = gpu.State;
        var session = new HardwareSession(rig.Controller, store, gpu);
        await session.PreviewAsync(store.Get("builtin-lab-cs2").Settings, default, gameContext: true);
        Assert.Equal(64, gpu.State.GpuVibrance);
        await session.PreviewAsync(store.Get("builtin-lab-srgb").Settings, default);
        Assert.True(gpu.State.DesktopMhc2Srgb);
        var restored = await session.RevertAsync(default);
        Assert.False(session.PreviewActive);
        Assert.Equal(prior, gpu.State);
        Assert.Equal(54, restored.BlackLevelBlue);
        Assert.Equal("builtin-desktop", store.ActiveProfileId);
        var legacy = await session.ApplyAsync("builtin-desktop", default);
        Assert.Equal(54, legacy.Features.BlackLevelBlue);
    }

    [Fact]
    public async Task RevertKeepsBarrierAndRollbackPointUntilGpuCalibrationSettles()
    {
        await using var rig = await Rig.Open();
        var store = Open();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gpu = new RecordingGpu { RestoreDelay = release.Task };
        var session = new HardwareSession(rig.Controller, store, gpu);
        await session.PreviewAsync(store.Get("builtin-lab-srgb").Settings, default);
        var revert = session.RevertAsync(default);
        await gpu.RestoreStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var next = session.ApplyAsync("builtin-desktop", default);
        try
        {
            Assert.True(session.PreviewActive);
            Assert.False(revert.IsCompleted);
            Assert.False(next.IsCompleted);
        }
        finally { release.TrySetResult(); }
        await revert;
        Assert.Empty((await next).Mismatches);
        Assert.False(session.PreviewActive);
    }

    [Fact]
    public async Task FailedSecondPreviewRestoresBothPipelinesAndReleasesOriginalRollbackPoint()
    {
        await using var rig = await Rig.Open();
        var store = Open();
        var gpu = new RecordingGpu { RejectMhc2 = true };
        var prior = gpu.State;
        var session = new HardwareSession(rig.Controller, store, gpu);
        var baseline = rig.Controller.CurrentFeatures;
        await session.PreviewAsync(store.Get("builtin-lab-cinema").Settings, default);
        await Assert.ThrowsAsync<PanelException>(() => session.PreviewAsync(store.Get("builtin-lab-srgb").Settings, default));
        Assert.False(session.PreviewActive);
        Assert.Equal(prior, gpu.State);
        Assert.Equal(baseline, rig.Controller.CurrentFeatures);
    }

    [Fact]
    public async Task RestartOnlyReclaimsChannelsThatStillMatchTheSavedActiveProfile()
    {
        await using var rig = await Rig.Open(f =>
        {
            f.Set(0x6C, 49);
            f.Set(0x6E, 48);
            f.Set(0x70, 56); // Independent OSD value after the previous process exited.
        });
        var store = Open();
        var session = new HardwareSession(rig.Controller, store, new RecordingGpu());
        session.ResumeBlackOwnership(store.Get("builtin-lab-cinema"));
        var target = await session.ApplyAsync("builtin-desktop", default);
        Assert.Empty(target.Mismatches);
        Assert.Equal((50, 50, 56), (target.Features.BlackLevelRed, target.Features.BlackLevelGreen, target.Features.BlackLevelBlue));
    }

    [Fact]
    public async Task LegacySwitchReleasesOnlyClaimedChannelsAndRetriesRejectedNeutralWrites()
    {
        await using var rig = await Rig.Open(f => f.Set(0x70, 54));
        var store = Open();
        var gpu = new RecordingGpu();
        var session = new HardwareSession(rig.Controller, store, gpu);
        var sparse = store.Get("builtin-desktop") with { Id = "partial", Settings = JsonSerializer.SerializeToElement(new { blackLevelGreen = 48 }) };
        store.Save(sparse);
        await session.ApplyAsync(sparse.Id, default);
        rig.Device.Accept = c => c.Code != 0x6E;
        Assert.Contains((await session.ApplyAsync("builtin-desktop", default)).Mismatches, m => m.Key == "blackLevelGreen");
        rig.Device.Accept = _ => true;
        var old = await session.ApplyAsync("builtin-desktop", default);
        Assert.Empty(old.Mismatches);
        Assert.Equal(50, old.Features.BlackLevelGreen);
        Assert.Equal(54, old.Features.BlackLevelBlue);
    }

    [Fact]
    public async Task PhysicalSlotUsesBoundDesktopGpuPolicyAndRejectsObsoleteModeBeforeGpuWrites()
    {
        await using var rig = await Rig.Open();
        var store = Open();
        store.AssignSlot("builtin-lab-srgb", "gamer2");
        var gpu = new RecordingGpu();
        var session = new HardwareSession(rig.Controller, store, gpu);
        var prior = gpu.State;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ApplyToCurrentModeAsync("builtin-lab-srgb", 1, default));
        Assert.Equal(prior, gpu.State);
        Assert.Empty((await session.ApplyToCurrentModeAsync("builtin-lab-srgb", 2, default)).Mismatches);
        Assert.True(gpu.State.DesktopMhc2Srgb);
        Assert.False(gpu.GameContext);
        Assert.DoesNotContain(rig.Writes, c => c.Code == 0xDC);
    }

    [Theory]
    [InlineData("builtin-lab-cs2", true)]
    [InlineData("builtin-lab-cinema", false)]
    public void LutPreservesEndpointsAndSeparatesAllInputCodes(string id, bool liftsShadows)
    {
        var lut = ProfileCodec.ExtractGpuExtensions(Open().Get(id).Settings).GpuLut!;
        var ramp = GpuLutService.BuildRamp(lut);
        Assert.Equal(0, ramp[0]);
        Assert.Equal(65535, ramp[255]);
        Assert.Equal(ramp[..256], ramp[256..512]);
        Assert.Equal(ramp[..256], ramp[512..]);
        Assert.All(Enumerable.Range(1, 255), i => Assert.True(ramp[i] > ramp[i - 1]));
        Assert.Equal(liftsShadows, ramp[16] > 16 * 257);
        Assert.True(ramp[192] > 192 * 257);
    }

    [Fact]
    public void IccContainsD65PreservingXyzMatrixAndPiecewiseSrgbToe()
    {
        var icc = Mhc2ProfileService.BuildMhc2IccBytes();
        int U32(int off) => BinaryPrimitives.ReadInt32BigEndian(icc.AsSpan(off, 4));
        double Fixed(int off) => U32(off) / 65536.0;
        var tags = Enumerable.Range(0, U32(128)).Select(i => 132 + i * 12)
            .ToDictionary(off => Encoding.ASCII.GetString(icc, off, 4), off => U32(off + 4));
        Assert.Equal(icc.Length, U32(0));
        Assert.Equal(400, Fixed(tags["lumi"] + 12));
        int tag = tags["MHC2"], matrix = tag + U32(tag + 20);
        double[] d65 = [0.3127 / 0.3290, 1.0, (1 - 0.3127 - 0.3290) / 0.3290];
        for (int row = 0; row < 3; row++)
        {
            double outXyz = Enumerable.Range(0, 3).Sum(col => Fixed(matrix + 16 * row + 4 * col) * d65[col]);
            Assert.InRange(Math.Abs(outXyz - d65[row]), 0, 0.00003);
        }
        Assert.Equal(256, U32(tag + 8));
        foreach (int pointer in new[] { 24, 28, 32 })
        {
            int lut = tag + U32(tag + pointer) + 8;
            foreach (int i in new[] { 0, 1, 10, 11, 128, 255 })
            {
                double x = i / 255d;
                double target = x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
                Assert.InRange(Math.Abs(Math.Pow(Fixed(lut + i * 4), 2.2) - target), 0, 0.00003);
            }
        }
    }
}
