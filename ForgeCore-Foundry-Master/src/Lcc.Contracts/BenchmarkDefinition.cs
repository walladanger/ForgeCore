using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// A named, immutable benchmark definition. Results are comparable only when
/// the same definition (by Id) is used.
/// </summary>
public class BenchmarkDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = "Generation";
    public string Prompt { get; set; } = string.Empty;
    public int? MaxTokens { get; set; }
    public double? Temperature { get; set; }
    public IReadOnlyList<string> Tags { get; set; } = System.Array.Empty<string>();
}
