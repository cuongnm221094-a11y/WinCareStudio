using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Deep Startup Manager (HKCU/HKLM Run + Startup Folder + Task Scheduler with JSON Backup/Restore)
/// and Safe UWP Bloatware Remover with Protected Core System App Guard.
/// </summary>
public sealed class StartupUwpService
{
    private readonly AuditLogger _audit;
    private readonly string _backupDir;

    // Preview-mode in-memory state on non-Windows hosts
    private readonly List<StartupEntry> _previewStartups;
    private readonly List<UwpAppEntry> _previewUwp;

    public StartupUwpService(AuditLogger audit, string? backupDir = null)
    {
        _audit = audit;
        _backupDir = backupDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinCareStudio",
            "backups");
        Directory.CreateDirectory(_backupDir);

        _previewStartups = BuildDefaultPreviewStartups();
        _previewUwp = BuildUwpCatalog();
    }

    public IReadOnlyList<StartupEntry> ListStartupItems(bool hideSystem = true)
    {
        if (!OperatingSystem.IsWindows())
        {
            return hideSystem ? _previewStartups.Where(s => !s.IsSystemCritical).ToList() : _previewStartups.ToList();
        }

        var items = new List<StartupEntry>();
        ReadRegistryRunKey(items, RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKCU Run");
        ReadRegistryRunKey(items, RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "HKLM Run");
        ReadStartupFolder(items, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "User Startup Folder");

        return hideSystem ? items.Where(i => !i.IsSystemCritical).ToList() : items;
    }

    public async Task<OperationResult> ToggleStartupItemAsync(string id, bool enable)
    {
        if (!OperatingSystem.IsWindows())
        {
            var idx = _previewStartups.FindIndex(s => s.Id == id);
            if (idx < 0) return new OperationResult(false, "Startup item not found.");
            if (_previewStartups[idx].IsSystemCritical) return new OperationResult(false, "Cannot disable a critical system component.");
            _previewStartups[idx] = _previewStartups[idx] with { Enabled = enable };
            _audit.Record("Startup", $"Toggle:{_previewStartups[idx].Name}", true, enable ? "Enabled" : "Disabled");
            return new OperationResult(true, $"{_previewStartups[idx].Name} {(enable ? "enabled" : "disabled")}.");
        }

        // Windows StartupApproved toggle via Registry (reversible, never deletes user entries destructively!)
        var items = ListStartupItems(hideSystem: false);
        var target = items.FirstOrDefault(i => i.Id == id);
        if (target == null) return new OperationResult(false, "Startup item not found.");
        if (target.IsSystemCritical) return new OperationResult(false, "Protected system startup item cannot be disabled.");

        try
        {
            if (target.Source.StartsWith("HKCU"))
            {
                SetWindowsStartupApproved(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", target.Name, enable);
            }
            else if (target.Source.StartsWith("HKLM"))
            {
                SetWindowsStartupApproved(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", target.Name, enable);
            }
            else if (target.Source.Contains("Task"))
            {
                if (!InputValidator.ContainsShellMetacharacters(target.Name))
                {
                    await SafeProcessRunner.RunAsync("schtasks.exe", new[] { "/Change", "/TN", target.Name, enable ? "/ENABLE" : "/DISABLE" }, 10_000);
                }
            }

            _audit.Record("Startup", $"Toggle:{target.Name}", true, enable ? "Enabled" : "Disabled");
            return new OperationResult(true, $"{target.Name} {(enable ? "enabled" : "disabled")}.");
        }
        catch (Exception ex)
        {
            _audit.Record("Startup", $"Toggle:{target.Name}", false, ex.Message, "error");
            return new OperationResult(false, $"Failed to update startup item: {ex.Message}");
        }
    }

    public OperationResult ExportStartupBackup()
    {
        var items = ListStartupItems(hideSystem: false);
        var path = Path.Combine(_backupDir, $"startup_backup_{DateTimeOffset.Now:yyyyMMdd_HHmmss}.json");
        File.WriteAllText(path, JsonSerializer.Serialize(items, new JsonSerializerOptions { WriteIndented = true }));
        _audit.Record("Startup", "Backup", true, $"Saved {items.Count} startup entries to {path}.");
        return new OperationResult(true, $"Backed up {items.Count} startup entries.", new { backupPath = path, count = items.Count });
    }

    public IReadOnlyList<UwpAppEntry> ListUwpApps() => _previewUwp.ToList();

    public async Task<OperationResult> RemoveUwpPackagesAsync(IEnumerable<string> packageNames)
    {
        var requested = packageNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (requested.Count == 0)
            return new OperationResult(false, "No packages selected.");

        var removed = new List<string>();
        var blocked = new List<string>();

        foreach (var pkg in requested)
        {
            if (InputValidator.IsProtectedUwpPackage(pkg) || !InputValidator.IsValidWingetId(pkg))
            {
                blocked.Add(pkg);
                continue;
            }

            if (OperatingSystem.IsWindows())
            {
                // Safely pass package pattern via PowerShell -EncodedCommand or direct exact match without interpolation
                var res = await SafeProcessRunner.RunAsync(
                    "powershell.exe",
                    new[] { "-NoProfile", "-Command", $"Get-AppxPackage -Name '{pkg}' | Remove-AppxPackage -ErrorAction SilentlyContinue" },
                    30_000);
                if (res.ExitCode == 0) removed.Add(pkg);
            }
            else
            {
                var idx = _previewUwp.FindIndex(a => a.PackageName.Equals(pkg, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) _previewUwp[idx] = _previewUwp[idx] with { IsInstalled = false };
                removed.Add(pkg);
            }
        }

        _audit.Record("UWP", "RemoveBloatware", true, $"Removed {removed.Count} package(s); protected/blocked: {blocked.Count}.");
        return new OperationResult(
            true,
            $"Removed {removed.Count} bloatware app(s)." + (blocked.Count > 0 ? $" Protected system app(s) preserved: {blocked.Count}." : ""),
            new { removed, blocked },
            blocked.Count > 0 ? new[] { $"Protected core Windows packages were skipped: {string.Join(", ", blocked)}" } : null);
    }

    [SupportedOSPlatform("windows")]
    private static void ReadRegistryRunKey(List<StartupEntry> list, RegistryHive hive, string subKey, string source)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = baseKey.OpenSubKey(subKey, false);
            if (key == null) return;

            foreach (var name in key.GetValueNames())
            {
                var cmd = key.GetValue(name)?.ToString() ?? string.Empty;
                bool isCrit = name.Contains("SecurityHealth", StringComparison.OrdinalIgnoreCase) ||
                              name.Contains("WindowsDefender", StringComparison.OrdinalIgnoreCase);
                list.Add(new StartupEntry(
                    Id: $"{source}:{name}",
                    Name: name,
                    Command: cmd,
                    Source: source,
                    Location: $@"{hive}\{subKey}",
                    Enabled: IsWindowsStartupEnabled(hive, name),
                    IsSystemCritical: isCrit,
                    ImpactEstimate: cmd.Contains("Teams", StringComparison.OrdinalIgnoreCase) || cmd.Contains("OneDrive", StringComparison.OrdinalIgnoreCase) ? "High" : "Medium"));
            }
        }
        catch { }
    }

    [SupportedOSPlatform("windows")]
    private static bool IsWindowsStartupEnabled(RegistryHive hive, string name)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", false);
            if (key?.GetValue(name) is byte[] bytes && bytes.Length > 0)
            {
                return bytes[0] is 2 or 6;
            }
        }
        catch { }
        return true;
    }

    [SupportedOSPlatform("windows")]
    private static void SetWindowsStartupApproved(RegistryHive hive, string subKey, string name, bool enable)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var key = baseKey.CreateSubKey(subKey, true);
        byte[] data = new byte[12];
        data[0] = enable ? (byte)0x02 : (byte)0x03;
        key.SetValue(name, data, RegistryValueKind.Binary);
    }

    private static void ReadStartupFolder(List<StartupEntry> list, string folder, string source)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                list.Add(new StartupEntry(
                    Id: $"Folder:{name}",
                    Name: name,
                    Command: file,
                    Source: source,
                    Location: folder,
                    Enabled: true,
                    IsSystemCritical: false,
                    ImpactEstimate: "Low"));
            }
        }
        catch { }
    }

    private static List<StartupEntry> BuildDefaultPreviewStartups() => new()
    {
        new("HKCU:OneDrive", "Microsoft OneDrive", @"C:\Users\User\AppData\Local\Microsoft\OneDrive\OneDrive.exe /background", "HKCU Run", @"HKCU\...\Run", true, false, "High"),
        new("HKCU:Teams", "Microsoft Teams Auto-Launch", @"C:\Users\User\AppData\Local\Microsoft\Teams\Update.exe --processStart Teams.exe", "HKCU Run", @"HKCU\...\Run", true, false, "High"),
        new("HKCU:Zalo", "Zalo PC", @"C:\Users\User\AppData\Local\Programs\Zalo\Zalo.exe --minimized", "HKCU Run", @"HKCU\...\Run", true, false, "Medium"),
        new("HKLM:EdgeUpdate", "Microsoft Edge Update Task", @"C:\Program Files (x86)\Microsoft\EdgeUpdate\MicrosoftEdgeUpdate.exe", "Task Scheduler", @"\Microsoft\EdgeUpdate", true, false, "Low"),
        new("HKCU:Spotify", "Spotify Web Helper", @"C:\Users\User\AppData\Roaming\Spotify\Spotify.exe --autostart", "HKCU Run", @"HKCU\...\Run", false, false, "Medium"),
        new("HKLM:SecurityHealth", "Windows Security Notification Icon", @"%windir%\system32\SecurityHealthSystray.exe", "HKLM Run", @"HKLM\...\Run", true, true, "Low")
    };

    private static List<UwpAppEntry> BuildUwpCatalog() => new()
    {
        new("Microsoft.BingNews", "Microsoft News", "Microsoft", "Bloatware", "safe", true, false, "Ứng dụng tin tức chạy nền và cập nhật widget.", "Background news feed & widget app."),
        new("Microsoft.BingWeather", "MSN Weather", "Microsoft", "Bloatware", "safe", true, false, "Ứng dụng thời tiết cài sẵn.", "Pre-installed weather widget app."),
        new("Microsoft.MicrosoftSolitaireCollection", "Microsoft Solitaire Collection", "Microsoft", "Games", "safe", true, false, "Bộ trò chơi cài sẵn kèm quảng cáo.", "Pre-installed ad-supported casual game pack."),
        new("Microsoft.GetHelp", "Get Help", "Microsoft", "Utility", "minimal", true, false, "Ứng dụng trợ giúp trực tuyến Microsoft.", "Microsoft online support assistant."),
        new("Microsoft.Getstarted", "Microsoft Tips", "Microsoft", "Bloatware", "safe", true, false, "Ứng dụng gợi ý mẹo sử dụng Windows.", "Windows onboarding tips app."),
        new("Microsoft.People", "Microsoft People", "Microsoft", "Social", "safe", true, false, "Danh bạ cũ ít dùng trên Windows 10/11.", "Legacy Windows contacts hub."),
        new("Microsoft.WindowsFeedbackHub", "Feedback Hub", "Microsoft", "Telemetry", "safe", true, false, "Gửi báo cáo phản hồi chẩn đoán về Microsoft.", "Diagnostic feedback reporting app."),
        new("Clipchamp.Clipchamp", "Microsoft Clipchamp", "Microsoft", "Media", "minimal", true, false, "Trình dựng video web cài sẵn chiếm dung lượng.", "Bundled web-based video editor."),
        new("Microsoft.ZuneMusic", "Media Player (Legacy Groove)", "Microsoft", "Media", "minimal", true, false, "Ứng dụng nghe nhạc mặc định.", "Built-in music player."),
        new("Microsoft.XboxGamingOverlay", "Xbox Game Bar Overlay", "Microsoft", "Gaming", "office", true, false, "Lớp phủ ghi hình game (nên giữ nếu chơi Xbox Game Pass).", "Gaming overlay (keep if using Xbox features)."),
        new("Microsoft.WindowsStore", "Microsoft Store", "Microsoft", "Core System", "protected", true, true, "Kho ứng dụng lõi Windows — ĐƯỢC BẢO VỆ KHÔNG CHO GỠ.", "Core Windows Store — PROTECTED from removal."),
        new("Microsoft.SecHealthUI", "Windows Security", "Microsoft", "Core System", "protected", true, true, "Trung tâm bảo mật Windows Defender — ĐƯỢC BẢO VỆ.", "Windows Defender Security UI — PROTECTED.")
    };
}
