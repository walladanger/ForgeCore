using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Benchmarks;

public class ElectricityRateService
{
    private readonly IAppDataStore _dataStore;

    public ElectricityRateService(IAppDataStore dataStore)
    {
        _dataStore = dataStore;
    }

    public Task<ElectricityRateProfile?> GetActiveRateAsync(CancellationToken cancellationToken = default)
        => _dataStore.GetActiveElectricityRateAsync(cancellationToken);

    public async Task SetActiveRateAsync(double ratePerKwhUsd, string name, CancellationToken cancellationToken = default)
    {
        var profile = new ElectricityRateProfile
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"Rate ${ratePerKwhUsd:0.000}/kWh" : name,
            RatePerKwhUsd = ratePerKwhUsd,
            IsActive = true
        };
        await _dataStore.SaveElectricityRateAsync(profile, cancellationToken);
    }
}
