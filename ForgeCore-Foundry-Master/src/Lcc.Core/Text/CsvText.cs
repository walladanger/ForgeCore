using System;

namespace Lcc.Core.Text;

/// <summary>CSV field formatting shared by the exporters.</summary>
public static class CsvText
{
    /// <summary>Always wraps the field in quotes, doubling any embedded quote.</summary>
    public static string Quote(string? value)
        => "\"" + (value ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>Quotes the field only when it contains a separator, quote or newline.</summary>
    public static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        return text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r')
            ? Quote(text)
            : text;
    }
}
