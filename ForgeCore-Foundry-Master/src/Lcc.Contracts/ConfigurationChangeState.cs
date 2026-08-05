namespace Lcc.Contracts;

public enum ConfigurationChangeState
{
    Requested,
    Saved,
    Effective,
    Verified,
    Unsupported,
    Unknown,
    Failed,
    RolledBack
}
