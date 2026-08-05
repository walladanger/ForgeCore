using System.Collections.Generic;

namespace Lcc.Contracts;

public class ConfigurationChangeSet
{
    public string Id { get; set; } = string.Empty;
    public Dictionary<string, string> Settings { get; set; } = new();
}
