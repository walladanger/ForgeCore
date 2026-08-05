using System;

namespace Lcc.Contracts;

public class MetricSample
{
    public string MetricKey { get; set; } = string.Empty;
    public double Value { get; set; }
    public DateTime Timestamp { get; set; }
    public DeviceIdentity? DeviceIdentity { get; set; }
    public double Confidence { get; set; } // confidence score, e.g. 1.0 for actual
}
