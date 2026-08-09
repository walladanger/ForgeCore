using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Lcc.Benchmarks;
using Lcc.Contracts;
using Lcc.Infrastructure;

namespace Lcc.Benchmarks.Tests;

public class ElectricityRateServiceTests : IDisposable
{
    private readonly string _dbFile;
    private readonly AppDataStore _store;
    private readonly ElectricityRateService _service;

    public ElectricityRateServiceTests()
    {
        _dbFile = Path.Combine(Path.GetTempPath(), $"lcc-rate-test-{Guid.NewGuid()}.db");
        _store = new AppDataStore(_dbFile);
        _store.InitializeAsync().GetAwaiter().GetResult();
        _service = new ElectricityRateService(_store);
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
    public async Task GetActiveRateAsync_WithoutStoredRate_ReturnsNull()
    {
        Assert.Null(await _service.GetActiveRateAsync());
    }

    [Fact]
    public async Task SetActiveRateAsync_StoresActiveRateWithName()
    {
        await _service.SetActiveRateAsync(0.284, "UK standard");

        var active = await _service.GetActiveRateAsync();

        Assert.NotNull(active);
        Assert.Equal("UK standard", active!.Name);
        Assert.Equal(0.284, active.RatePerKwhUsd, precision: 5);
        Assert.Equal("USD", active.Currency);
        Assert.True(active.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task SetActiveRateAsync_BlankName_GeneratesNameFromRate(string? name)
    {
        await _service.SetActiveRateAsync(0.125, name!);

        var active = await _service.GetActiveRateAsync();

        Assert.NotNull(active);
        Assert.Equal($"Rate ${0.125.ToString("0.000", CultureInfo.CurrentCulture)}/kWh", active!.Name);
    }

    [Fact]
    public async Task SetActiveRateAsync_CalledTwice_DeactivatesPreviousRate()
    {
        await _service.SetActiveRateAsync(0.10, "Old");
        await _service.SetActiveRateAsync(0.20, "New");

        var active = await _service.GetActiveRateAsync();

        Assert.NotNull(active);
        Assert.Equal("New", active!.Name);
        Assert.Equal(0.20, active.RatePerKwhUsd, precision: 5);
    }
}
