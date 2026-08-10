using System.Text.Json;

namespace Lcc.Core.Serialization;

/// <summary>Serializer options shared by the ForgeCore stores and exporters.</summary>
public static class JsonDefaults
{
    /// <summary>Web defaults (camelCase, case-insensitive reads) for persisted records.</summary>
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Web defaults for human-editable files.</summary>
    public static readonly JsonSerializerOptions WebIndented = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    /// <summary>Indented output keeping the CLR property names.</summary>
    public static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true
    };

    /// <summary>Indented camelCase output for exported bundles.</summary>
    public static readonly JsonSerializerOptions CamelCaseIndented = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };
}
