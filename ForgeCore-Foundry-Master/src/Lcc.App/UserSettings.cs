using System;
using System.IO;
using System.Text.Json;
using Lcc.App.Diagnostics;

namespace Lcc.App
{
    public class UserSettings
    {
        // Path to the local application data folder used for persisting settings.
        private static readonly string AppDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LLM Control Center");

        private static readonly string SettingsFilePath = Path.Combine(AppDataDirectory, "settings.json");
        public bool VerboseLogging { get; set; }
        public string AppLogPath { get; set; } = string.Empty;
        public string ConfigDirectory { get; set; } = string.Empty;

        public void Save()
        {
            var dir = Path.GetDirectoryName(SettingsFilePath) ?? "";
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFilePath, json);
        }

        public static UserSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsFilePath)) return new UserSettings();
                var json = File.ReadAllText(SettingsFilePath);
                return JsonSerializer.Deserialize<UserSettings>(json) ?? new UserSettings();
            }
            catch (Exception exception)
            {
                AppDiagnostics.ReportWarning(
                    nameof(UserSettings),
                    exception,
                    $"Could not read settings from {SettingsFilePath}; falling back to defaults.");
                return new UserSettings();
            }
        }
    }
}
