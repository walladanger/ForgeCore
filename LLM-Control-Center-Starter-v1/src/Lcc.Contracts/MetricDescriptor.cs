namespace Lcc.Contracts;

public class MetricDescriptor
{
    public string Key { get; set; } = string.Empty; // e.g. "cpu_utilization"
    public string Name { get; set; } = string.Empty; // e.g. "CPU Utilization"
    public string Unit { get; set; } = string.Empty; // e.g. "%", "MB", "W"
    public string SourceKind { get; set; } = string.Empty; // e.g. "CPU", "GPU", "RAM"
    public MetricConfidence Classification { get; set; }
}
