namespace Lcc.Contracts;

public class DeviceIdentity
{
    public string VendorId { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string SerialNumber { get; set; } = string.Empty;

    public override bool Equals(object? obj)
    {
        if (obj is not DeviceIdentity other) return false;
        return VendorId == other.VendorId &&
               DeviceId == other.DeviceId &&
               SerialNumber == other.SerialNumber;
    }

    public override int GetHashCode()
    {
        return System.HashCode.Combine(VendorId, DeviceId, SerialNumber);
    }
}
