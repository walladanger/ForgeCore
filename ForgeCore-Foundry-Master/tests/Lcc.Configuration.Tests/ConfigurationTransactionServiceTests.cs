using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;
using Lcc.Configuration;
using Lcc.Infrastructure;

namespace Lcc.Configuration.Tests;

public class ConfigurationTransactionServiceTests
{
    private static AppDataStore CreateStore(out string dbFile)
    {
        dbFile = Path.Combine(Path.GetTempPath(), $"lcc-test-{Guid.NewGuid()}.db");
        return new AppDataStore(dbFile);
    }

    private const string UnreachableOllama = "http://127.0.0.1:19998";

    private static OllamaConfigurationHandler CreateHandler()
        => new(new HttpClient { Timeout = TimeSpan.FromMilliseconds(300) }, new TestProcessEnvReader(), UnreachableOllama);

    [Fact]
    public async Task Preflight_RejectsInvalidInteger_AndFailsTransaction()
    {
        var store = CreateStore(out var dbFile);
        var audit = new AuditLogService(store, NullLogger<AuditLogService>.Instance);
        var handler = CreateHandler();
        var service = new ConfigurationTransactionService(
            handler, store, audit, NullLogger<ConfigurationTransactionService>.Instance);

        try
        {
            await store.InitializeAsync();

            var changeSet = new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string>
                {
                    ["num_parallel"] = "not-a-number"
                }
            };

            var transaction = await service.ApplyChangeSetAsync(changeSet);

            Assert.Equal(ConfigurationTransactionStatus.Failed, transaction.Status);
            Assert.Contains(transaction.Reports, r => r.SettingKey == "num_parallel" && r.State == ConfigurationChangeState.Failed);
        }
        finally
        {
            Cleanup(dbFile);
        }
    }

    [Fact]
    public async Task Transaction_WithUnreachableRuntime_RollsBack()
    {
        var store = CreateStore(out var dbFile);
        var audit = new AuditLogService(store, NullLogger<AuditLogService>.Instance);
        var handler = CreateHandler();
        var service = new ConfigurationTransactionService(
            handler, store, audit, NullLogger<ConfigurationTransactionService>.Instance);

        try
        {
            await store.InitializeAsync();

            // save the previous value so rollback/restore works predictably
            Environment.SetEnvironmentVariable("OLLAMA_NUM_PARALLEL", null, EnvironmentVariableTarget.Process);

            var changeSet = new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string>
                {
                    ["num_parallel"] = "8"
                }
            };

            var transaction = await service.ApplyChangeSetAsync(changeSet);

            // Ollama is not reachable in this test (no real server), so the
            // health check fails and the transaction rolls back.
            Assert.Equal(ConfigurationTransactionStatus.RolledBack, transaction.Status);
            Assert.Contains(transaction.Reports, r => r.State == ConfigurationChangeState.RolledBack);

            Environment.SetEnvironmentVariable("OLLAMA_NUM_PARALLEL", null, EnvironmentVariableTarget.User);
        }
        finally
        {
            Cleanup(dbFile);
        }
    }

    [Fact]
    public async Task AuditLog_RecordsTransactionOutcome()
    {
        var store = CreateStore(out var dbFile);
        var audit = new AuditLogService(store, NullLogger<AuditLogService>.Instance);
        var handler = CreateHandler();
        var service = new ConfigurationTransactionService(
            handler, store, audit, NullLogger<ConfigurationTransactionService>.Instance);

        try
        {
            await store.InitializeAsync();

            var changeSet = new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["num_parallel"] = "0" } // invalid: min 1
            };

            await service.ApplyChangeSetAsync(changeSet);

            var entries = await store.GetAuditEntriesAsync();
            Assert.NotEmpty(entries);
            Assert.Contains(entries, e => e.Category == "configuration");
        }
        finally
        {
            Cleanup(dbFile);
        }
    }

    [Fact]
    public void SettingDescriptor_ValidatesRangesAndAllowedValues()
    {
        var desc = new ConfigurationSettingDescriptor
        {
            Key = "num_parallel",
            ValueType = SettingValueType.Integer,
            MinValue = "1",
            MaxValue = "64"
        };

        Assert.True(desc.IsValidValue("4", out _));
        Assert.False(desc.IsValidValue("0", out _));
        Assert.False(desc.IsValidValue("abc", out _));
        Assert.False(desc.IsValidValue("", out _));
    }

    [Fact]
    public async Task OllamaHandler_ExposesSupportedSettings()
    {
        var handler = CreateHandler();
        var settings = (await handler.GetSupportedSettingsAsync(CancellationToken.None)).ToList();

        Assert.NotEmpty(settings);
        Assert.Contains(settings, s => s.Key == OllamaConfigurationHandler.SettingNumParallel);
        Assert.Contains(settings, s => s.Key == OllamaConfigurationHandler.SettingSelectedModel);
    }

    private class TestProcessEnvReader : IProcessEnvironmentReader
    {
        public bool IsSupported => false;
        public IReadOnlyDictionary<string, string> ReadEnvironment(int processId) => new Dictionary<string, string>();
    }

    private static void Cleanup(string dbFile)
    {
        try { if (File.Exists(dbFile)) File.Delete(dbFile); } catch { }
    }
}
