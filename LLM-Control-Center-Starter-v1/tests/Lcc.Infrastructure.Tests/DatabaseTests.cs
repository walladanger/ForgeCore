using Xunit;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;
using Lcc.Infrastructure;

namespace Lcc.Infrastructure.Tests;

public class DatabaseTests
{
    [Fact]
    public async Task SQLite_RoundTrip_Works()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");
        var db = new DatabaseManager(dbFile);

        try
        {
            // Initialize database schema
            await db.InitializeAsync();

            var device = new DeviceIdentity
            {
                VendorId = "TestVendor",
                DeviceId = "TestDevice",
                Name = "Test Graphics Controller",
                SerialNumber = "SN-TEST-456"
            };

            var timestamp = DateTime.UtcNow;

            var samples = new[]
            {
                new MetricSample
                {
                    MetricKey = "cpu_utilization",
                    Value = 42.5,
                    Timestamp = timestamp,
                    DeviceIdentity = device,
                    Confidence = 0.95
                },
                new MetricSample
                {
                    MetricKey = "gpu_utilization",
                    Value = 88.0,
                    Timestamp = timestamp,
                    DeviceIdentity = device,
                    Confidence = 1.0
                }
            };

            // Save samples
            await db.SaveSamplesAsync(samples, CancellationToken.None);

            // Retrieve samples
            var retrievedCpu = (await db.GetSamplesAsync("cpu_utilization", timestamp.AddSeconds(-5), CancellationToken.None)).ToList();
            var retrievedGpu = (await db.GetSamplesAsync("gpu_utilization", timestamp.AddSeconds(-5), CancellationToken.None)).ToList();

            Assert.Single(retrievedCpu);
            Assert.Single(retrievedGpu);

            var cpuSample = retrievedCpu[0];
            Assert.Equal("cpu_utilization", cpuSample.MetricKey);
            Assert.Equal(42.5, cpuSample.Value);
            Assert.Equal(0.95, cpuSample.Confidence);
            Assert.NotNull(cpuSample.DeviceIdentity);
            Assert.Equal("SN-TEST-456", cpuSample.DeviceIdentity.SerialNumber);
            Assert.Equal("TestVendor", cpuSample.DeviceIdentity.VendorId);
            Assert.Equal("TestDevice", cpuSample.DeviceIdentity.DeviceId);
            Assert.Equal("Test Graphics Controller", cpuSample.DeviceIdentity.Name);

            var gpuSample = retrievedGpu[0];
            Assert.Equal("gpu_utilization", gpuSample.MetricKey);
            Assert.Equal(88.0, gpuSample.Value);
            Assert.Equal(1.0, gpuSample.Confidence);
            Assert.NotNull(gpuSample.DeviceIdentity);
            Assert.Equal("SN-TEST-456", gpuSample.DeviceIdentity.SerialNumber);
        }
        finally
        {
            try
            {
                if (File.Exists(dbFile)) File.Delete(dbFile);
            }
            catch { }
        }
    }
}
