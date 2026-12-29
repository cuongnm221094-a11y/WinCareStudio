using System.Text.Json;
using WinCare.Core.Models;

namespace WinCare.Core.Services;

public sealed class PreferencesStore
{
    private readonly string _configPath;
    private readonly string _statsPath;
    private readonly object _lock = new();

    private AppPreferences _prefs;
    private StatsState _stats;

    private sealed class StatsState
    {
        public DateTimeOffset FirstRunUtc { get; set; } = DateTimeOffset.UtcNow;
        public double RamReclaimedGb { get; set; }
        public int AutoRescuesCount { get; set; }
        public double JunkCleanedMb { get; set; }
    }

    public PreferencesStore(string? baseDirectory = null)
    {
        var dir = baseDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinCareStudio");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "config.json");
        _statsPath = Path.Combine(dir, "stats.json");

        _prefs = LoadJson(_configPath, new AppPreferences(
            Theme: "obsidian-slate",
            Language: "vi",
            MinimizeToTray: true,
            StartWithWindows: false,
            AutoRamRescue: true,
            AutoRamThresholdPercent: 85,
            SsdWearProtection: true,
            UpdateSnoozedUntil: null));

        _stats = LoadJson(_statsPath, new StatsState());
    }

    public AppPreferences GetPreferences()
    {
        lock (_lock) return _prefs;
    }

    public AppPreferences SavePreferences(AppPreferences prefs)
    {
        var clamped = prefs with
        {
            AutoRamThresholdPercent = Math.Clamp(prefs.AutoRamThresholdPercent, 65, 95),
            Language = prefs.Language is "en" or "vi" ? prefs.Language : "vi"
        };
        lock (_lock)
        {
            _prefs = clamped;
            SaveJson(_configPath, _prefs);
        }
        return clamped;
    }

    public ProtectionStats GetStats()
    {
        lock (_lock)
        {
            var days = Math.Max(1, (int)Math.Ceiling((DateTimeOffset.UtcNow - _stats.FirstRunUtc).TotalDays));
            return new ProtectionStats(
                DaysProtected: days,
                RamReclaimedGb: Math.Round(_stats.RamReclaimedGb, 2),
                AutoRescuesCount: _stats.AutoRescuesCount,
                JunkCleanedMb: Math.Round(_stats.JunkCleanedMb, 1),
                AutoRamRescueEnabled: _prefs.AutoRamRescue,
                AutoRamThresholdPercent: _prefs.AutoRamThresholdPercent,
                SsdWearProtectionEnabled: _prefs.SsdWearProtection);
        }
    }

    public void AddRamReclaimed(double mb, bool isAuto)
    {
        lock (_lock)
        {
            _stats.RamReclaimedGb += Math.Max(0, mb) / 1024.0;
            if (isAuto) _stats.AutoRescuesCount++;
            SaveJson(_statsPath, _stats);
        }
    }

    public void AddJunkCleaned(double mb)
    {
        lock (_lock)
        {
            _stats.JunkCleanedMb += Math.Max(0, mb);
            SaveJson(_statsPath, _stats);
        }
    }

    private static T LoadJson<T>(string path, T fallback)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<T>(File.ReadAllText(path));
                if (loaded != null) return loaded;
            }
        }
        catch { }
        return fallback;
    }

    private static void SaveJson<T>(string path, T value)
    {
        try
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, path, overwrite: true);
        }
        catch { }
    }
}
