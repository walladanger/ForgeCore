namespace Lcc.Contracts;

public enum ConfigurationTransactionStatus
{
    Pending,
    InProgress,
    Committed,
    RolledBack,
    Failed
}
