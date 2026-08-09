using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Lcc.Contracts;
using Lcc.Core.Serialization;

namespace Lcc.Infrastructure;

public class AppDataStore : IAppDataStore
{
    private readonly string _connectionString;
    private readonly JsonSerializerOptions _jsonOptions = JsonDefaults.Web;

    public AppDataStore(string dbPath)
    {
        _connectionString = $"Data Source={dbPath}";
    }

    public AppDataStore() : this(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lcc.db"))
    {
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS BenchmarkRuns (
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

            CREATE TABLE IF NOT EXISTS ConfigurationTransactions (
                Id TEXT PRIMARY KEY,
                StartedAt TEXT NOT NULL,
                FinishedAt TEXT,
                Status TEXT NOT NULL,
                HandlerName TEXT NOT NULL,
                Description TEXT NOT NULL,
                ReportsJson TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Profiles (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Description TEXT NOT NULL,
                Version INTEGER NOT NULL,
                IsActive INTEGER NOT NULL,
                Runtime TEXT NOT NULL,
                Agent TEXT,
                Model TEXT,
                SettingsJson TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS AuditEntries (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Timestamp TEXT NOT NULL,
                Category TEXT NOT NULL,
                Action TEXT NOT NULL,
                Target TEXT NOT NULL,
                Actor TEXT NOT NULL,
                Detail TEXT NOT NULL,
                Result TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ElectricityRates (
                Id TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                RatePerKwhUsd REAL NOT NULL,
                Currency TEXT NOT NULL,
                EffectiveFrom TEXT NOT NULL,
                IsActive INTEGER NOT NULL
            );
        ";
        await cmd.ExecuteNonQueryAsync(cancellationToken);

        await EnsureBenchmarkRunColumnsAsync(connection);
    }

    private async Task EnsureBenchmarkRunColumnsAsync(SqliteConnection connection)
    {
        // Column-existence migration so existing databases gain the
        // power-attribution fields without losing data.
        using var checkCmd = connection.CreateCommand();
        checkCmd.CommandText = "PRAGMA table_info(BenchmarkRuns);";
        var existing = new List<string>();
        using (var reader = await checkCmd.ExecuteReaderAsync(CancellationToken.None))
        {
            while (await reader.ReadAsync(CancellationToken.None))
            {
                existing.Add(reader.GetString(reader.GetOrdinal("name")));
            }
        }

        if (!existing.Contains("IdleBaselineWatts"))
        {
            using var alterCmd = connection.CreateCommand();
            alterCmd.CommandText = "ALTER TABLE BenchmarkRuns ADD COLUMN IdleBaselineWatts REAL;";
            await alterCmd.ExecuteNonQueryAsync(CancellationToken.None);
        }

        if (!existing.Contains("AttributedEnergyWattHours"))
        {
            using var alterCmd = connection.CreateCommand();
            alterCmd.CommandText = "ALTER TABLE BenchmarkRuns ADD COLUMN AttributedEnergyWattHours REAL NOT NULL DEFAULT 0;";
            await alterCmd.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    public async Task SaveBenchmarkRunAsync(BenchmarkRunResult run, CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO BenchmarkRuns (
                Id, StartedAt, FinishedAt, Status, DefinitionId, DefinitionName, RuntimeName,
                Model, RunNumber, PromptTokens, GeneratedTokens, TokensPerSecond, TimeToFirstTokenMs,
                TotalDurationMs, AvgPowerWatts, PeakPowerWatts, EnergyWattHours, IdleBaselineWatts,
                AttributedEnergyWattHours, PowerSource,
                EstimatedCostUsd, RatePerKwhUsd, SettingsSnapshotJson, Error
            ) VALUES (
                $id, $started, $finished, $status, $defId, $defName, $runtime,
                $model, $runNumber, $promptTokens, $generatedTokens, $tps, $ttft,
                $duration, $avgPower, $peakPower, $energy, $idleBaseline,
                $attributedEnergy, $powerSource,
                $cost, $rate, $snapshot, $error
            );
        ";
        cmd.Parameters.AddWithValue("$id", run.Id);
        cmd.Parameters.AddWithValue("$started", run.StartedAt.ToString("o"));
        cmd.Parameters.AddWithValue("$finished", run.FinishedAt.HasValue ? run.FinishedAt.Value.ToString("o") : DBNull.Value);
        cmd.Parameters.AddWithValue("$status", run.Status.ToString());
        cmd.Parameters.AddWithValue("$defId", run.DefinitionId);
        cmd.Parameters.AddWithValue("$defName", run.DefinitionName);
        cmd.Parameters.AddWithValue("$runtime", run.RuntimeName);
        cmd.Parameters.AddWithValue("$model", run.Model);
        cmd.Parameters.AddWithValue("$runNumber", run.RunNumber);
        cmd.Parameters.AddWithValue("$promptTokens", run.PromptTokens);
        cmd.Parameters.AddWithValue("$generatedTokens", run.GeneratedTokens);
        cmd.Parameters.AddWithValue("$tps", run.TokensPerSecond);
        cmd.Parameters.AddWithValue("$ttft", run.TimeToFirstTokenMs);
        cmd.Parameters.AddWithValue("$duration", run.TotalDurationMs);
        cmd.Parameters.AddWithValue("$avgPower", run.AvgPowerWatts);
        cmd.Parameters.AddWithValue("$peakPower", run.PeakPowerWatts);
        cmd.Parameters.AddWithValue("$energy", run.EnergyWattHours);
        cmd.Parameters.AddWithValue("$idleBaseline", (object?)run.IdleBaselineWatts ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$attributedEnergy", run.AttributedEnergyWattHours);
        cmd.Parameters.AddWithValue("$powerSource", run.PowerSource);
        cmd.Parameters.AddWithValue("$cost", run.EstimatedCostUsd);
        cmd.Parameters.AddWithValue("$rate", run.RatePerKwhUsd);
        cmd.Parameters.AddWithValue("$snapshot", JsonSerializer.Serialize(run.SettingsSnapshot, _jsonOptions));
        cmd.Parameters.AddWithValue("$error", run.Error);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<List<BenchmarkRunResult>> GetBenchmarkRunsAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        var result = new List<BenchmarkRunResult>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT * FROM BenchmarkRuns
            ORDER BY StartedAt DESC
            LIMIT $limit;
        ";
        cmd.Parameters.AddWithValue("$limit", limit);

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var run = new BenchmarkRunResult
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                StartedAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("StartedAt"))).ToUniversalTime(),
                Status = Enum.Parse<BenchmarkRunStatus>(reader.GetString(reader.GetOrdinal("Status"))),
                DefinitionId = reader.GetString(reader.GetOrdinal("DefinitionId")),
                DefinitionName = reader.GetString(reader.GetOrdinal("DefinitionName")),
                RuntimeName = reader.GetString(reader.GetOrdinal("RuntimeName")),
                Model = reader.GetString(reader.GetOrdinal("Model")),
                RunNumber = reader.GetInt32(reader.GetOrdinal("RunNumber")),
                PromptTokens = reader.GetInt32(reader.GetOrdinal("PromptTokens")),
                GeneratedTokens = reader.GetInt32(reader.GetOrdinal("GeneratedTokens")),
                TokensPerSecond = reader.GetDouble(reader.GetOrdinal("TokensPerSecond")),
                TimeToFirstTokenMs = reader.GetDouble(reader.GetOrdinal("TimeToFirstTokenMs")),
                TotalDurationMs = reader.GetDouble(reader.GetOrdinal("TotalDurationMs")),
                AvgPowerWatts = reader.GetDouble(reader.GetOrdinal("AvgPowerWatts")),
                PeakPowerWatts = reader.GetDouble(reader.GetOrdinal("PeakPowerWatts")),
                EnergyWattHours = reader.GetDouble(reader.GetOrdinal("EnergyWattHours")),
                AttributedEnergyWattHours = reader.GetDouble(reader.GetOrdinal("AttributedEnergyWattHours")),
                PowerSource = reader.GetString(reader.GetOrdinal("PowerSource")),
                EstimatedCostUsd = reader.GetDouble(reader.GetOrdinal("EstimatedCostUsd")),
                RatePerKwhUsd = reader.GetDouble(reader.GetOrdinal("RatePerKwhUsd")),
                Error = reader.GetString(reader.GetOrdinal("Error"))
            };

            var idleOrdinal = reader.GetOrdinal("IdleBaselineWatts");
            if (!reader.IsDBNull(idleOrdinal))
            {
                run.IdleBaselineWatts = reader.GetDouble(idleOrdinal);
            }

            var finishedOrdinal = reader.GetOrdinal("FinishedAt");
            if (!reader.IsDBNull(finishedOrdinal))
            {
                run.FinishedAt = DateTime.Parse(reader.GetString(finishedOrdinal)).ToUniversalTime();
            }

            var snapshotJson = reader.GetString(reader.GetOrdinal("SettingsSnapshotJson"));
            if (!string.IsNullOrWhiteSpace(snapshotJson))
            {
                run.SettingsSnapshot = JsonSerializer.Deserialize<List<SettingSnapshot>>(snapshotJson, _jsonOptions) ?? new();
            }

            result.Add(run);
        }

        return result;
    }

    public async Task SaveTransactionAsync(ConfigurationTransaction transaction, CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO ConfigurationTransactions (Id, StartedAt, FinishedAt, Status, HandlerName, Description, ReportsJson)
            VALUES ($id, $started, $finished, $status, $handler, $desc, $reports);
        ";
        cmd.Parameters.AddWithValue("$id", transaction.Id);
        cmd.Parameters.AddWithValue("$started", transaction.StartedAt.ToString("o"));
        cmd.Parameters.AddWithValue("$finished", transaction.FinishedAt.HasValue ? transaction.FinishedAt.Value.ToString("o") : DBNull.Value);
        cmd.Parameters.AddWithValue("$status", transaction.Status.ToString());
        cmd.Parameters.AddWithValue("$handler", transaction.HandlerName);
        cmd.Parameters.AddWithValue("$desc", transaction.Description);
        cmd.Parameters.AddWithValue("$reports", JsonSerializer.Serialize(transaction.Reports, _jsonOptions));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<List<ConfigurationTransaction>> GetTransactionsAsync(int limit = 50, CancellationToken cancellationToken = default)
    {
        var result = new List<ConfigurationTransaction>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM ConfigurationTransactions ORDER BY StartedAt DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var tx = new ConfigurationTransaction
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                StartedAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("StartedAt"))).ToUniversalTime(),
                Status = Enum.Parse<ConfigurationTransactionStatus>(reader.GetString(reader.GetOrdinal("Status"))),
                HandlerName = reader.GetString(reader.GetOrdinal("HandlerName")),
                Description = reader.GetString(reader.GetOrdinal("Description"))
            };

            var finishedOrdinal = reader.GetOrdinal("FinishedAt");
            if (!reader.IsDBNull(finishedOrdinal))
            {
                tx.FinishedAt = DateTime.Parse(reader.GetString(finishedOrdinal)).ToUniversalTime();
            }

            var reportsJson = reader.GetString(reader.GetOrdinal("ReportsJson"));
            if (!string.IsNullOrWhiteSpace(reportsJson))
            {
                tx.Reports = JsonSerializer.Deserialize<List<ConfigurationChangeReport>>(reportsJson, _jsonOptions) ?? new();
            }

            result.Add(tx);
        }

        return result;
    }

    public async Task SaveProfileAsync(ProfileDefinition profile, CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT OR REPLACE INTO Profiles (Id, Name, Description, Version, IsActive, Runtime, Agent, Model, SettingsJson, CreatedAt, UpdatedAt)
            VALUES ($id, $name, $desc, $version, $isActive, $runtime, $agent, $model, $settings, $created, $updated);
        ";
        cmd.Parameters.AddWithValue("$id", profile.Id);
        cmd.Parameters.AddWithValue("$name", profile.Name);
        cmd.Parameters.AddWithValue("$desc", profile.Description);
        cmd.Parameters.AddWithValue("$version", profile.Version);
        cmd.Parameters.AddWithValue("$isActive", profile.IsActive ? 1 : 0);
        cmd.Parameters.AddWithValue("$runtime", profile.Runtime);
        cmd.Parameters.AddWithValue("$agent", (object?)profile.Agent ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$model", (object?)profile.Model ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$settings", JsonSerializer.Serialize(profile.Settings, _jsonOptions));
        cmd.Parameters.AddWithValue("$created", profile.CreatedAt.ToString("o"));
        cmd.Parameters.AddWithValue("$updated", profile.UpdatedAt.ToString("o"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<List<ProfileDefinition>> GetProfilesAsync(CancellationToken cancellationToken = default)
    {
        var result = new List<ProfileDefinition>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM Profiles ORDER BY IsActive DESC, UpdatedAt DESC;";

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var profile = new ProfileDefinition
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                Description = reader.GetString(reader.GetOrdinal("Description")),
                Version = reader.GetInt32(reader.GetOrdinal("Version")),
                IsActive = reader.GetInt32(reader.GetOrdinal("IsActive")) == 1,
                Runtime = reader.GetString(reader.GetOrdinal("Runtime")),
                CreatedAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("CreatedAt"))).ToUniversalTime(),
                UpdatedAt = DateTime.Parse(reader.GetString(reader.GetOrdinal("UpdatedAt"))).ToUniversalTime()
            };

            var agentOrdinal = reader.GetOrdinal("Agent");
            if (!reader.IsDBNull(agentOrdinal)) profile.Agent = reader.GetString(agentOrdinal);
            var modelOrdinal = reader.GetOrdinal("Model");
            if (!reader.IsDBNull(modelOrdinal)) profile.Model = reader.GetString(modelOrdinal);

            var settingsJson = reader.GetString(reader.GetOrdinal("SettingsJson"));
            if (!string.IsNullOrWhiteSpace(settingsJson))
            {
                profile.Settings = JsonSerializer.Deserialize<Dictionary<string, string>>(settingsJson, _jsonOptions) ?? new();
            }

            result.Add(profile);
        }

        return result;
    }

    public async Task<ProfileDefinition?> GetActiveProfileAsync(CancellationToken cancellationToken = default)
    {
        foreach (var profile in await GetProfilesAsync(cancellationToken))
        {
            if (profile.IsActive) return profile;
        }
        return null;
    }

    public async Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        var profiles = await GetProfilesAsync(cancellationToken);
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var tx = connection.BeginTransaction();

        foreach (var profile in profiles)
        {
            var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Profiles SET IsActive = $active WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$active", profile.Id == profileId ? 1 : 0);
            cmd.Parameters.AddWithValue("$id", profile.Id);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
    }

    public async Task DeleteProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Profiles WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", profileId);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SaveAuditEntryAsync(AuditLogEntry entry, CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO AuditEntries (Timestamp, Category, Action, Target, Actor, Detail, Result)
            VALUES ($ts, $category, $action, $target, $actor, $detail, $result);
        ";
        cmd.Parameters.AddWithValue("$ts", entry.Timestamp.ToString("o"));
        cmd.Parameters.AddWithValue("$category", entry.Category);
        cmd.Parameters.AddWithValue("$action", entry.Action);
        cmd.Parameters.AddWithValue("$target", entry.Target);
        cmd.Parameters.AddWithValue("$actor", entry.Actor);
        cmd.Parameters.AddWithValue("$detail", entry.Detail);
        cmd.Parameters.AddWithValue("$result", entry.Result);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<List<AuditLogEntry>> GetAuditEntriesAsync(int limit = 200, CancellationToken cancellationToken = default)
    {
        var result = new List<AuditLogEntry>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM AuditEntries ORDER BY Timestamp DESC LIMIT $limit;";
        cmd.Parameters.AddWithValue("$limit", limit);

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new AuditLogEntry
            {
                Id = reader.GetInt64(reader.GetOrdinal("Id")),
                Timestamp = DateTime.Parse(reader.GetString(reader.GetOrdinal("Timestamp"))).ToUniversalTime(),
                Category = reader.GetString(reader.GetOrdinal("Category")),
                Action = reader.GetString(reader.GetOrdinal("Action")),
                Target = reader.GetString(reader.GetOrdinal("Target")),
                Actor = reader.GetString(reader.GetOrdinal("Actor")),
                Detail = reader.GetString(reader.GetOrdinal("Detail")),
                Result = reader.GetString(reader.GetOrdinal("Result"))
            });
        }

        return result;
    }

    public async Task SaveElectricityRateAsync(ElectricityRateProfile rate, CancellationToken cancellationToken = default)
    {
        // Deactivate all others, then insert/update this one as active
        var rates = await GetAllElectricityRatesAsync(cancellationToken);

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        using var tx = connection.BeginTransaction();

        foreach (var existing in rates)
        {
            var deactivate = connection.CreateCommand();
            deactivate.Transaction = tx;
            deactivate.CommandText = "UPDATE ElectricityRates SET IsActive = 0 WHERE Id = $id;";
            deactivate.Parameters.AddWithValue("$id", existing.Id);
            await deactivate.ExecuteNonQueryAsync(cancellationToken);
        }

        var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT OR REPLACE INTO ElectricityRates (Id, Name, RatePerKwhUsd, Currency, EffectiveFrom, IsActive)
            VALUES ($id, $name, $rate, $currency, $from, $isActive);
        ";
        cmd.Parameters.AddWithValue("$id", rate.Id);
        cmd.Parameters.AddWithValue("$name", rate.Name);
        cmd.Parameters.AddWithValue("$rate", rate.RatePerKwhUsd);
        cmd.Parameters.AddWithValue("$currency", rate.Currency);
        cmd.Parameters.AddWithValue("$from", rate.EffectiveFrom.ToString("o"));
        cmd.Parameters.AddWithValue("$isActive", rate.IsActive ? 1 : 0);
        await cmd.ExecuteNonQueryAsync(cancellationToken);

        await tx.CommitAsync(cancellationToken);
    }

    private async Task<List<ElectricityRateProfile>> GetAllElectricityRatesAsync(CancellationToken cancellationToken)
    {
        var result = new List<ElectricityRateProfile>();
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT * FROM ElectricityRates;";

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new ElectricityRateProfile
            {
                Id = reader.GetString(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                RatePerKwhUsd = reader.GetDouble(reader.GetOrdinal("RatePerKwhUsd")),
                Currency = reader.GetString(reader.GetOrdinal("Currency")),
                EffectiveFrom = DateTime.Parse(reader.GetString(reader.GetOrdinal("EffectiveFrom"))).ToUniversalTime(),
                IsActive = reader.GetInt32(reader.GetOrdinal("IsActive")) == 1
            });
        }

        return result;
    }

    public async Task<ElectricityRateProfile?> GetActiveElectricityRateAsync(CancellationToken cancellationToken = default)
    {
        foreach (var rate in await GetAllElectricityRatesAsync(cancellationToken))
        {
            if (rate.IsActive) return rate;
        }
        return null;
    }
}
