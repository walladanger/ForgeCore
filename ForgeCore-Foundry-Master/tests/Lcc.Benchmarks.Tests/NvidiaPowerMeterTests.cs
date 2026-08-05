using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Benchmarks;
using Lcc.Contracts;

namespace Lcc.Benchmarks.Tests;

public class NvidiaPowerMeterTests
{
    [Fact]
    public void ParsePowerOutput_MultipleGpus_ReturnsCombinedBoardPower()
    {
        var watts = NvidiaPowerMeter.ParsePowerOutput("22.90\r\n5.50\r\n");

        Assert.NotNull(watts);
        Assert.Equal(28.40, watts!.Value, precision: 2);
    }

    [Fact]
    public void ParsePowerOutput_UnavailableGpu_IgnoresInvalidRow()
    {
        var watts = NvidiaPowerMeter.ParsePowerOutput("31.25\n[N/A]\n");

        Assert.NotNull(watts);
        Assert.Equal(31.25, watts!.Value, precision: 2);
    }

    [Fact]
    public void ParsePowerOutput_NoReportedCounters_ReturnsNull()
    {
        var watts = NvidiaPowerMeter.ParsePowerOutput("[N/A]\r\nnot supported\r\n");

        Assert.Null(watts);
    }

    [Fact]
    public async Task MeasureWhileAsync_WithIdleBaseline_AttributesEnergyAboveIdle()
    {
        // Synthetic reader: idle baseline 30 W, during the action 130 W.
        var inAction = false;
        double? Source(CancellationToken ct) => inAction ? 130.0 : 30.0;

        var meter = new NvidiaPowerMeter(ct => Task.FromResult<double?>(Source(ct)));

        var summary = await meter.MeasureWhileAsync(
            async ct =>
            {
                inAction = true;
                await Task.Delay(700, ct);
                inAction = false;
            },
            TimeSpan.FromMilliseconds(50),
            TimeSpan.FromMilliseconds(300),
            CancellationToken.None);

        Assert.True(summary.IdleBaselineWatts.HasValue);
        Assert.InRange(summary.IdleBaselineWatts!.Value, 25, 35);
        Assert.InRange(summary.AvgPowerWatts, 120, 140);

        // Attributed energy = (avg - idle) * elapsed; must be below raw energy.
        Assert.True(summary.AttributedEnergyWattHours >= 0);
        Assert.True(summary.AttributedEnergyWattHours < summary.EnergyWattHours);
    }

    [Fact]
    public async Task MeasureWhileAsync_NoIdleProbe_KeepsRawEnergy()
    {
        var meter = new NvidiaPowerMeter(_ => Task.FromResult<double?>(100.0));

        var summary = await meter.MeasureWhileAsync(
            async ct => await Task.Delay(300, ct),
            TimeSpan.FromMilliseconds(50),
            CancellationToken.None);

        Assert.Null(summary.IdleBaselineWatts);
        Assert.Equal(0, summary.AttributedEnergyWattHours);
        Assert.InRange(summary.AvgPowerWatts, 90, 110);
        Assert.True(summary.EnergyWattHours > 0);
    }

    [Fact]
    public async Task MeasureWhileAsync_NoReadings_ReportsUnknownSource()
    {
        var meter = new NvidiaPowerMeter(_ => Task.FromResult<double?>(null));

        var summary = await meter.MeasureWhileAsync(
            async ct => await Task.Delay(150, ct),
            TimeSpan.FromMilliseconds(50),
            CancellationToken.None);

        Assert.Equal(PowerSourceKind.Unknown, summary.Source);
        Assert.Equal(0, summary.AvgPowerWatts);
    }
}
