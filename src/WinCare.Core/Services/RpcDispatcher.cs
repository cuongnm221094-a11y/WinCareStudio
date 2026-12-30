using System.Text.Json;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Central JSON-RPC dispatcher shared identically between:
///   1) WinCare.Desktop WebView2 zero-port IPC (window.chrome.webview.postMessage)
///   2) WinCare.PreviewServer cross-platform HTTP API (/api/rpc)
/// </summary>
public sealed class RpcDispatcher
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AuditLogger Audit { get; }
    public PreferencesStore Preferences { get; }
    public HudTelemetryService HudTelemetry { get; }
    public SystemTelemetryService Telemetry { get; }
    public CleanerService Cleaner { get; }
    public ZaloMigrationService Zalo { get; }
    public DuplicateFinderService Duplicates { get; }
    public StorageAnalyzerService Storage { get; }
    public FolderVaultService Vault { get; }
    public OptimizationService Optimization { get; }
    public StartupUwpService StartupUwp { get; }
    public RescueService Rescue { get; }
    public NetworkService Network { get; }
    public WifiManagerService Wifi { get; }
    public ItProToolsService ItPro { get; }
    public DriverManagerService Drivers { get; }
    public ProgramsUninstallerService Programs { get; }
    public AssistantService Assistant { get; }
    public UpdateVerifierService Updater { get; }

    public RpcDispatcher(string? customDataDirectory = null)
    {
        Audit = new AuditLogger(customDataDirectory != null ? Path.Combine(customDataDirectory, "logs") : null);
        Preferences = new PreferencesStore(customDataDirectory);
        HudTelemetry = new HudTelemetryService();
        Telemetry = new SystemTelemetryService(Preferences, Audit, HudTelemetry);
        Cleaner = new CleanerService(Preferences, Audit);
        Zalo = new ZaloMigrationService(Audit);
        Duplicates = new DuplicateFinderService(Audit);
        Storage = new StorageAnalyzerService();
        Vault = new FolderVaultService(Audit, customDataDirectory != null ? Path.Combine(customDataDirectory, "vault") : null);
        Optimization = new OptimizationService(Audit);
        StartupUwp = new StartupUwpService(Audit, customDataDirectory != null ? Path.Combine(customDataDirectory, "backups") : null);
        Rescue = new RescueService(Audit);
        Network = new NetworkService(Audit);
        Wifi = new WifiManagerService(Audit);
        ItPro = new ItProToolsService(Audit);
        Drivers = new DriverManagerService(Audit);
        Programs = new ProgramsUninstallerService(Audit);
        Assistant = new AssistantService(Telemetry);
        Updater = new UpdateVerifierService(Preferences, Audit);
    }

    public async Task<RpcResponse> DispatchAsync(RpcRequest request, CancellationToken ct = default)
    {
        try
        {
            object? result = request.Method switch
            {
                // Dashboard & Telemetry
                "telemetry.snapshot" => Telemetry.GetSnapshot(GetBool(request.Params, "force")),
                "telemetry.reclaimRam" => Telemetry.ReclaimRam(GetBool(request.Params, "isAuto")),
                "telemetry.setPowerMode" => await Telemetry.SetPowerModeAsync(GetString(request.Params, "mode")),
                "telemetry.setSsdProtection" => await Telemetry.SetSsdWearProtectionAsync(GetBool(request.Params, "enabled")),
                "telemetry.topRam" => Telemetry.GetTopRamProcesses(GetInt(request.Params, "limit", 8), GetInt(request.Params, "minMb", 100)),
                "telemetry.trimProcess" => Telemetry.TrimSingleProcess(GetString(request.Params, "name")),
                "dashboard.quickOptimize" => await ExecuteQuickOptimizeAsync(),
                "hardware.diagnostics" => Telemetry.GetHardwareDiagnostics(),

                // Cleaner, Storage, Duplicates, Zalo
                "cleaner.scan" => Cleaner.ScanAllGroups(),
                "cleaner.clean" => await Cleaner.CleanGroupsAsync(GetStringArray(request.Params, "groupIds")),
                "zalo.status" => Zalo.GetStatus(),
                "zalo.migrate" => await Zalo.MigrateToDriveAsync(GetString(request.Params, "targetDrive")),
                "zalo.restore" => Zalo.RestoreToDriveC(),
                "storage.analyze" => Storage.AnalyzeDirectory(GetString(request.Params, "path"), GetInt(request.Params, "largeMb", 100) * 1024L * 1024L, 4, ct),
                "duplicates.scan" => Duplicates.ScanFolder(GetString(request.Params, "path"), GetInt(request.Params, "minKb", 1) * 1024L, 50_000, ct),
                "duplicates.recycle" => Duplicates.MoveDuplicatesToRecycleBin(GetStringArray(request.Params, "paths")),

                // Folder Vault
                "vault.list" => Vault.ListVaults(),
                "vault.lock" => Vault.LockFolder(
                    GetString(request.Params, "folderPath"),
                    GetString(request.Params, "password"),
                    GetString(request.Params, "hint"),
                    GetBool(request.Params, "stealth")),
                "vault.unlock" => Vault.UnlockFolder(
                    GetString(request.Params, "vaultId"),
                    GetString(request.Params, "secret"),
                    GetBool(request.Params, "useRecoveryKey"),
                    GetString(request.Params, "restorePath")),
                "vault.discover" => Vault.DiscoverExternalVault(GetString(request.Params, "containerPath")),

                // Optimization, Startup, Win32 Programs & UWP
                "tweaks.list" => Optimization.GetAllTweaks(),
                "tweaks.set" => await Optimization.SetTweakAsync(GetString(request.Params, "id"), GetBool(request.Params, "enabled")),
                "tweaks.applyRecommended" => await Optimization.ApplyRecommendedPresetAsync(),
                "startup.list" => StartupUwp.ListStartupItems(GetBool(request.Params, "hideSystem", true)),
                "startup.toggle" => await StartupUwp.ToggleStartupItemAsync(GetString(request.Params, "id"), GetBool(request.Params, "enabled")),
                "startup.backup" => StartupUwp.ExportStartupBackup(),
                "programs.list" => Programs.ListInstalledPrograms(),
                "programs.uninstall" => Programs.LaunchUninstaller(GetString(request.Params, "id")),
                "programs.openFolder" => Programs.OpenInstallFolder(GetString(request.Params, "id")),
                "uwp.list" => StartupUwp.ListUwpApps(),
                "uwp.remove" => await StartupUwp.RemoveUwpPackagesAsync(GetStringArray(request.Params, "packages")),

                // Rescue, Printer, Update, License, BitLocker
                "rescue.state" => Rescue.GetRescueState(),
                "rescue.restartExplorer" => await Rescue.RestartExplorerAndTaskbarAsync(),
                "rescue.rebuildIcons" => await Rescue.RebuildIconAndThumbCacheAsync(),
                "rescue.sfcDism" => await Rescue.RunSfcAndDismAsync(),
                "rescue.printer709" => await Rescue.FixPrinter0x709SafeAsync(GetBool(request.Params, "rollback")),
                "rescue.printer11b" => await Rescue.TogglePrinter0x11bCompatAsync(GetBool(request.Params, "enableCompat")),
                "rescue.clearPrintQueue" => await Rescue.ClearPrintQueueAsync(),
                "rescue.windowsUpdate" => await Rescue.SetWindowsUpdateModeAsync(GetString(request.Params, "mode")),
                "rescue.restorePoint" => await Rescue.CreateRestorePointAsync(GetString(request.Params, "description")),
                "license.report" => Rescue.GetLicenseAndBitLockerReport(),
                "license.activate" => await Rescue.ActivateGenuineWindowsKeyAsync(GetString(request.Params, "productKey")),
                "bitlocker.backup" => await Rescue.ExportBitLockerBackupAsync(GetString(request.Params, "targetFolder")),

                // Network, DNS & Wi-Fi Manager
                "network.adapters" => Network.GetAdapters(),
                "network.presets" => NetworkService.Presets,
                "network.setDns" => await Network.ApplyDnsPresetAsync(GetString(request.Params, "adapter"), GetString(request.Params, "presetId"), GetInt(request.Params, "interfaceIndex", 0)),
                "network.setCustomDns" => await Network.ApplyCustomDnsAsync(
                    GetString(request.Params, "adapter"),
                    GetString(request.Params, "primaryV4"),
                    GetString(request.Params, "secondaryV4"),
                    GetInt(request.Params, "interfaceIndex", 0)),
                "network.flush" => await Network.FlushNetworkStackAsync(),
                "network.ping" => await Network.PingOnceAsync(GetString(request.Params, "host")),
                "wifi.overview" => await Wifi.GetWifiOverviewAsync(ct),
                "wifi.export" => await Wifi.ExportProfilesAsync(GetString(request.Params, "targetFolder"), ct),
                "wifi.delete" => await Wifi.DeleteProfileAsync(GetString(request.Params, "name"), ct),

                // IT Pro Hub & Driver Store Manager
                "itpro.software" => ItPro.GetSoftwareCatalog(),
                "itpro.installApp" => await ItPro.InstallViaWingetAsync(GetString(request.Params, "wingetId"), GetBool(request.Params, "allowOfficialWinget", false)),
                "itpro.installBatch" => await ItPro.InstallBatchViaWingetAsync(GetStringArray(request.Params, "wingetIds")),
                "itpro.searchWinget" => await ItPro.SearchWingetAsync(GetString(request.Params, "query")),
                "itpro.upgradeAll" => await ItPro.UpgradeAllWingetAsync(),
                "itpro.officeXml" => new { xml = ItPro.GenerateOfficeOdtXml(DeserializeOrDefault<OfficeOdtConfigRequest>(request.Params) ?? new("ProPlus2024Volume", "PerpetualVL2024", "64", "en-US", true, true, true, false, false, false, false, false)) },
                "itpro.unattendXml" => new { xml = ItPro.GenerateSafeUnattendXml(DeserializeOrDefault<UnattendConfigRequest>(request.Params) ?? new("WINCARE-PC", "User", "en-US", "SE Asia Standard Time", true, true, true, true, false)) },
                "itpro.oemDriver" => ItPro.GetOemDriverInfo(),
                "itpro.exportDrivers" => await ItPro.ExportDriversDismAsync(GetString(request.Params, "targetFolder")),
                "drivers.list" => await Drivers.ListThirdPartyDriversAsync(ct),
                "drivers.backup" => await Drivers.BackupAllDriversAsync(GetString(request.Params, "targetFolder"), ct),
                "drivers.restore" => await Drivers.RestoreDriversFromFolderAsync(GetString(request.Params, "sourceFolder"), ct),
                "drivers.delete" => await Drivers.DeleteDriversAsync(GetStringArray(request.Params, "publishedNames"), ct),

                // HUD Overlay (MSI Afterburner-style OSD)
                "hud.getSettings" => Preferences.GetHudSettings(),
                "hud.saveSettings" => Preferences.SaveHudSettings(DeserializeOrDefault<HudOverlaySettings>(request.Params) ?? Preferences.GetHudSettings()),
                "hud.toggle" => Preferences.SaveHudSettings(Preferences.GetHudSettings() with { Enabled = !Preferences.GetHudSettings().Enabled }),
                "hud.sample" => HudTelemetry.Sample(),

                // Assistant, Preferences, Updater, Audit
                "assistant.ask" => Assistant.Ask(GetString(request.Params, "question")),
                "prefs.get" => Preferences.GetPreferences(),
                "prefs.save" => Preferences.SavePreferences(DeserializeOrDefault<AppPreferences>(request.Params) ?? Preferences.GetPreferences()),
                "updater.check" => Updater.CheckStatus(),
                "updater.snooze" => Updater.SnoozeUpdates(GetInt(request.Params, "days", 7)),
                "audit.recent" => Audit.GetRecent(GetInt(request.Params, "limit", 60)),

                _ => throw new InvalidOperationException($"Unknown RPC method: {request.Method}")
            };

            return new RpcResponse(request.Id, true, result);
        }
        catch (Exception ex)
        {
            return new RpcResponse(request.Id, false, Error: ex.Message);
        }
    }

    private async Task<OperationResult> ExecuteQuickOptimizeAsync()
    {
        var ramRes = Telemetry.ReclaimRam(isAuto: false);
        var groups = Cleaner.ScanAllGroups().Where(g => g.DefaultSelected && !g.IsRecycleBin).Select(g => g.Id).ToList();
        var cleanRes = await Cleaner.CleanGroupsAsync(groups);
        var dnsRes = await Network.FlushNetworkStackAsync();

        var steps = new List<string>
        {
            ramRes.Message,
            $"Cleaned {cleanRes.DeletedFiles} temporary files ({cleanRes.FreedBytes / (1024.0 * 1024.0):F1} MB freed, Recycle Bin untouched).",
            dnsRes.Message
        };

        Audit.Record("Dashboard", "QuickOptimize1Click", true, string.Join(" | ", steps));
        return new OperationResult(true, "1-Click Safe Full Optimization completed.", new
        {
            ram = ramRes.Data,
            cleanedMb = Math.Round(cleanRes.FreedBytes / (1024.0 * 1024.0), 1),
            deletedFiles = cleanRes.DeletedFiles
        }, cleanRes.Warnings, steps);
    }

    private static string GetString(JsonElement? el, string prop, string fallback = "") =>
        el.HasValue && el.Value.ValueKind == JsonValueKind.Object && el.Value.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? fallback
            : fallback;

    private static bool GetBool(JsonElement? el, string prop, bool fallback = false) =>
        el.HasValue && el.Value.ValueKind == JsonValueKind.Object && el.Value.TryGetProperty(prop, out var v) &&
        (v.ValueKind is JsonValueKind.True or JsonValueKind.False)
            ? v.GetBoolean()
            : fallback;

    private static int GetInt(JsonElement? el, string prop, int fallback = 0) =>
        el.HasValue && el.Value.ValueKind == JsonValueKind.Object && el.Value.TryGetProperty(prop, out var v) && v.TryGetInt32(out var i)
            ? i
            : fallback;

    private static IReadOnlyList<string> GetStringArray(JsonElement? el, string prop)
    {
        if (!el.HasValue || el.Value.ValueKind != JsonValueKind.Object || !el.Value.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var list = new List<string>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String && item.GetString() is string s)
                list.Add(s);
        }
        return list;
    }

    private static T? DeserializeOrDefault<T>(JsonElement? el)
    {
        if (!el.HasValue || el.Value.ValueKind != JsonValueKind.Object) return default;
        return el.Value.Deserialize<T>(JsonOptions);
    }
}
