using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Lcc.App.Diagnostics;

namespace Lcc.App.Themes;

public static class ThemeManager
{
    private static readonly string PresetsDir = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "themes");
    private static readonly string CustomFile = Path.Combine(PresetsDir, "custom.json");

    public static ThemePreset Current { get; private set; } = CreateDefault();

    public static event Action<ThemePreset>? ThemeChanged;

    public static void Apply(ThemePreset preset)
    {
        Current = preset;
        var r = Application.Current?.Resources;
        if (r == null) return;

        r["WindowBg"] = new SolidColorBrush(Color.Parse(preset.WindowBg));
        r["PanelBg"] = new SolidColorBrush(Color.Parse(preset.PanelBg));
        r["HeaderBg"] = new SolidColorBrush(Color.Parse(preset.HeaderBg));
        r["CardBg"] = new SolidColorBrush(Color.Parse(preset.CardBg));
        r["BorderBrush"] = new SolidColorBrush(Color.Parse(preset.BorderColor));
        r["TextBoxBg"] = new SolidColorBrush(Color.Parse(preset.TextBoxBg));

        r["TextPrimary"] = new SolidColorBrush(Color.Parse(preset.TextPrimary));
        r["TextSecondary"] = new SolidColorBrush(Color.Parse(preset.TextSecondary));
        r["TextMuted"] = new SolidColorBrush(Color.Parse(preset.TextMuted));
        r["TextDim"] = new SolidColorBrush(Color.Parse(preset.TextDim));
        r["TextDark"] = new SolidColorBrush(Color.Parse(preset.TextDark));

        r["AccentCyan"] = new SolidColorBrush(Color.Parse(preset.AccentCyan));
        r["AccentPurple"] = new SolidColorBrush(Color.Parse(preset.AccentPurple));
        r["AccentGreen"] = new SolidColorBrush(Color.Parse(preset.AccentGreen));
        r["AccentOrange"] = new SolidColorBrush(Color.Parse(preset.AccentOrange));
        r["AccentYellow"] = new SolidColorBrush(Color.Parse(preset.AccentYellow));
        r["AccentBlue"] = new SolidColorBrush(Color.Parse(preset.AccentBlue));

        r["StatusSuccess"] = new SolidColorBrush(Color.Parse(preset.StatusSuccess));
        r["StatusWarning"] = new SolidColorBrush(Color.Parse(preset.StatusWarning));
        r["StatusError"] = new SolidColorBrush(Color.Parse(preset.StatusError));

        ThemeChanged?.Invoke(preset);
    }

    public static void ApplyDefault() => Apply(CreateDefault());
    public static void ApplyGlassy() => Apply(CreateGlassy());
    public static void ApplyMidnight() => Apply(CreateMidnight());
    public static void ApplySynthWave() => Apply(CreateSynthWave());
    public static void ApplyCleanLight() => Apply(CreateCleanLight());

    public static List<ThemePreset> GetBuiltInPresets() => new()
    {
        CreateDefault(), CreateGlassy(), CreateMidnight(), CreateSynthWave(), CreateCleanLight()
    };

    public static List<ThemePreset> GetSavedPresets()
    {
        var presets = new List<ThemePreset>();
        if (!Directory.Exists(PresetsDir)) return presets;
        foreach (var file in Directory.GetFiles(PresetsDir, "*.json"))
        {
            try
            {
                var json = File.ReadAllText(file);
                var preset = JsonSerializer.Deserialize<ThemePreset>(json);
                if (preset != null) presets.Add(preset);
            }
            catch (Exception exception)
            {
                AppDiagnostics.ReportWarning(nameof(ThemeManager), exception, $"Skipped unreadable theme preset {file}.");
            }
        }
        return presets;
    }

    public static void SavePreset(ThemePreset preset)
    {
        Directory.CreateDirectory(PresetsDir);
        var json = JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true });
        var safeName = string.Join("_", preset.Name.Split(Path.GetInvalidFileNameChars()));
        File.WriteAllText(Path.Combine(PresetsDir, $"{safeName}.json"), json);
    }

    public static void SaveAsCustom(ThemePreset preset)
    {
        preset.Name = "Custom";
        Directory.CreateDirectory(PresetsDir);
        var json = JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(CustomFile, json);
    }

    public static ThemePreset? LoadCustom()
    {
        if (!File.Exists(CustomFile)) return null;
        try
        {
            var json = File.ReadAllText(CustomFile);
            return JsonSerializer.Deserialize<ThemePreset>(json);
        }
        catch (Exception exception)
        {
            AppDiagnostics.ReportWarning(nameof(ThemeManager), exception, $"Could not load custom theme {CustomFile}.");
            return null;
        }
    }

    public static ThemePreset CreateFromWindowsTheme(string sourceName, string themeText)
    {
        var colors = ParseWindowsThemeColors(themeText);
        var window = colors.GetValueOrDefault("Window", (248, 250, 252));
        var text = colors.GetValueOrDefault("WindowText", (226, 232, 240));
        var background = colors.GetValueOrDefault("Background", window);
        var face = colors.GetValueOrDefault("ButtonFace", window);
        var muted = colors.GetValueOrDefault("GrayText", Blend(text, window, 0.45));
        var highlight = colors.GetValueOrDefault("Highlight", colors.GetValueOrDefault("HotTrackingColor", (0, 240, 255)));
        var menu = colors.GetValueOrDefault("Menu", face);
        var isDark = Luminance(background) < 0.45 || Luminance(window) < 0.45;
        var safeName = Path.GetFileNameWithoutExtension(sourceName);

        if (isDark)
        {
            return new ThemePreset
            {
                Name = $"Windows {safeName}",
                Description = "Imported from a Windows .theme color palette",
                WindowBg = Hex(Blend(background, (0, 0, 0), 0.68)),
                PanelBg = Hex(Blend(menu, (255, 255, 255), 0.08)),
                HeaderBg = Hex(Blend(background, (0, 0, 0), 0.82)),
                CardBg = Hex(Blend(face, (255, 255, 255), 0.06)),
                BorderColor = Hex(Blend(highlight, (20, 24, 33), 0.38)),
                TextBoxBg = Hex(Blend(background, (0, 0, 0), 0.78)),
                TextPrimary = Hex(EnsureReadable(text, background, true)),
                TextSecondary = Hex(Blend(EnsureReadable(text, background, true), muted, 0.68)),
                TextMuted = Hex(muted),
                TextDim = Hex(Blend(muted, background, 0.72)),
                TextDark = Hex(Blend(muted, background, 0.5)),
                AccentCyan = Hex(highlight),
                AccentPurple = Hex(RotateAccent(highlight, 88)),
                AccentGreen = Hex(RotateAccent(highlight, 148)),
                AccentOrange = Hex(RotateAccent(highlight, 236)),
                AccentYellow = Hex(RotateAccent(highlight, 204)),
                AccentBlue = Hex(RotateAccent(highlight, 32)),
                StatusSuccess = "#3DD6A8",
                StatusWarning = "#F2B441",
                StatusError = "#FF4444",
                HeaderStyle = "windows-theme",
                PanelStyle = "windows-theme"
            };
        }

        return new ThemePreset
        {
            Name = $"Windows {safeName}",
            Description = "Imported from a Windows .theme color palette",
            WindowBg = Hex(Blend(window, (0, 0, 0), 0.04)),
            PanelBg = Hex(window),
            HeaderBg = Hex(Blend(menu, (0, 0, 0), 0.08)),
            CardBg = Hex(Blend(face, window, 0.86)),
            BorderColor = Hex(Blend(text, window, 0.18)),
            TextBoxBg = Hex(Blend(window, (0, 0, 0), 0.03)),
            TextPrimary = Hex(EnsureReadable(text, window, false)),
            TextSecondary = Hex(Blend(EnsureReadable(text, window, false), muted, 0.64)),
            TextMuted = Hex(muted),
            TextDim = Hex(Blend(muted, window, 0.58)),
            TextDark = Hex(Blend(text, window, 0.44)),
            AccentCyan = Hex(highlight),
            AccentPurple = Hex(RotateAccent(highlight, 88)),
            AccentGreen = Hex(RotateAccent(highlight, 148)),
            AccentOrange = Hex(RotateAccent(highlight, 236)),
            AccentYellow = Hex(RotateAccent(highlight, 204)),
            AccentBlue = Hex(RotateAccent(highlight, 32)),
            StatusSuccess = "#059669",
            StatusWarning = "#D97706",
            StatusError = "#DC2626",
            HeaderStyle = "windows-theme",
            PanelStyle = "windows-theme"
        };
    }

    public static void DeletePreset(string name)
    {
        if (!Directory.Exists(PresetsDir)) return;
        var safeName = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
        var path = Path.Combine(PresetsDir, $"{safeName}.json");
        if (File.Exists(path)) File.Delete(path);
    }

    private static Dictionary<string, (int R, int G, int B)> ParseWindowsThemeColors(string themeText)
    {
        var result = new Dictionary<string, (int R, int G, int B)>(StringComparer.OrdinalIgnoreCase);
        var inColors = false;
        foreach (var rawLine in themeText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inColors = line.Equals("[Control Panel\\Colors]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inColors)
            {
                continue;
            }

            var equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            var key = line[..equals].Trim();
            var value = line[(equals + 1)..].Trim().Trim('"');
            if (TryParseWindowsRgb(value, out var rgb))
            {
                result[key] = rgb;
            }
        }

        return result;
    }

    private static bool TryParseWindowsRgb(string value, out (int R, int G, int B) rgb)
    {
        rgb = default;
        var parts = value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out var r) ||
            !int.TryParse(parts[1], out var g) ||
            !int.TryParse(parts[2], out var b))
        {
            return false;
        }

        rgb = (ClampByte(r), ClampByte(g), ClampByte(b));
        return true;
    }

    private static (int R, int G, int B) EnsureReadable((int R, int G, int B) text, (int R, int G, int B) background, bool darkBackground)
    {
        var contrast = Math.Abs(Luminance(text) - Luminance(background));
        if (contrast >= 0.36)
        {
            return text;
        }

        return darkBackground ? (242, 246, 252) : (26, 32, 44);
    }

    private static (int R, int G, int B) Blend((int R, int G, int B) foreground, (int R, int G, int B) background, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return (
            ClampByte((int)Math.Round(foreground.R * amount + background.R * (1 - amount))),
            ClampByte((int)Math.Round(foreground.G * amount + background.G * (1 - amount))),
            ClampByte((int)Math.Round(foreground.B * amount + background.B * (1 - amount))));
    }

    private static (int R, int G, int B) RotateAccent((int R, int G, int B) color, int degrees)
    {
        var channels = new[] { color.R, color.G, color.B };
        var shift = Math.Abs(degrees / 80) % 3;
        return (channels[shift], channels[(shift + 1) % 3], channels[(shift + 2) % 3]);
    }

    private static double Luminance((int R, int G, int B) color) =>
        (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;

    private static string Hex((int R, int G, int B) color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static int ClampByte(int value) => Math.Clamp(value, 0, 255);

    public static ThemePreset CreateDefault() => new()
    {
        Name = "Default",
        Description = "Dark blue-purple theme",
        WindowBg = "#0D1017",
        PanelBg = "#141821",
        HeaderBg = "#0F131B",
        CardBg = "#0F131B",
        BorderColor = "#232A36",
        TextBoxBg = "#0D1117",
        TextPrimary = "#E2E8F0",
        TextSecondary = "#A0AEC0",
        TextMuted = "#718096",
        TextDim = "#576070",
        TextDark = "#4A5568",
        AccentCyan = "#00F0FF",
        AccentPurple = "#D800FF",
        AccentGreen = "#00FF66",
        AccentOrange = "#FF8A00",
        AccentYellow = "#F2B441",
        AccentBlue = "#6E8BFF",
        StatusSuccess = "#3DD6A8",
        StatusWarning = "#F2B441",
        StatusError = "#FF4444",
        CornerRadius = 12,
        CornerRadiusSmall = 8,
        BorderThickness = 1,
        PanelOpacity = 1.0,
        HeaderStyle = "solid",
        PanelStyle = "solid",
        FontFamily = "Segoe UI",
        HeaderFontSize = 20,
        TitleFontSize = 12,
        ValueFontSize = 42
    };

    public static ThemePreset CreateGlassy() => new()
    {
        Name = "Glass",
        Description = "Frosted glass with transparency",
        WindowBg = "#0A1628",
        PanelBg = "#1A2744",
        HeaderBg = "#142038",
        CardBg = "#162340",
        BorderColor = "#3A5A8C",
        TextBoxBg = "#0E1A30",
        TextPrimary = "#E8F0FF",
        TextSecondary = "#B0C8E8",
        TextMuted = "#7090B8",
        TextDim = "#506888",
        TextDark = "#405878",
        AccentCyan = "#40D8FF",
        AccentPurple = "#A060FF",
        AccentGreen = "#40FF90",
        AccentOrange = "#FFA040",
        AccentYellow = "#FFE060",
        AccentBlue = "#60A0FF",
        StatusSuccess = "#50E8B0",
        StatusWarning = "#FFD060",
        StatusError = "#FF6060",
        CornerRadius = 16,
        CornerRadiusSmall = 10,
        BorderThickness = 1,
        PanelOpacity = 0.85,
        HeaderStyle = "glass",
        PanelStyle = "glass",
        FontFamily = "Segoe UI",
        HeaderFontSize = 20,
        TitleFontSize = 12,
        ValueFontSize = 42
    };

    public static ThemePreset CreateMidnight() => new()
    {
        Name = "Midnight",
        Description = "Slick black with chrome shine",
        WindowBg = "#080808",
        PanelBg = "#121212",
        HeaderBg = "#0E0E0E",
        CardBg = "#101010",
        BorderColor = "#2A2A2A",
        TextBoxBg = "#0A0A0A",
        TextPrimary = "#F0F0F0",
        TextSecondary = "#C0C0C0",
        TextMuted = "#808080",
        TextDim = "#606060",
        TextDark = "#505050",
        AccentCyan = "#00E0FF",
        AccentPurple = "#C050FF",
        AccentGreen = "#00FF80",
        AccentOrange = "#FFB020",
        AccentYellow = "#FFD840",
        AccentBlue = "#4090FF",
        StatusSuccess = "#40E8A0",
        StatusWarning = "#FFD040",
        StatusError = "#FF4040",
        CornerRadius = 6,
        CornerRadiusSmall = 4,
        BorderThickness = 1,
        PanelOpacity = 1.0,
        HeaderStyle = "shine",
        PanelStyle = "shine",
        FontFamily = "Segoe UI",
        HeaderFontSize = 20,
        TitleFontSize = 12,
        ValueFontSize = 42
    };

    public static ThemePreset CreateSynthWave() => new()
    {
        Name = "Synth Wave",
        Description = "Retro 80s neon aesthetic",
        WindowBg = "#1A0A2E",
        PanelBg = "#2D1B4E",
        HeaderBg = "#221040",
        CardBg = "#281848",
        BorderColor = "#6E3FA3",
        TextBoxBg = "#160830",
        TextPrimary = "#FFE8FF",
        TextSecondary = "#D0A0E0",
        TextMuted = "#A070C0",
        TextDim = "#705090",
        TextDark = "#604080",
        AccentCyan = "#00FFFF",
        AccentPurple = "#FF00FF",
        AccentGreen = "#39FF14",
        AccentOrange = "#FF6EC7",
        AccentYellow = "#FFD700",
        AccentBlue = "#7B68EE",
        StatusSuccess = "#39FF14",
        StatusWarning = "#FFD700",
        StatusError = "#FF1493",
        CornerRadius = 10,
        CornerRadiusSmall = 6,
        BorderThickness = 2,
        PanelOpacity = 1.0,
        HeaderStyle = "neon",
        PanelStyle = "neon",
        FontFamily = "Segoe UI",
        HeaderFontSize = 22,
        TitleFontSize = 12,
        ValueFontSize = 44
    };

    public static ThemePreset CreateCleanLight() => new()
    {
        Name = "Light",
        Description = "Clean light professional theme",
        WindowBg = "#F5F7FA",
        PanelBg = "#FFFFFF",
        HeaderBg = "#EEF1F5",
        CardBg = "#FFFFFF",
        BorderColor = "#D8DDE6",
        TextBoxBg = "#F0F2F5",
        TextPrimary = "#1A202C",
        TextSecondary = "#4A5568",
        TextMuted = "#718096",
        TextDim = "#A0AEC0",
        TextDark = "#CBD5E0",
        AccentCyan = "#0891B2",
        AccentPurple = "#7C3AED",
        AccentGreen = "#059669",
        AccentOrange = "#D97706",
        AccentYellow = "#CA8A04",
        AccentBlue = "#2563EB",
        StatusSuccess = "#059669",
        StatusWarning = "#D97706",
        StatusError = "#DC2626",
        CornerRadius = 12,
        CornerRadiusSmall = 8,
        BorderThickness = 1,
        PanelOpacity = 1.0,
        HeaderStyle = "solid",
        PanelStyle = "solid",
        FontFamily = "Segoe UI",
        HeaderFontSize = 20,
        TitleFontSize = 12,
        ValueFontSize = 42
    };
}
