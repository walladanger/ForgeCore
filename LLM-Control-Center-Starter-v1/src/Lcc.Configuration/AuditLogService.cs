using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Lcc.Contracts;

namespace Lcc.Configuration;

public class AuditLogService : IAuditLog
{
    private readonly IAppDataStore _dataStore;
    private readonly ILogger<AuditLogService> _logger;

    public AuditLogService(IAppDataStore dataStore, ILogger<AuditLogService> logger)
    {
        _dataStore = dataStore;
        _logger = logger;
    }

    public async Task RecordAsync(AuditLogEntry entry, CancellationToken cancellationToken = default)
    {
        try
        {
            await _dataStore.SaveAuditEntryAsync(entry, cancellationToken);
        }
        catch (System.Exception ex)
        {
            _logger.LogError(ex, "Failed to persist audit entry {Action}/{Result}", entry.Action, entry.Result);
        }
    }

    public Task<List<AuditLogEntry>> GetRecentAsync(int limit = 200, CancellationToken cancellationToken = default)
    {
        return _dataStore.GetAuditEntriesAsync(limit, cancellationToken);
    }
}
