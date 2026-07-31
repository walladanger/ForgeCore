using System;
using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// A full configuration transaction: the audit trail and per-setting reports
/// produced by a single configuration change attempt.
/// </summary>
public class ConfigurationTransaction
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public ConfigurationTransactionStatus Status { get; set; } = ConfigurationTransactionStatus.Pending;
    public string HandlerName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<ConfigurationChangeReport> Reports { get; set; } = new();

    public bool AllVerified =>
        Reports.Count > 0 &&
        Reports.TrueForAll(r =>
            r.State == ConfigurationChangeState.Verified ||
            r.State == ConfigurationChangeState.Unsupported);
}
