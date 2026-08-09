using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;
using Lcc.Configuration;
using Lcc.Infrastructure;

namespace Lcc.Configuration.Tests;

public class ProfileServiceTests : IDisposable
{
    private readonly string _dbFile;
    private readonly AppDataStore _store;
    private readonly ProfileService _service;

    public ProfileServiceTests()
    {
        _dbFile = Path.Combine(Path.GetTempPath(), $"lcc-profile-test-{Guid.NewGuid()}.db");
        _store = new AppDataStore(_dbFile);
        _store.InitializeAsync().GetAwaiter().GetResult();
        _service = new ProfileService(_store);
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_dbFile)) File.Delete(_dbFile);
        }
        catch (IOException)
        {
            // Best effort cleanup.
        }
    }

    [Fact]
    public async Task CreateProfileAsync_PersistsProfileWithSettings()
    {
        var created = await _service.CreateProfileAsync(
            "Fast",
            "Low latency profile",
            "qwen3:0.6b",
            new Dictionary<string, string> { [OllamaConfigurationHandler.SettingContextLength] = "8192" });

        var profiles = await _service.GetProfilesAsync();

        var stored = Assert.Single(profiles);
        Assert.Equal(created.Id, stored.Id);
        Assert.Equal("Fast", stored.Name);
        Assert.Equal("Low latency profile", stored.Description);
        Assert.Equal("qwen3:0.6b", stored.Model);
        Assert.Equal("8192", stored.Settings[OllamaConfigurationHandler.SettingContextLength]);
        Assert.Equal(1, stored.Version);
        Assert.False(stored.IsActive);
    }

    [Fact]
    public async Task CreateProfileAsync_NullSettings_StoresEmptyDictionary()
    {
        var created = await _service.CreateProfileAsync("Bare", string.Empty, null, null!);

        var stored = Assert.Single(await _service.GetProfilesAsync());
        Assert.Equal(created.Id, stored.Id);
        Assert.Empty(stored.Settings);
        Assert.Null(stored.Model);
    }

    [Fact]
    public async Task UpdateProfileAsync_IncrementsVersionAndTimestamp()
    {
        var profile = await _service.CreateProfileAsync("Fast", "desc", "model-a", new Dictionary<string, string>());
        var createdAt = profile.UpdatedAt;

        profile.Name = "Faster";
        profile.Model = "model-b";
        await _service.UpdateProfileAsync(profile);

        var stored = Assert.Single(await _service.GetProfilesAsync());
        Assert.Equal("Faster", stored.Name);
        Assert.Equal("model-b", stored.Model);
        Assert.Equal(2, stored.Version);
        Assert.True(stored.UpdatedAt >= createdAt);
    }

    [Fact]
    public async Task SetActiveAsync_ActivatesOnlyTargetProfile()
    {
        var first = await _service.CreateProfileAsync("First", "d", "model-a", new Dictionary<string, string>());
        var second = await _service.CreateProfileAsync(
            "Second",
            "d",
            "model-b",
            new Dictionary<string, string> { [OllamaConfigurationHandler.SettingContextLength] = "16384" });

        await _service.SetActiveAsync(first.Id);
        await _service.SetActiveAsync(second.Id);

        var active = await _service.GetActiveProfileAsync();
        Assert.NotNull(active);
        Assert.Equal(second.Id, active!.Id);
        Assert.Single((await _service.GetProfilesAsync()).Where(p => p.IsActive));
    }

    [Fact]
    public async Task SetActiveAsync_UnknownProfile_IsNoOp()
    {
        var profile = await _service.CreateProfileAsync("First", "d", "model-a", new Dictionary<string, string>());

        await _service.SetActiveAsync("does-not-exist");

        Assert.Null(await _service.GetActiveProfileAsync());
        Assert.Single(await _service.GetProfilesAsync());
        Assert.Equal(profile.Id, (await _service.GetProfilesAsync())[0].Id);
    }

    [Fact]
    public async Task GetActiveProfileAsync_WithoutActiveProfile_ReturnsNull()
    {
        await _service.CreateProfileAsync("First", "d", null, new Dictionary<string, string>());

        Assert.Null(await _service.GetActiveProfileAsync());
    }

    [Fact]
    public async Task DeleteAsync_RemovesOnlyRequestedProfile()
    {
        var first = await _service.CreateProfileAsync("First", "d", null, new Dictionary<string, string>());
        var second = await _service.CreateProfileAsync("Second", "d", null, new Dictionary<string, string>());

        await _service.DeleteAsync(first.Id);

        var remaining = Assert.Single(await _service.GetProfilesAsync());
        Assert.Equal(second.Id, remaining.Id);
    }

    [Fact]
    public async Task DeleteAsync_UnknownProfile_DoesNotThrow()
    {
        await _service.CreateProfileAsync("First", "d", null, new Dictionary<string, string>());

        await _service.DeleteAsync("does-not-exist");

        Assert.Single(await _service.GetProfilesAsync());
    }

    [Fact]
    public async Task GetProfilesAsync_OrdersActiveProfileFirst()
    {
        await _service.CreateProfileAsync("First", "d", null, new Dictionary<string, string>());
        var second = await _service.CreateProfileAsync("Second", "d", null, new Dictionary<string, string>());

        await _service.SetActiveAsync(second.Id);

        var profiles = await _service.GetProfilesAsync();
        Assert.Equal(2, profiles.Count);
        Assert.Equal(second.Id, profiles[0].Id);
        Assert.True(profiles[0].IsActive);
    }

    [Fact]
    public async Task SetActiveAsync_ProfileWithoutModelOrContext_StillActivates()
    {
        var profile = await _service.CreateProfileAsync("Bare", "d", null, new Dictionary<string, string>());

        await _service.SetActiveAsync(profile.Id);

        var active = await _service.GetActiveProfileAsync();
        Assert.NotNull(active);
        Assert.Equal(profile.Id, active!.Id);
    }
}
