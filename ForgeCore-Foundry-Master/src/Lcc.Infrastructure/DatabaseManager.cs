using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Lcc.Contracts;

namespace Lcc.Infrastructure;

public class DatabaseManager
{
    private readonly string _connectionString;

    public DatabaseManager(string dbPath)
    {
        _connectionString = $"Data Source={dbPath}";
    }

    public DatabaseManager() : this(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lcc.db"))
    {
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        // Execute table creation scripts (initial migrations)
        var createTablesCmd = connection.CreateCommand();
        createTablesCmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS DeviceIdentities (
                SerialNumber TEXT PRIMARY KEY,
                VendorId TEXT NOT NULL,
                DeviceId TEXT NOT NULL,
                Name TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS MetricDescriptors (
                Key TEXT PRIMARY KEY,
                Name TEXT NOT NULL,
                Unit TEXT NOT NULL,
                SourceKind TEXT NOT NULL,
                Classification TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS MetricSamples (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MetricKey TEXT NOT NULL,
                Value REAL NOT NULL,
                Timestamp TEXT NOT NULL,
                DeviceSerialNumber TEXT,
                Confidence REAL NOT NULL,
                FOREIGN KEY(DeviceSerialNumber) REFERENCES DeviceIdentities(SerialNumber)
            );
        ";
        await createTablesCmd.ExecuteNonQueryAsync(cancellationToken);

        // Populate default MetricDescriptors
        var insertDescriptorsCmd = connection.CreateCommand();
        insertDescriptorsCmd.CommandText = @"
            INSERT OR IGNORE INTO MetricDescriptors (Key, Name, Unit, SourceKind, Classification) VALUES
            ('cpu_utilization', 'CPU Utilization', '%', 'CPU', 'Actual'),
            ('ram_utilization', 'RAM Utilization', '%', 'RAM', 'Actual'),
            ('gpu_utilization', 'GPU Utilization', '%', 'GPU', 'Actual'),
            ('vram_utilization', 'VRAM Utilization', '%', 'GPU', 'Actual');
        ";
        await insertDescriptorsCmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SaveSamplesAsync(IEnumerable<MetricSample> samples, CancellationToken cancellationToken = default)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        using var transaction = connection.BeginTransaction();

        try
        {
            foreach (var sample in samples)
            {
                // Ensure device identity is stored first
                if (sample.DeviceIdentity != null)
                {
                    var insertDeviceCmd = connection.CreateCommand();
                    insertDeviceCmd.Transaction = transaction;
                    insertDeviceCmd.CommandText = @"
                        INSERT OR IGNORE INTO DeviceIdentities (SerialNumber, VendorId, DeviceId, Name)
                        VALUES ($sn, $vid, $did, $name);
                    ";
                    insertDeviceCmd.Parameters.AddWithValue("$sn", sample.DeviceIdentity.SerialNumber);
                    insertDeviceCmd.Parameters.AddWithValue("$vid", sample.DeviceIdentity.VendorId);
                    insertDeviceCmd.Parameters.AddWithValue("$did", sample.DeviceIdentity.DeviceId);
                    insertDeviceCmd.Parameters.AddWithValue("$name", sample.DeviceIdentity.Name);
                    await insertDeviceCmd.ExecuteNonQueryAsync(cancellationToken);
                }

                // Insert metric sample
                var insertSampleCmd = connection.CreateCommand();
                insertSampleCmd.Transaction = transaction;
                insertSampleCmd.CommandText = @"
                    INSERT INTO MetricSamples (MetricKey, Value, Timestamp, DeviceSerialNumber, Confidence)
                    VALUES ($key, $val, $time, $sn, $conf);
                ";
                insertSampleCmd.Parameters.AddWithValue("$key", sample.MetricKey);
                insertSampleCmd.Parameters.AddWithValue("$val", sample.Value);
                insertSampleCmd.Parameters.AddWithValue("$time", sample.Timestamp.ToString("o"));
                insertSampleCmd.Parameters.AddWithValue("$sn", (object?)sample.DeviceIdentity?.SerialNumber ?? DBNull.Value);
                insertSampleCmd.Parameters.AddWithValue("$conf", sample.Confidence);
                await insertSampleCmd.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<IEnumerable<MetricSample>> GetSamplesAsync(string metricKey, DateTime since, CancellationToken cancellationToken = default)
    {
        var result = new List<MetricSample>();

        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        var cmd = connection.CreateCommand();
        cmd.CommandText = @"
            SELECT s.MetricKey, s.Value, s.Timestamp, s.Confidence, 
                   d.SerialNumber, d.VendorId, d.DeviceId, d.Name as DeviceName
            FROM MetricSamples s
            LEFT JOIN DeviceIdentities d ON s.DeviceSerialNumber = d.SerialNumber
            WHERE s.MetricKey = $key AND s.Timestamp >= $since
            ORDER BY s.Timestamp ASC;
        ";
        cmd.Parameters.AddWithValue("$key", metricKey);
        cmd.Parameters.AddWithValue("$since", since.ToString("o"));

        using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            DeviceIdentity? deviceIdentity = null;
            if (!reader.IsDBNull(reader.GetOrdinal("SerialNumber")))
            {
                deviceIdentity = new DeviceIdentity
                {
                    SerialNumber = reader.GetString(reader.GetOrdinal("SerialNumber")),
                    VendorId = reader.GetString(reader.GetOrdinal("VendorId")),
                    DeviceId = reader.GetString(reader.GetOrdinal("DeviceId")),
                    Name = reader.GetString(reader.GetOrdinal("DeviceName"))
                };
            }

            result.Add(new MetricSample
            {
                MetricKey = reader.GetString(reader.GetOrdinal("MetricKey")),
                Value = reader.GetDouble(reader.GetOrdinal("Value")),
                Timestamp = DateTime.Parse(reader.GetString(reader.GetOrdinal("Timestamp"))).ToUniversalTime(),
                Confidence = reader.GetDouble(reader.GetOrdinal("Confidence")),
                DeviceIdentity = deviceIdentity
            });
        }

        return result;
    }
}
