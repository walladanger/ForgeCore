using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Lcc.Contracts;

namespace Lcc.Configuration;

/// <summary>
/// Orchestrates the full safe configuration pipeline for a change set:
/// preflight, capability check, backup, apply, restart, readback, health,
/// smoke test, commit or rollback, then audit log.
/// </summary>
public class ConfigurationTransactionService
{
    private readonly IConfigurationTransactionHandler _handler;
    private readonly IAppDataStore _dataStore;
    private readonly IAuditLog _auditLog;
    private readonly ILogger<ConfigurationTransactionService> _logger;

    public ConfigurationTransactionService(
        IConfigurationTransactionHandler handler,
        IAppDataStore dataStore,
        IAuditLog auditLog,
        ILogger<ConfigurationTransactionService> logger)
    {
        _handler = handler;
        _dataStore = dataStore;
        _auditLog = auditLog;
        _logger = logger;
    }

    public IConfigurationTransactionHandler Handler => _handler;

    public Task<List<ConfigurationTransaction>> GetRecentTransactionsAsync(int limit = 50, CancellationToken cancellationToken = default)
        => _dataStore.GetTransactionsAsync(limit, cancellationToken);

    public async Task<ConfigurationTransaction> ApplyChangeSetAsync(
        ConfigurationChangeSet changeSet,
        CancellationToken cancellationToken = default)
    {
        var transaction = new ConfigurationTransaction
        {
            HandlerName = _handler.HandlerName,
            Description = string.Join(", ", changeSet.Settings.Select(kv => $"{kv.Key}={kv.Value}"))
        };

        _logger.LogInformation("Transaction {Id} started: {Description}", transaction.Id, transaction.Description);

        try
        {
            await _dataStore.SaveTransactionAsync(transaction, cancellationToken);

            // 1. Preflight every setting.
            foreach (var (key, value) in changeSet.Settings)
            {
                var preflight = await _handler.PreflightAsync(key, value, cancellationToken);
                transaction.Reports.Add(preflight);
                if (preflight.State == ConfigurationChangeState.Failed ||
                    preflight.State == ConfigurationChangeState.Unsupported)
                {
                    await FailAsync(transaction, "Preflight rejected a setting.", cancellationToken);
                    return transaction;
                }
            }

            // 2. Backup + Apply every setting.
            foreach (var (key, value) in changeSet.Settings)
            {
                var apply = await _handler.ApplyAsync(key, value, cancellationToken);
                transaction.Reports.Add(apply);
                if (apply.State == ConfigurationChangeState.Failed ||
                    apply.State == ConfigurationChangeState.Unsupported)
                {
                    await RollbackAsync(transaction, cancellationToken);
                    return transaction;
                }
            }

            // 3. Restart minimum required component (best effort, non-fatal).
            foreach (var (key, _) in changeSet.Settings)
            {
                var restart = await _handler.RestartAsync(key, cancellationToken);
                transaction.Reports.Add(restart);
            }

            // 4. Read back effective values.
            foreach (var (key, value) in changeSet.Settings)
            {
                var readback = await _handler.ReadbackAsync(key, value, cancellationToken);
                transaction.Reports.Add(readback);
            }

            // 5. Health check.
            var healthy = await _handler.CheckHealthAsync(cancellationToken);
            if (!healthy)
            {
                await RollbackAsync(transaction, cancellationToken);
                return transaction;
            }

            // 6. Smoke inference.
            var smokeOk = await _handler.RunSmokeInferenceAsync(cancellationToken);
            if (!smokeOk)
            {
                transaction.Reports.Add(new ConfigurationChangeReport("smoke_inference", "true")
                {
                    State = ConfigurationChangeState.Failed,
                    Message = "Smoke inference failed; the runtime did not produce output."
                });
                await RollbackAsync(transaction, cancellationToken);
                return transaction;
            }
            else
            {
                transaction.Reports.Add(new ConfigurationChangeReport("smoke_inference", "true")
                {
                    State = ConfigurationChangeState.Verified,
                    VerifiedValue = "ok",
                    Message = "Smoke inference produced output."
                });
            }

            // 7. Compare requested vs effective.
            var verifiedCount = transaction.Reports.Count(r => r.State == ConfigurationChangeState.Verified);
            var totalSettings = changeSet.Settings.Count;
            if (verifiedCount < totalSettings)
            {
                // Settings saved but not yet verifiable (e.g. require restart).
                transaction.Status = ConfigurationTransactionStatus.Committed;
                transaction.FinishedAt = DateTime.UtcNow;
                await _dataStore.SaveTransactionAsync(transaction, cancellationToken);
                await _auditLog.RecordAsync(new AuditLogEntry
                {
                    Category = "configuration",
                    Action = "apply",
                    Target = transaction.Description,
                    Actor = "user",
                    Result = "committed_pending_restart",
                    Detail = $"{verifiedCount}/{totalSettings} settings verified; {totalSettings - verifiedCount} pending restart verification."
                }, cancellationToken);
                return transaction;
            }

            // All verified.
            transaction.Status = ConfigurationTransactionStatus.Committed;
            transaction.FinishedAt = DateTime.UtcNow;
            await _dataStore.SaveTransactionAsync(transaction, cancellationToken);
            await _auditLog.RecordAsync(new AuditLogEntry
            {
                Category = "configuration",
                Action = "apply",
                Target = transaction.Description,
                Actor = "user",
                Result = "committed",
                Detail = "All settings applied and verified."
            }, cancellationToken);
            return transaction;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Transaction {Id} failed unexpectedly", transaction.Id);
            await RollbackAsync(transaction, cancellationToken);
            return transaction;
        }
    }

    /// <summary>Rolls back a transaction, recording every rollback report and the audit entry.</summary>
    public async Task RollbackAsync(ConfigurationTransaction transaction, CancellationToken cancellationToken)
    {
        foreach (var report in transaction.Reports
                     .Where(r => r.State == ConfigurationChangeState.Saved ||
                                 r.State == ConfigurationChangeState.Effective ||
                                 r.State == ConfigurationChangeState.Requested)
                     .GroupBy(r => r.SettingKey))
        {
            var rollback = await _handler.RollbackAsync(report.Key, cancellationToken);
            transaction.Reports.Add(rollback);
        }

        transaction.Status = ConfigurationTransactionStatus.RolledBack;
        transaction.FinishedAt = DateTime.UtcNow;
        await _dataStore.SaveTransactionAsync(transaction, cancellationToken);
        await _auditLog.RecordAsync(new AuditLogEntry
        {
            Category = "configuration",
            Action = "rollback",
            Target = transaction.Description,
            Actor = "user",
            Result = "rolled_back",
            Detail = "One or more settings failed validation; previous values restored."
        }, cancellationToken);
    }

    /// <summary>
    /// Re-applies the previous values recorded by a past committed transaction,
    /// running the full safe pipeline. Produces a new rollback transaction whose
    /// outcome is audited like any other change.
    /// </summary>
    public async Task<ConfigurationTransaction> RollbackCommittedAsync(
        ConfigurationTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        if (transaction.Status != ConfigurationTransactionStatus.Committed)
        {
            throw new InvalidOperationException("Only committed transactions can be rolled back.");
        }

        var changeSet = new ConfigurationChangeSet();
        foreach (var report in transaction.Reports
                     .Where(r => r.PreviousValue != null)
                     .GroupBy(r => r.SettingKey))
        {
            changeSet.Settings[report.Key] = report.Last().PreviousValue!;
        }

        if (changeSet.Settings.Count == 0)
        {
            throw new InvalidOperationException("No previous values recorded for this transaction.");
        }

        var rollbackTransaction = await ApplyChangeSetAsync(changeSet, cancellationToken);
        rollbackTransaction.Description = $"Rollback of {transaction.Description}";
        await _dataStore.SaveTransactionAsync(rollbackTransaction, cancellationToken);

        await _auditLog.RecordAsync(new AuditLogEntry
        {
            Category = "configuration",
            Action = "rollback_committed",
            Target = transaction.Description,
            Actor = "user",
            Result = rollbackTransaction.Status.ToString(),
            Detail = $"Re-applied previous values: {string.Join(", ", changeSet.Settings.Select(kv => $"{kv.Key}={kv.Value}"))}"
        }, cancellationToken);

        return rollbackTransaction;
    }

    private async Task FailAsync(ConfigurationTransaction transaction, string reason, CancellationToken cancellationToken)
    {
        transaction.Status = ConfigurationTransactionStatus.Failed;
        transaction.FinishedAt = DateTime.UtcNow;
        await _dataStore.SaveTransactionAsync(transaction, cancellationToken);
        await _auditLog.RecordAsync(new AuditLogEntry
        {
            Category = "configuration",
            Action = "apply",
            Target = transaction.Description,
            Actor = "user",
            Result = "failed",
            Detail = reason
        }, cancellationToken);
    }
}
