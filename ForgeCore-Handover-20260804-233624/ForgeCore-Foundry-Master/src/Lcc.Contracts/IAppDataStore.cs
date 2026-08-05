using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

/// <summary>
/// Persistent store for benchmarks, transactions, profiles and audit entries.
/// </summary>
public interface IAppDataStore
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    // Benchmark runs
    Task SaveBenchmarkRunAsync(BenchmarkRunResult run, CancellationToken cancellationToken = default);
    Task<List<BenchmarkRunResult>> GetBenchmarkRunsAsync(int limit = 100, CancellationToken cancellationToken = default);

    // Configuration transactions
    Task SaveTransactionAsync(ConfigurationTransaction transaction, CancellationToken cancellationToken = default);
    Task<List<ConfigurationTransaction>> GetTransactionsAsync(int limit = 50, CancellationToken cancellationToken = default);

    // Profiles
    Task SaveProfileAsync(ProfileDefinition profile, CancellationToken cancellationToken = default);
    Task<List<ProfileDefinition>> GetProfilesAsync(CancellationToken cancellationToken = default);
    Task<ProfileDefinition?> GetActiveProfileAsync(CancellationToken cancellationToken = default);
    Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken = default);
    Task DeleteProfileAsync(string profileId, CancellationToken cancellationToken = default);

    // Audit log
    Task SaveAuditEntryAsync(AuditLogEntry entry, CancellationToken cancellationToken = default);
    Task<List<AuditLogEntry>> GetAuditEntriesAsync(int limit = 200, CancellationToken cancellationToken = default);

    // Electricity rates
    Task SaveElectricityRateAsync(ElectricityRateProfile rate, CancellationToken cancellationToken = default);
    Task<ElectricityRateProfile?> GetActiveElectricityRateAsync(CancellationToken cancellationToken = default);
}
