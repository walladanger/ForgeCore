using System;

namespace Lcc.Contracts;

public enum PowerSourceKind
{
    ActualWall,
    DeviceTelemetry,
    Estimated,
    Unknown
}

public class PowerReading
{
    public DateTime Timestamp { get; set; }
    public double PowerWatts { get; set; }
    public PowerSourceKind Source { get; set; } = PowerSourceKind.Unknown;
    public string MeterName { get; set; } = string.Empty;
}
