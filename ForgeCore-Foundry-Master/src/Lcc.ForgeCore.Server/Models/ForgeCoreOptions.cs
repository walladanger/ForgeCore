namespace ForgeCore.Server.Models;

public sealed class ForgeCoreOptions
{
    public string ListenUrl { get; set; } = "http://127.0.0.1:5271";
    public string ActiveRuntimeId { get; set; } = "llama-cpp";
    public List<RuntimeDefinition> Runtimes { get; set; } = [];
}

public sealed class RuntimeDefinition
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Type { get; set; } = "openai-compatible";
    public string BaseUrl { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public bool AutoStart { get; set; }
    public string ExecutablePath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
    public string HealthPath { get; set; } = "/models";
    public string Notes { get; set; } = string.Empty;
}

public sealed record RuntimeStatus(
    RuntimeDefinition Runtime,
    bool IsActive,
    bool IsReachable,
    bool IsManagedProcessRunning,
    int? ProcessId,
    string Status,
    DateTimeOffset CheckedAtUtc);

public sealed record HealthResponse(
    string Service,
    string Version,
    string Status,
    string ActiveRuntimeId,
    bool BackendReachable,
    DateTimeOffset CheckedAtUtc);
