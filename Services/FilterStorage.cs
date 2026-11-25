using System.IO;
using System.Text.Json;
using DD_LogViewer.Models;

namespace DD_LogViewer.Services;

public sealed class AppSettings
{
    public List<FilterRule> CustomFilters { get; set; } = new();
    public int DefaultContextRadius { get; set; } = 0;
    public string Language { get; set; } = "en";
    public string WrapMode { get; set; } = "Off"; // Off | FitWindow | ByChars
    public int WrapCharLimit { get; set; } = 120;
    public string? LastOpenedFile { get; set; }
    public string? ArmaRptDirectory { get; set; }
}

public static class FilterStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DD_LogViewer");

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public static string DefaultArmaRptDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Arma 3");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings is not null)
                {
                    foreach (var f in settings.CustomFilters)
                        f.Group = FilterGroup.Custom;
                    return settings;
                }
            }
        }
        catch
        {
            // Fall back to defaults on corrupt settings file
        }

        return new AppSettings
        {
            ArmaRptDirectory = DefaultArmaRptDirectory
        };
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Ignore write errors on shutdown
        }
    }

    public static List<FileInfo> GetRecentRptFiles(string? directory = null, int maxCount = 25)
    {
        var dir = string.IsNullOrWhiteSpace(directory) ? DefaultArmaRptDirectory : directory;
        if (!Directory.Exists(dir))
            return new List<FileInfo>();

        try
        {
            return new DirectoryInfo(dir)
                .EnumerateFiles("*.rpt", SearchOption.TopDirectoryOnly)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(maxCount)
                .ToList();
        }
        catch
        {
            return new List<FileInfo>();
        }
    }
}
