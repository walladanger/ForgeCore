using System;

namespace Lcc.Contracts;

public class ElectricityRateProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public double RatePerKwhUsd { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; }
}
