namespace Lcc.Contracts;

/// <summary>
/// Describes an inference backend that ForgeCore can manage as a server-side runtime.
/// </summary>
public class RuntimeEndpointDescriptor
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string RuntimeType { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool RequiresRestart { get; set; }
    public bool IsHealthy { get; set; }
    public string Status { get; set; } = "Unknown";
}
