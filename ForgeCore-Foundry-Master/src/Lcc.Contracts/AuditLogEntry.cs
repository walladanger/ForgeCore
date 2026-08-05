using System;
using System.Threading;
using System.Threading.Tasks;

namespace Lcc.Contracts;

public class AuditLogEntry
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Category { get; set; } = string.Empty;   // "configuration", "benchmark", "profile", "system"
    public string Action { get; set; } = string.Empty;     // "apply", "rollback", "verify", "run"
    public string Target { get; set; } = string.Empty;     // setting key, profile id, benchmark id
    public string Actor { get; set; } = string.Empty;      // "user", "auto", "agent"
    public string Detail { get; set; } = string.Empty;     // human readable description
    public string Result { get; set; } = string.Empty;     // "committed", "rolled_back", "failed", "ok"
}

public interface IAuditLog
{
    Task RecordAsync(AuditLogEntry entry, CancellationToken cancellationToken = default);
}
