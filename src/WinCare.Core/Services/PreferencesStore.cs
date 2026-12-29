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

        var loaded = LoadJson(_configPath, new AppPreferences(
            Theme: "obsidian-slate",
            Language: "vi",
            MinimizeToTray: true,
            StartWithWindows: false,
            AutoRamRescue: true,
            AutoRamThresholdPercent: 85,
            SsdWearProtection: true,
            UpdateSnoozedUntil: null,
            Hud: new HudOverlaySettings()));
        _prefs = loaded with { Hud = NormalizeHud(loaded.Hud) };

        _stats = LoadJson(_statsPath, new StatsState());
    }

    public AppPreferences GetPreferences()
    {
        lock (_lock) return _prefs;
    }

    public HudOverlaySettings GetHudSettings()
    {
        lock (_lock) return _prefs.Hud ?? new HudOverlaySettings();
    }

    public HudOverlaySettings SaveHudSettings(HudOverlaySettings hud)
    {
        var clean = NormalizeHud(hud);
        lock (_lock)
        {
            _prefs = _prefs with { Hud = clean };
            SaveJson(_configPath, _prefs);
        }
        return clean;
    }

    public AppPreferences SavePreferences(AppPreferences prefs)
    {
        lock (_lock)
        {
            var clamped = prefs with
            {
                AutoRamThresholdPercent = Math.Clamp(prefs.AutoRamThresholdPercent, 65, 95),
                Language = prefs.Language is "en" or "vi" ? prefs.Language : "vi",
                Hud = NormalizeHud(prefs.Hud ?? _prefs.Hud)
            };
            _prefs = clamped;
            SaveJson(_configPath, _prefs);
            return clamped;
        }
    }

    public static HudOverlaySettings NormalizeHud(HudOverlaySettings? hud)
    {
        var h = hud ?? new HudOverlaySettings();
        var pos = h.Position is "top-left" or "top-right" or "bottom-left" or "bottom-right" or "custom"
            ? h.Position
            : "top-left";
        var style = h.Style is "afterburner" or "glass" or "compact"
            ? h.Style
            : "afterburner";
        return h with
        {
            Position = pos,
            Style = style,
            BackgroundOpacity = Math.Clamp(h.BackgroundOpacity, 0, 95),
            Scale = Math.Round(Math.Clamp(h.Scale, 0.85, 1.35), 2),
            RefreshIntervalMs = Math.Clamp(h.RefreshIntervalMs, 250, 2000),
            CustomX = Math.Clamp(h.CustomX, 0, 7680),
            CustomY = Math.Clamp(h.CustomY, 0, 4320)
        };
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
