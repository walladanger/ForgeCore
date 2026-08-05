using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Configuration;

public class ProfileService
{
    private readonly IAppDataStore _dataStore;

    public ProfileService(IAppDataStore dataStore)
    {
        _dataStore = dataStore;
    }

    public Task<List<ProfileDefinition>> GetProfilesAsync(CancellationToken cancellationToken = default)
        => _dataStore.GetProfilesAsync(cancellationToken);

    public Task<ProfileDefinition?> GetActiveProfileAsync(CancellationToken cancellationToken = default)
        => _dataStore.GetActiveProfileAsync(cancellationToken);

    public async Task<ProfileDefinition> CreateProfileAsync(
        string name,
        string description,
        string? model,
        Dictionary<string, string> settings,
        CancellationToken cancellationToken = default)
    {
        var profile = new ProfileDefinition
        {
            Name = name,
            Description = description,
            Model = model,
            Settings = settings ?? new Dictionary<string, string>()
        };

        await _dataStore.SaveProfileAsync(profile, cancellationToken);
        return profile;
    }

    public async Task UpdateProfileAsync(ProfileDefinition profile, CancellationToken cancellationToken = default)
    {
        profile.Version++;
        profile.UpdatedAt = DateTime.UtcNow;
        await _dataStore.SaveProfileAsync(profile, cancellationToken);
    }

    public async Task SetActiveAsync(string profileId, CancellationToken cancellationToken = default)
    {
        var profiles = await _dataStore.GetProfilesAsync(cancellationToken);
        var target = profiles.FirstOrDefault(p => p.Id == profileId);
        if (target == null) return;

        await _dataStore.SetActiveProfileAsync(profileId, cancellationToken);

        // Apply the profile's model + context as app preferences.
        if (!string.IsNullOrWhiteSpace(target.Model))
        {
            OllamaConfigurationHandler.ApplyEnvironmentVariable("LCC_DEFAULT_MODEL", target.Model);
        }
        if (target.Settings.TryGetValue(OllamaConfigurationHandler.SettingContextLength, out var ctx))
        {
            OllamaConfigurationHandler.ApplyEnvironmentVariable("LCC_CONTEXT_LENGTH", ctx);
        }
    }

    public Task DeleteAsync(string profileId, CancellationToken cancellationToken = default)
        => _dataStore.DeleteProfileAsync(profileId, cancellationToken);
}
