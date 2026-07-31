namespace Lcc.Contracts;

public class HardwareDevice
{
    public DeviceIdentity Identity { get; set; } = new();
    public string DeviceType { get; set; } = string.Empty; // e.g. "GPU", "CPU", "RAM"
    public long TotalMemoryBytes { get; set; }
}
