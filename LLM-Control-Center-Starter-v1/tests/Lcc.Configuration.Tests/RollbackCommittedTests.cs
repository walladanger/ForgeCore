using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Lcc.Contracts;
using Lcc.Configuration;
using Lcc.Infrastructure;

namespace Lcc.Configuration.Tests;

public class RollbackCommittedTests
{
    /// <summary>
    /// Stateful in-memory handler that tracks applied values and always
    /// verifies, so a full apply/rollback pipeline can be exercised hermetically.
    /// </summary>
    private class FakeHandler : IConfigurationTransactionHandler
    {
        private readonly Dictionary<string, string> _state = new();
        private readonly Dictionary<string, string> _previous = new();

        public string HandlerName => "Fake";

        public Task<IEnumerable<ConfigurationSettingDescriptor>> GetSupportedSettingsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IEnumerable<ConfigurationSettingDescriptor>>(new List<ConfigurationSettingDescriptor>
            {
                new() { Key = "alpha", ValueType = SettingValueType.String },
                new() { Key = "beta", ValueType = SettingValueType.String }
            });

        public Task<ConfigurationChangeReport> PreflightAsync(string key, string value, CancellationToken ct)
        {
            return Task.FromResult(new ConfigurationChangeReport(key, value)
            {
                State = ConfigurationChangeState.Requested,
                Message = "Preflight passed."
            });
        }

        public Task<ConfigurationChangeReport> ApplyAsync(string key, string value, CancellationToken ct)
        {
            _previous[key] = _state.GetValueOrDefault(key, "");
            _state[key] = value;
            return Task.FromResult(new ConfigurationChangeReport(key, value)
            {
                PreviousValue = _previous[key],
                SavedValue = value,
                State = ConfigurationChangeState.Saved,
                Message = "Saved."
            });
        }

        public Task<ConfigurationChangeReport> RestartAsync(string key, CancellationToken ct)
            => Task.FromResult(new ConfigurationChangeReport(key, "")
            {
                State = ConfigurationChangeState.Unknown,
                Message = "Restart not required."
            });

        public Task<ConfigurationChangeReport> ReadbackAsync(string key, string value, CancellationToken ct)
            => Task.FromResult(new ConfigurationChangeReport(key, value)
            {
                SavedValue = value,
                EffectiveValue = value,
                VerifiedValue = value,
                State = ConfigurationChangeState.Verified,
                Message = "Verified."
            });

        public Task<ConfigurationChangeReport> RollbackAsync(string key, CancellationToken ct)
        {
            if (_previous.TryGetValue(key, out var previous))
            {
                _state[key] = previous;
            }
            return Task.FromResult(new ConfigurationChangeReport(key, "")
            {
                State = ConfigurationChangeState.RolledBack,
                Message = "Rolled back."
            });
        }

        public Task<bool> CheckHealthAsync(CancellationToken ct) => Task.FromResult(true);
        public Task<bool> RunSmokeInferenceAsync(CancellationToken ct) => Task.FromResult(true);

        public string ReadValue(string key) => _state.GetValueOrDefault(key, "");
    }

    private static (ConfigurationTransactionService service, FakeHandler handler, AppDataStore store, string dbFile) Create()
    {
        var dbFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"lcc-rollback-{Guid.NewGuid()}.db");
        var store = new AppDataStore(dbFile);
        var handler = new FakeHandler();
        var audit = new AuditLogService(store, NullLogger<AuditLogService>.Instance);
        var service = new ConfigurationTransactionService(
            handler, store, audit, NullLogger<ConfigurationTransactionService>.Instance);
        return (service, handler, store, dbFile);
    }

    private static void Cleanup(string dbFile)
    {
        try { if (System.IO.File.Exists(dbFile)) System.IO.File.Delete(dbFile); } catch { }
    }

    [Fact]
    public async Task Apply_CapturesPreviousValue_InReports()
    {
        var (service, handler, store, dbFile) = Create();
        try
        {
            await store.InitializeAsync();

            // Establish a baseline so the apply has something to capture.
            var first = await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v1" }
            });

            var second = await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v2" }
            });

            Assert.Equal(ConfigurationTransactionStatus.Committed, first.Status);
            Assert.Equal(ConfigurationTransactionStatus.Committed, second.Status);

            var alphaReport = second.Reports.FirstOrDefault(r => r.SettingKey == "alpha" && r.PreviousValue != null);
            Assert.NotNull(alphaReport);
            Assert.Equal("v1", alphaReport.PreviousValue);
        }
        finally
        {
            Cleanup(dbFile);
        }
    }

    [Fact]
    public async Task RollbackCommitted_RestoresPreviousValues()
    {
        var (service, handler, store, dbFile) = Create();
        try
        {
            await store.InitializeAsync();

            await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v1", ["beta"] = "b1" }
            });
            var committed = await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v2", ["beta"] = "b2" }
            });

            Assert.Equal("v2", handler.ReadValue("alpha"));
            Assert.Equal("b2", handler.ReadValue("beta"));

            var rollback = await service.RollbackCommittedAsync(committed);

            Assert.Equal("v1", handler.ReadValue("alpha"));
            Assert.Equal("b1", handler.ReadValue("beta"));
            Assert.Equal(ConfigurationTransactionStatus.Committed, rollback.Status);
            Assert.StartsWith("Rollback of", rollback.Description);
        }
        finally
        {
            Cleanup(dbFile);
        }
    }

    [Fact]
    public async Task RollbackCommitted_RejectsNonCommittedTransaction()
    {
        var (service, _, store, dbFile) = Create();
        try
        {
            await store.InitializeAsync();

            var failed = await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v9" }
            });
            // Force a failed state via a handler that fails preflight? The fake
            // always passes; instead reject through the status guard directly.
            failed.Status = ConfigurationTransactionStatus.RolledBack;

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.RollbackCommittedAsync(failed));
        }
        finally
        {
            Cleanup(dbFile);
        }
    }

    [Fact]
    public async Task RollbackCommitted_PersistsNewTransactionAndAudit()
    {
        var (service, handler, store, dbFile) = Create();
        try
        {
            await store.InitializeAsync();

            await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v1" }
            });
            var committed = await service.ApplyChangeSetAsync(new ConfigurationChangeSet
            {
                Settings = new Dictionary<string, string> { ["alpha"] = "v2" }
            });

            await service.RollbackCommittedAsync(committed);

            var transactions = await store.GetTransactionsAsync(50);
            Assert.Equal(3, transactions.Count);

            var audit = await store.GetAuditEntriesAsync(50);
            Assert.Contains(audit, e => e.Action == "rollback_committed");
        }
        finally
        {
            Cleanup(dbFile);
        }
    }
}


