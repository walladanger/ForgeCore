using Xunit;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;
using Lcc.Telemetry;
using Lcc.Infrastructure;
using Lcc.Runtime.Ollama;

namespace Lcc.Telemetry.Tests;

public class TelemetryTests
{
    [Fact]
    public async Task MockTelemetryProvider_ReturnsValidMetrics()
    {
        var provider = new MockTelemetryProvider();
        var samples = (await provider.CollectSamplesAsync(CancellationToken.None)).ToList();

        Assert.Equal(4, samples.Count);
        
        var cpu = samples.First(s => s.MetricKey == "cpu_utilization");
        var ram = samples.First(s => s.MetricKey == "ram_utilization");
        var gpu = samples.First(s => s.MetricKey == "gpu_utilization");
        var vram = samples.First(s => s.MetricKey == "vram_utilization");

        Assert.True(cpu.Value >= 0.0 && cpu.Value <= 100.0);
        Assert.True(ram.Value >= 30.0 && ram.Value <= 80.0);
        Assert.True(gpu.Value >= 0.0 && gpu.Value <= 100.0);
        Assert.True(vram.Value >= 20.0 && vram.Value <= 80.0);

        foreach (var sample in samples)
        {
            Assert.True((DateTime.UtcNow - sample.Timestamp).TotalSeconds < 5.0);
            Assert.Equal(1.0, sample.Confidence);
            Assert.NotNull(sample.DeviceIdentity);
            Assert.Equal("SN-MOCK-12345", sample.DeviceIdentity.SerialNumber);
        }
    }

    [Fact]
    public async Task TelemetrySamplingService_Cancellation_StopsStreaming()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");
        var db = new DatabaseManager(dbFile);
        await db.InitializeAsync();

        var provider = new MockTelemetryProvider();
        var logger = NullLogger<TelemetrySamplingService>.Instance;
        var service = new TelemetrySamplingService(new[] { provider }, db, logger)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };

        var callbackCount = 0;
        service.SamplesReceived += (samples) =>
        {
            Interlocked.Increment(ref callbackCount);
        };

        service.Start();
        Assert.True(service.IsRunning);

        // Wait a brief period to let at least one cycle run
        await Task.Delay(200);

        await service.StopAsync();
        Assert.False(service.IsRunning);

        var countAfterStop = callbackCount;
        await Task.Delay(200);

        // Verify that after calling StopAsync, no more callbacks are received.
        Assert.Equal(countAfterStop, callbackCount);

        try
        {
            if (File.Exists(dbFile)) File.Delete(dbFile);
        }
        catch { }
    }

    [Fact]
    public void Test_WindowsSystemApi_PInvoke()
    {
        if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
        {
            var perfInfo = new Lcc.Platform.Windows.WindowsSystemApi.PERFORMANCE_INFORMATION();
            perfInfo.cb = (uint)System.Runtime.InteropServices.Marshal.SizeOf(perfInfo);

            bool success = Lcc.Platform.Windows.WindowsSystemApi.GetPerformanceInfo(out perfInfo, perfInfo.cb);
            Assert.True(success);
            Assert.True(perfInfo.PhysicalTotal.ToUInt64() > 0);
            Assert.True(perfInfo.PageSize.ToUInt64() > 0);
        }
    }

    [Fact]
    public void Test_NvidiaTelemetryProvider_Parser()
    {
        var provider = new Lcc.Gpu.Nvidia.NvidiaTelemetryProvider();
        var mockCsv = "0, NVIDIA GeForce RTX 3090, GPU-a5332f14-9988-d3e9-a363-d3b6a938c823, 23 %, 1959 MiB, 24576 MiB, 33, 31.60 W, 210 MHz, 405 MHz";
        var timestamp = DateTime.UtcNow;

        var samples = provider.ParseSmiLine(mockCsv, timestamp);

        Assert.NotNull(samples);
        Assert.Equal(7, samples.Count);

        var gpu = samples.First(s => s.MetricKey == "gpu_utilization");
        var vram = samples.First(s => s.MetricKey == "vram_utilization");
        var vramUsed = samples.First(s => s.MetricKey == "vram_used_mib");
        var temp = samples.First(s => s.MetricKey == "gpu_temperature");
        var power = samples.First(s => s.MetricKey == "gpu_power_watts");
        var coreClock = samples.First(s => s.MetricKey == "gpu_core_clock_mhz");
        var memClock = samples.First(s => s.MetricKey == "gpu_memory_clock_mhz");

        Assert.Equal(23.0, gpu.Value);
        Assert.Equal(8.0, vram.Value);
        Assert.Equal(1959.0, vramUsed.Value);
        Assert.Equal(33.0, temp.Value);
        Assert.Equal(31.60, power.Value);
        Assert.Equal(210.0, coreClock.Value);
        Assert.Equal(405.0, memClock.Value);

        Assert.NotNull(gpu.DeviceIdentity);
        Assert.Equal("NVIDIA", gpu.DeviceIdentity.VendorId);
        Assert.Equal("GPU-a5332f14-9988-d3e9-a363-d3b6a938c823", gpu.DeviceIdentity.DeviceId);
        Assert.Equal("NVIDIA GeForce RTX 3090", gpu.DeviceIdentity.Name);
    }

    [Fact]
    public async Task Test_OllamaRuntimeAdapter_OfflineTimeout()
    {
        // Use a port that is very unlikely to be serving anything so the test
        // is deterministic regardless of whether Ollama is running locally.
        var customClient = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMilliseconds(300) };
        var adapter = new OllamaRuntimeAdapter(customClient, "http://127.0.0.1:19999");

        bool online = await adapter.CheckOnlineAsync(CancellationToken.None);
        Assert.False(online);
    }
}

