using System;
using System.Text.Json.Serialization;

namespace Lcc.App.Themes;

public class ThemePreset
{
    public string Name { get; set; } = "Default";
    public string Description { get; set; } = "";

    public string WindowBg { get; set; } = "#0D1017";
    public string PanelBg { get; set; } = "#141821";
    public string HeaderBg { get; set; } = "#0F131B";
    public string CardBg { get; set; } = "#0F131B";
    public string BorderColor { get; set; } = "#232A36";
    public string TextBoxBg { get; set; } = "#0D1117";

    public string TextPrimary { get; set; } = "#E2E8F0";
    public string TextSecondary { get; set; } = "#A0AEC0";
    public string TextMuted { get; set; } = "#718096";
    public string TextDim { get; set; } = "#576070";
    public string TextDark { get; set; } = "#4A5568";

    public string AccentCyan { get; set; } = "#00F0FF";
    public string AccentPurple { get; set; } = "#D800FF";
    public string AccentGreen { get; set; } = "#00FF66";
    public string AccentOrange { get; set; } = "#FF8A00";
    public string AccentYellow { get; set; } = "#F2B441";
    public string AccentBlue { get; set; } = "#6E8BFF";

    public string StatusSuccess { get; set; } = "#3DD6A8";
    public string StatusWarning { get; set; } = "#F2B441";
    public string StatusError { get; set; } = "#FF4444";

    public double CornerRadius { get; set; } = 12;
    public double CornerRadiusSmall { get; set; } = 8;
    public double BorderThickness { get; set; } = 1;
    public double PanelOpacity { get; set; } = 1.0;

    public string HeaderStyle { get; set; } = "solid";
    public string PanelStyle { get; set; } = "solid";
    public string FontFamily { get; set; } = "Segoe UI";
    public double HeaderFontSize { get; set; } = 20;
    public double TitleFontSize { get; set; } = 12;
    public double ValueFontSize { get; set; } = 42;

    [JsonIgnore]
    public string Title => Name.ToUpperInvariant();
}
