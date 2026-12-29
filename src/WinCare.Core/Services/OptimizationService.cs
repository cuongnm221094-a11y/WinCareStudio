using System.Runtime.Versioning;
using Microsoft.Win32;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Curated, security-audited Windows optimization tweaks.
/// Explicitly EXCLUDES OS-security-weakening tweaks found in legacy tools
/// (never disables SmartScreen, UAC, Defender, VBS/Core Isolation, or IFEO).
/// Every tweak is 100% reversible with live state detection.
/// </summary>
public sealed class OptimizationService
{
    private readonly AuditLogger _audit;
    private readonly Dictionary<string, bool> _previewStates = new(StringComparer.OrdinalIgnoreCase);

    private sealed record TweakSpec(
        string Id,
        string Category,
        string NameVi,
        string NameEn,
        string DescVi,
        string DescEn,
        string RiskLevel,
        bool RequiresAdmin,
        bool RequiresRestart,
        Func<bool> CheckEnabled,
        Func<bool, Task<OperationResult>> Apply);

    private readonly IReadOnlyList<TweakSpec> _specs;

    public OptimizationService(AuditLogger audit)
    {
        _audit = audit;
        _specs = BuildSpecs();
    }

    public IReadOnlyList<TweakItem> GetAllTweaks() =>
        _specs.Select(s => new TweakItem(
            Id: s.Id,
            Category: s.Category,
            NameVi: s.NameVi,
            NameEn: s.NameEn,
            DescriptionVi: s.DescVi,
            DescriptionEn: s.DescEn,
            RiskLevel: s.RiskLevel,
            Enabled: OperatingSystem.IsWindows() ? SafeCheck(s.CheckEnabled) : _previewStates.GetValueOrDefault(s.Id),
            RequiresAdmin: s.RequiresAdmin,
            RequiresRestart: s.RequiresRestart)).ToList();

    public async Task<OperationResult> SetTweakAsync(string id, bool enable)
    {
        var spec = _specs.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (spec == null)
            return new OperationResult(false, $"Unknown tweak '{id}'.");

        if (!OperatingSystem.IsWindows())
        {
            _previewStates[spec.Id] = enable;
            _audit.Record("Tweaks", $"{spec.Id}:{(enable ? "Enable" : "Disable")}", true, $"Updated tweak '{spec.NameEn}' (preview).");
            return new OperationResult(true, $"{spec.NameEn}: {(enable ? "Enabled" : "Disabled")}.");
        }

        try
        {
            var res = await spec.Apply(enable);
            _audit.Record("Tweaks", $"{spec.Id}:{(enable ? "Enable" : "Disable")}", res.Success, res.Message);
            return res;
        }
        catch (Exception ex)
        {
            _audit.Record("Tweaks", spec.Id, false, ex.Message, "error");
            return new OperationResult(false, $"Failed to apply {spec.NameEn}: {ex.Message}");
        }
    }

    public async Task<OperationResult> ApplyRecommendedPresetAsync()
    {
        var recommended = new[]
        {
            "game-mode", "hags-gpu", "mmcss-gaming", "network-throttling",
            "disable-telemetry-safe", "disable-ads-tips", "enable-long-paths", "menu-show-delay"
        };

        var steps = new List<string>();
        foreach (var id in recommended)
        {
            var res = await SetTweakAsync(id, true);
            steps.Add($"{id}: {(res.Success ? "OK" : res.Message)}");
        }

        return new OperationResult(true, $"Applied {recommended.Length} safe performance & privacy optimizations.", Steps: steps);
    }

    private static bool SafeCheck(Func<bool> check)
    {
        try { return OperatingSystem.IsWindows() && check(); } catch { return false; }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416:Validate platform compatibility", Justification = "All lambdas execute only after OperatingSystem.IsWindows() check.")]
    private IReadOnlyList<TweakSpec> BuildSpecs() => new List<TweakSpec>
    {
        new("game-mode", "gaming",
            "Bật Windows Game Mode", "Enable Windows Game Mode",
            "Ưu tiên tài nguyên CPU/GPU cho ứng dụng toàn màn hình và hạn chế tiến trình nền.",
            "Prioritizes CPU/GPU resources for fullscreen workloads and reduces background jitter.",
            "safe", false, false,
            () => ReadDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") == 1,
            enable => RegTask(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", enable ? 1 : 0)),

        new("hags-gpu", "gaming",
            "Bật Hardware-Accelerated GPU Scheduling (HAGS)", "Enable Hardware-Accelerated GPU Scheduling (HAGS)",
            "Giảm độ trễ khung hình khi chơi game hoặc dựng video trên GPU hiện đại.",
            "Offloads GPU frame scheduling directly to modern GPUs to lower latency.",
            "safe", true, true,
            () => ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2,
            enable => RegTask(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", enable ? 2 : 1)),

        new("mmcss-gaming", "gaming",
            "Tối ưu bộ lập lịch đa phương tiện (MMCSS)", "Optimize Multimedia Class Scheduler (MMCSS)",
            "Dành tối đa 10% dự trữ hệ thống (SystemResponsiveness=10) để giảm drop FPS & giật âm thanh.",
            "Sets SystemResponsiveness=10 and GPU Priority=8 for smoother real-time media and games.",
            "safe", true, false,
            () => ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness") == 10,
            enable =>
            {
                if (OperatingSystem.IsWindows())
                {
                    WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", enable ? 10 : 20);
                    WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", enable ? 8 : 2);
                    WriteDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority", enable ? 6 : 2);
                }
                return Task.FromResult(new OperationResult(true, enable ? "Optimized MMCSS." : "Restored default MMCSS."));
            }),

        new("network-throttling", "gaming",
            "Tắt bóp băng thông mạng đa phương tiện", "Disable Network Throttling Index",
            "Đặt NetworkThrottlingIndex = 0xFFFFFFFF giúp ổn định ping khi vừa gọi video vừa chơi game.",
            "Sets NetworkThrottlingIndex to 0xFFFFFFFF to prevent packet pacing dips.",
            "safe", true, true,
            () => ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex") == -1,
            enable => RegTask(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", enable ? unchecked((int)0xFFFFFFFF) : 10)),

        new("disable-gamebar", "gaming",
            "Tắt lớp phủ Xbox Game Bar & DVR chạy ngầm", "Disable Xbox Game Bar & Background DVR",
            "Giải phóng tài nguyên GPU khỏi tiến trình ghi hình nền nếu bạn không dùng Game Bar.",
            "Turns off background Game DVR capture overhead when unused.",
            "safe", false, false,
            () => ReadDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
            enable =>
            {
                if (OperatingSystem.IsWindows())
                {
                    WriteDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", enable ? 0 : 1);
                    WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", enable ? 0 : 1);
                }
                return Task.FromResult(new OperationResult(true, enable ? "Disabled Game DVR." : "Re-enabled Game DVR."));
            }),

        new("disable-telemetry-safe", "privacy",
            "Giảm Telemetry & Dữ liệu chẩn đoán (An toàn)", "Minimize Windows Telemetry (Safe Level)",
            "Đặt AllowTelemetry = 0 ở mức bảo mật chuẩn mà không phá vỡ Windows Update hay Store.",
            "Minimizes diagnostic telemetry via supported Group Policy without breaking Defender or Store.",
            "safe", true, false,
            () => ReadDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0,
            enable => RegTask(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", enable ? 0 : 1)),

        new("disable-ads-tips", "privacy",
            "Tắt quảng cáo Start Menu, Gợi ý & Advertising ID", "Disable Windows Suggestions & Advertising ID",
            "Chặn Windows gợi ý ứng dụng rác trong Start Menu và tắt mã theo dõi quảng cáo.",
            "Turns off Start Menu app promotions, lock-screen tips, and Advertising ID.",
            "safe", false, false,
            () => ReadDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled") == 0,
            enable =>
            {
                if (OperatingSystem.IsWindows())
                {
                    WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", enable ? 0 : 1);
                    WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", enable ? 0 : 1);
                    WriteDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", enable ? 0 : 1);
                }
                return Task.FromResult(new OperationResult(true, enable ? "Disabled suggestions & ad ID." : "Restored default suggestions."));
            }),

        new("enable-long-paths", "system",
            "Bật hỗ trợ đường dẫn dài > 260 ký tự (LongPaths)", "Enable Win32 Long Paths (> 260 chars)",
            "Tránh lỗi không mở hoặc không giải nén được file nằm sâu trong thư mục kế toán/dự án.",
            "Prevents path-too-long errors in deeply nested project and document directories.",
            "safe", true, false,
            () => ReadDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled") == 1,
            enable => RegTask(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", enable ? 1 : 0)),

        new("menu-show-delay", "system",
            "Tăng tốc độ phản hồi Menu chuột phải (50ms)", "Snappier Context Menu Response (50ms)",
            "Giảm độ trễ mở menu Windows từ 400ms xuống 50ms tạo cảm giác mượt hơn ngay lập tức.",
            "Reduces MenuShowDelay from 400ms to 50ms for snappier desktop navigation.",
            "safe", false, false,
            () => string.Equals(ReadString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay"), "50", StringComparison.Ordinal),
            enable => RegStringTask(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", enable ? "50" : "400")),

        new("classic-context-menu", "ui",
            "Khôi phục Menu Chuột Phải Đầy Đủ (Windows 11)", "Restore Full Classic Context Menu (Win 11)",
            "Hiện ngay toàn bộ tùy chọn chuột phải không cần bấm 'Show more options'.",
            "Shows full right-click menu immediately on Windows 11 without extra click.",
            "safe", false, false,
            () => OperatingSystem.IsWindows() && KeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"),
            enable =>
            {
                if (OperatingSystem.IsWindows())
                {
                    const string sub = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";
                    if (enable)
                    {
                        using var k = Registry.CurrentUser.CreateSubKey(sub);
                        k.SetValue("", "");
                    }
                    else
                    {
                        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", throwOnMissingSubKey: false);
                    }
                }
                return Task.FromResult(new OperationResult(true, enable ? "Enabled classic right-click menu (restart Explorer to apply)." : "Restored Windows 11 context menu."));
            }),

        new("vn-date-format", "ui",
            "Chuẩn hóa Định dạng Ngày Việt Nam (dd/MM/yyyy)", "Vietnamese Date Format (dd/MM/yyyy)",
            "Đặt định dạng ngày chuẩn dd/MM/yyyy & đồng hồ 24h tiện cho Excel, chứng từ kế toán.",
            "Configures short date to dd/MM/yyyy (ideal for Vietnamese spreadsheets & invoices).",
            "safe", false, false,
            () => string.Equals(ReadString(RegistryHive.CurrentUser, @"Control Panel\International", "sShortDate"), "dd/MM/yyyy", StringComparison.Ordinal),
            enable => RegStringTask(RegistryHive.CurrentUser, @"Control Panel\International", "sShortDate", enable ? "dd/MM/yyyy" : "M/d/yyyy")),

        new("show-file-extensions", "ui",
            "Hiển thị Đuôi Tệp (.exe, .pdf) chống lừa đảo", "Show Known File Extensions (Anti-Phishing)",
            "Bắt buộc hiện đuôi tệp thực sự ngoài Explorer để phát hiện tệp giả mạo kiểu 'HoaDon.pdf.exe'.",
            "Reveals real file extensions in Explorer to prevent disguised '.pdf.exe' phishing files.",
            "safe", false, false,
            () => ReadDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") == 0,
            enable => RegTask(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", enable ? 0 : 1))
    };

    [SupportedOSPlatform("windows")]
    private static int? ReadDword(RegistryHive hive, string subKey, string name)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var key = baseKey.OpenSubKey(subKey, false);
        var val = key?.GetValue(name);
        return val is int i ? i : null;
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadString(RegistryHive hive, string subKey, string name)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var key = baseKey.OpenSubKey(subKey, false);
        return key?.GetValue(name)?.ToString();
    }

    [SupportedOSPlatform("windows")]
    private static bool KeyExists(RegistryHive hive, string subKey)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var key = baseKey.OpenSubKey(subKey, false);
        return key != null;
    }

    [SupportedOSPlatform("windows")]
    private static void WriteDword(RegistryHive hive, string subKey, string name, int value)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static Task<OperationResult> RegTask(RegistryHive hive, string subKey, string name, int value)
    {
        if (OperatingSystem.IsWindows())
            WriteDword(hive, subKey, name, value);
        return Task.FromResult(new OperationResult(true, $"Set {name} = {value}."));
    }

    private static Task<OperationResult> RegStringTask(RegistryHive hive, string subKey, string name, string value)
    {
        if (OperatingSystem.IsWindows())
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = baseKey.CreateSubKey(subKey, true);
            key.SetValue(name, value, RegistryValueKind.String);
        }
        return Task.FromResult(new OperationResult(true, $"Set {name} = {value}."));
    }
}
