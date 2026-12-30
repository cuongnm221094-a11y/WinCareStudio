using System.Text.Json.Serialization;

namespace WinCare.Core.Models;

public sealed record OperationResult(
    bool Success,
    string Message,
    object? Data = null,
    IReadOnlyList<string>? Warnings = null,
    IReadOnlyList<string>? Steps = null);

public sealed record AuditEntry(
    string Id,
    DateTimeOffset Timestamp,
    string Category,
    string Action,
    string Severity,
    bool Success,
    string Details);

public sealed record SystemSnapshot(
    int HealthScore,
    string HealthLabel,
    bool IsWindowsHost,
    bool IsAdministrator,
    string HostName,
    string OsVersion,
    string CpuName,
    int CpuCores,
    double CpuUsagePercent,
    double RamUsedGb,
    double RamTotalGb,
    double RamPercent,
    double StandbyRamMb,
    string Motherboard,
    string GpuName,
    double GpuTempC,
    double GpuLoadPercent,
    double GpuVramUsedGb,
    double GpuVramTotalGb,
    BatteryStatus Battery,
    IReadOnlyList<DiskHealthInfo> Disks,
    ProtectionStats Stats,
    DateTimeOffset CapturedAt);

public sealed record BatteryStatus(
    bool Present,
    bool IsCharging,
    int ChargePercent,
    int HealthPercent,
    int WearPercent,
    int DesignCapacityMwh,
    int FullChargeCapacityMwh,
    string ActivePowerMode);

public sealed record DiskHealthInfo(
    string DriveLetter,
    string Model,
    string MediaType,
    string FileSystem,
    double TotalGb,
    double FreeGb,
    int HealthPercent,
    int TempC,
    bool TrimEnabled,
    bool LastAccessDisabled);

public sealed record ProtectionStats(
    int DaysProtected,
    double RamReclaimedGb,
    int AutoRescuesCount,
    double JunkCleanedMb,
    bool AutoRamRescueEnabled,
    int AutoRamThresholdPercent,
    bool SsdWearProtectionEnabled);

public sealed record CleanGroupInfo(
    string Id,
    string NameVi,
    string NameEn,
    string DescriptionVi,
    string DescriptionEn,
    string Category,
    bool DefaultSelected,
    bool IsRecycleBin,
    bool AppCurrentlyRunning,
    string RunningProcessName,
    long SizeBytes,
    int FileCount,
    IReadOnlyList<string> Paths);

public sealed record CleanExecutionSummary(
    long FreedBytes,
    int DeletedFiles,
    int SkippedLockedFiles,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> GroupLogs);

public sealed record ZaloPathEntry(
    string Key,
    string LabelVi,
    string LabelEn,
    string SourcePath,
    string? LinkedTargetPath,
    bool Exists,
    bool IsJunction,
    long SizeBytes);

public sealed record ZaloStatusReport(
    bool ZaloInstalled,
    bool ZaloRunning,
    bool IsMigrated,
    long TotalSizeBytes,
    IReadOnlyList<ZaloPathEntry> Entries,
    IReadOnlyList<DriveTargetInfo> AvailableTargetDrives);

public sealed record DriveTargetInfo(
    string RootPath,
    string VolumeLabel,
    string FileSystem,
    bool IsNtfs,
    long FreeBytes,
    long TotalBytes);

public sealed record DuplicateFileItem(
    string Path,
    long SizeBytes,
    DateTimeOffset LastModified,
    bool IsOriginal);

public sealed record DuplicateGroup(
    string Sha256,
    long FileSizeBytes,
    long ReclaimableBytes,
    IReadOnlyList<DuplicateFileItem> Files);

public sealed record DuplicateScanResult(
    string ScannedRoot,
    int TotalFilesScanned,
    int CandidateGroups,
    int DuplicateGroupsCount,
    long TotalReclaimableBytes,
    long ElapsedMs,
    IReadOnlyList<DuplicateGroup> Groups);

public sealed record TreemapRect(
    string Name,
    string FullPath,
    string Category,
    long SizeBytes,
    bool IsDirectory,
    double X,
    double Y,
    double Width,
    double Height,
    double PercentOfParent);

public sealed record StorageAnalysisResult(
    string RootPath,
    long TotalSizeBytes,
    int TotalFiles,
    int TotalFolders,
    long ElapsedMs,
    IReadOnlyList<TreemapRect> TreemapItems,
    IReadOnlyList<LargeFileItem> LargeFiles,
    IReadOnlyList<CategoryBreakdown> Categories);

public sealed record LargeFileItem(
    string Name,
    string FullPath,
    long SizeBytes,
    string Extension,
    DateTimeOffset Modified);

public sealed record CategoryBreakdown(
    string Category,
    long SizeBytes,
    double Percent);

public sealed record RamProcessInfo(
    int Pid,
    string Name,
    string DisplayName,
    double WorkingSetMb,
    int ProcessCount,
    bool IsSystemCritical);

public sealed record VaultItemInfo(
    string VaultId,
    string FolderName,
    string OriginalPath,
    string VaultContainerPath,
    bool IsLocked,
    bool StealthMode,
    string? PasswordHint,
    int FileCount,
    long TotalBytes,
    DateTimeOffset LockedAt);

public sealed record VaultLockResponse(
    bool Success,
    string Message,
    VaultItemInfo? Vault,
    string? RecoveryKey);

public sealed record TweakItem(
    string Id,
    string Category,
    string NameVi,
    string NameEn,
    string DescriptionVi,
    string DescriptionEn,
    string RiskLevel,
    bool Enabled,
    bool RequiresAdmin,
    bool RequiresRestart);

public sealed record StartupEntry(
    string Id,
    string Name,
    string Command,
    string Source,
    string Location,
    bool Enabled,
    bool IsSystemCritical,
    string ImpactEstimate);

public sealed record UwpAppEntry(
    string PackageName,
    string DisplayName,
    string Publisher,
    string Category,
    string PresetTag,
    bool IsInstalled,
    bool IsProtectedCore,
    string DescriptionVi,
    string DescriptionEn);

public sealed record NetworkAdapterInfo(
    string Name,
    string Description,
    string Status,
    string IpV4,
    string Gateway,
    string MacAddress,
    long SpeedMbps,
    IReadOnlyList<string> DnsServers,
    int InterfaceIndex = 0,
    bool HasInternetGateway = false,
    bool IsVirtual = false);

public sealed record DnsPreset(
    string Id,
    string Name,
    string PrimaryV4,
    string SecondaryV4,
    string PrimaryV6,
    string SecondaryV6,
    string Tag);

public sealed record PingResult(
    string Host,
    bool Success,
    long RoundtripMs,
    int Ttl,
    string Status,
    DateTimeOffset Timestamp);

public sealed record SoftwarePackage(
    string Id,
    string WingetId,
    string Name,
    string Category,
    string DescriptionVi,
    string DescriptionEn,
    bool IsRuntime,
    bool IsInstalled,
    string OfficialUrl);

public sealed record WingetSearchResult(
    string Name,
    string WingetId,
    string Version,
    string Source);

public sealed record LicenseBitLockerReport(
    string OsEdition,
    string OsBuild,
    string ActivationStatus,
    string LicenseChannel,
    string PartialProductKey,
    string OemKeyStatus,
    bool UnauthorizedHooksDetected,
    IReadOnlyList<string> DetectedHooks,
    IReadOnlyList<BitLockerVolumeSummary> BitLockerVolumes);

public sealed record BitLockerVolumeSummary(
    string MountPoint,
    string ProtectionStatus,
    string EncryptionMethod,
    bool HasRecoveryPassword,
    string MaskedKeyId);

public sealed record OemDriverInfo(
    string Manufacturer,
    string Model,
    string BaseBoard,
    string SerialNumber,
    string ChassisType,
    string OfficialSupportUrl);

public sealed record OfficeOdtConfigRequest(
    string Edition,
    string Channel,
    string Architecture,
    string Language,
    bool IncludeWord,
    bool IncludeExcel,
    bool IncludePowerPoint,
    bool IncludeOutlook,
    bool IncludeOneNote,
    bool IncludeAccess,
    bool IncludeVisio,
    bool IncludeProject);

public sealed record UnattendConfigRequest(
    string ComputerName,
    string UserName,
    string Locale,
    string TimeZone,
    bool BypassWindows11Requirements,
    bool BypassNroLocalAccount,
    bool DisableTelemetryOobe,
    bool SkipPrivacyQuestions,
    bool EnableCompactOs);

public sealed record UpdateManifest(
    string Version,
    string PublishedAt,
    string ReleaseNotesVi,
    string ReleaseNotesEn,
    string DownloadUrl,
    string ExpectedSha256,
    long SizeBytes);

public sealed record UpdateCheckResult(
    string CurrentVersion,
    bool UpdateAvailable,
    bool Snoozed,
    DateTimeOffset? SnoozedUntil,
    UpdateManifest? Latest);

public sealed record AssistantReply(
    string AnswerVi,
    string AnswerEn,
    IReadOnlyList<AssistantQuickAction> Actions);

public sealed record AssistantQuickAction(
    string ActionId,
    string LabelVi,
    string LabelEn);

public sealed record HudOverlaySettings(
    bool Enabled = false,
    string Position = "top-left",
    string Style = "afterburner",
    int BackgroundOpacity = 62,
    double Scale = 1.0,
    bool ClickThrough = true,
    bool ShowCpu = true,
    bool ShowGpu = true,
    bool ShowRam = true,
    bool ShowFps = true,
    bool ShowFrametimeGraph = true,
    int RefreshIntervalMs = 500,
    int CustomX = 16,
    int CustomY = 16);

public sealed record HudTelemetrySample(
    double CpuUsagePercent,
    double? CpuTempC,
    double GpuUsagePercent,
    double? GpuTempC,
    double GpuVramUsedGb,
    double GpuVramTotalGb,
    int? GpuClockMhz,
    string GpuSource,
    double RamUsedGb,
    double RamTotalGb,
    double RamPercent,
    double Fps,
    double OnePercentLowFps,
    double FrametimeMs,
    int DisplayRefreshHz,
    string FpsSource,
    string ActiveProcessName,
    IReadOnlyList<double> FrametimeHistoryMs,
    DateTimeOffset CapturedAt);

public sealed record AppPreferences(
    string Theme,
    string Language,
    bool MinimizeToTray,
    bool StartWithWindows,
    bool AutoRamRescue,
    int AutoRamThresholdPercent,
    bool SsdWearProtection,
    DateTimeOffset? UpdateSnoozedUntil,
    HudOverlaySettings? Hud = null);

public sealed record DriverPackageInfo(
    string PublishedName,
    string OriginalName,
    string ClassName,
    string CategoryId,
    string CategoryNameVi,
    string CategoryNameEn,
    string ProviderName,
    string Version,
    string Date,
    long SizeBytes,
    bool IsSuperseded);

public sealed record WifiInterfaceInfo(
    bool Connected,
    string Ssid,
    string Bssid,
    string RadioType,
    string Authentication,
    string Cipher,
    int Channel,
    int SignalPercent,
    double ReceiveRateMbps,
    double TransmitRateMbps,
    string AdapterName);

public sealed record WifiProfileInfo(
    string Name,
    string Authentication,
    string Cipher,
    string ConnectionMode,
    bool HasPassword,
    string? Password,
    bool IsCurrentlyConnected);

public sealed record WifiOverviewReport(
    WifiInterfaceInfo ActiveInterface,
    IReadOnlyList<WifiProfileInfo> Profiles);

public sealed record InstalledProgramInfo(
    string Id,
    string Name,
    string Publisher,
    string Version,
    string InstallDate,
    long EstimatedSizeKb,
    string InstallLocation,
    string UninstallCommand,
    string RegistrySource,
    bool IsMsi);

public sealed record RamModuleSlotInfo(
    string BankLabel,
    string DeviceLocator,
    string Manufacturer,
    string PartNumber,
    double CapacityGb,
    int SpeedMhz,
    string MemoryType);

public sealed record HardwareDiagnosticsReport(
    string CpuName,
    int CpuCores,
    string Motherboard,
    string BiosVersion,
    string GpuName,
    double TotalRamGb,
    IReadOnlyList<RamModuleSlotInfo> RamSlots,
    IReadOnlyList<DiskHealthInfo> Disks);

public sealed record RpcRequest(
    string Id,
    string Method,
    [property: JsonPropertyName("params")] System.Text.Json.JsonElement? Params);

public sealed record RpcResponse(
    string Id,
    bool Ok,
    object? Result = null,
    string? Error = null);
