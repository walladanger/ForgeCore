using System;
using System.Collections.Generic;

namespace Lcc.Contracts;

/// <summary>
/// A versioned collection of settings that can be applied together.
/// </summary>
public class ProfileDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public bool IsActive { get; set; }
    public string Runtime { get; set; } = "ForgeCore";
    public string? Agent { get; set; }
    public string? Model { get; set; }
    public Dictionary<string, string> Settings { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
