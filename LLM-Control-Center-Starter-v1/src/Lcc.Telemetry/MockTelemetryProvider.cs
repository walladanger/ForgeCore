using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;

namespace Lcc.Telemetry;

public class MockTelemetryProvider : ITelemetryProvider
{
    private readonly Random _random = new();
    
    public string Name => "MockTelemetryProvider";

    public Task<IEnumerable<MetricSample>> CollectSamplesAsync(CancellationToken cancellationToken)
    {
        var timestamp = DateTime.UtcNow;
        var mockDevice = new DeviceIdentity
        {
            VendorId = "MockVendor",
            DeviceId = "MockDevice0",
            Name = "Mock hardware engine",
            SerialNumber = "SN-MOCK-12345"
        };

        var samples = new List<MetricSample>
        {
            new()
            {
                MetricKey = "cpu_utilization",
                Value = Math.Round(_random.NextDouble() * 100.0, 1),
                Timestamp = timestamp,
                DeviceIdentity = mockDevice,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "ram_utilization",
                Value = Math.Round(30.0 + (_random.NextDouble() * 50.0), 1), // 30% - 80%
                Timestamp = timestamp,
                DeviceIdentity = mockDevice,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "gpu_utilization",
                Value = Math.Round(_random.NextDouble() * 100.0, 1),
                Timestamp = timestamp,
                DeviceIdentity = mockDevice,
                Confidence = 1.0
            },
            new()
            {
                MetricKey = "vram_utilization",
                Value = Math.Round(20.0 + (_random.NextDouble() * 60.0), 1), // 20% - 80%
                Timestamp = timestamp,
                DeviceIdentity = mockDevice,
                Confidence = 1.0
            }
        };

        return Task.FromResult<IEnumerable<MetricSample>>(samples);
    }
}
