using Xunit;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lcc.Contracts;
using Lcc.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Lcc.Infrastructure.Tests;

public class DatabaseTests
{
    [Fact]
    public async Task AppDataStore_MigratesLegacyBenchmarkRunsSchema()
    {
        var dbFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");

        try
        {
            // Simulate a legacy database created before the power-attribution
            // columns existed.
            using (var connection = new SqliteConnection($"Data Source={dbFile}"))
            {
                await connection.OpenAsync();
                var cmd = connection.CreateCommand();
                cmd.CommandText = @"
                    CREATE TABLE BenchmarkRuns (
                        Id TEXT PRIMARY KEY,
                        StartedAt TEXT NOT NULL,
                        FinishedAt TEXT,
                        Status TEXT NOT NULL,
                        DefinitionId TEXT NOT NULL,
                        DefinitionName TEXT NOT NULL,
                        RuntimeName TEXT NOT NULL,
                        Model TEXT NOT NULL,
                        RunNumber INTEGER NOT NULL,
                        PromptTokens INTEGER NOT NULL,
                        GeneratedTokens INTEGER NOT NULL,
                        TokensPerSecond REAL NOT NULL,
                        TimeToFirstTokenMs REAL NOT NULL,
                        TotalDurationMs REAL NOT NULL,
                        AvgPowerWatts REAL NOT NULL,
                        PeakPowerWatts REAL NOT NULL,
                        EnergyWattHours REAL NOT NULL,
                        PowerSource TEXT NOT NULL,
                        EstimatedCostUsd REAL NOT NULL,
                        RatePerKwhUsd REAL NOT NULL,
                        SettingsSnapshotJson TEXT NOT NULL,
                        Error TEXT NOT NULL
                    );
                ";
                await cmd.ExecuteNonQueryAsync();
            }

            var store = new AppDataStore(dbFile);
            await store.InitializeAsync();

            var run = new BenchmarkRunResult
            {
                Id = "run-migrate-1",
                StartedAt = DateTime.UtcNow,
                Status = BenchmarkRunStatus.Completed,
                DefinitionId = "std-short",
                DefinitionName = "Short generation",
                RuntimeName = "Ollama",
                Model = "qwen3:0.6b",
                RunNumber = 1,
                TokensPerSecond = 25.0,
                AvgPowerWatts = 130.0,
                EnergyWattHours = 0.01,
                IdleBaselineWatts = 30.0,
                AttributedEnergyWattHours = 0.007,
                PowerSource = "DeviceTelemetry",
                EstimatedCostUsd = 0.000001,
                RatePerKwhUsd = 0.15,
                Error = string.Empty
            };
            await store.SaveBenchmarkRunAsync(run);

            var loaded = await store.GetBenchmarkRunsAsync(10);
            Assert.Single(loaded);
            Assert.Equal(30.0, loaded[0].IdleBaselineWatts);
            Assert.Equal(0.007, loaded[0].AttributedEnergyWattHours, 3);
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
