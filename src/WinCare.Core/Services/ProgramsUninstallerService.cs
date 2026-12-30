using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Safe Win32 Installed Programs Manager reading HKLM (64/32-bit) and HKCU Uninstall Registry keys.
/// Launches ONLY the official registered UninstallString / msiexec /x looked up server-side by ID
/// (never executes arbitrary frontend command strings).
/// </summary>
public sealed class ProgramsUninstallerService
{
    private readonly AuditLogger _audit;
    private readonly List<InstalledProgramInfo> _previewPrograms;
    private static readonly Regex MsiGuidRegex = new(@"\{[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}", RegexOptions.Compiled);

    public ProgramsUninstallerService(AuditLogger audit)
    {
        _audit = audit;
        _previewPrograms = BuildPreviewPrograms();
    }

    public IReadOnlyList<InstalledProgramInfo> ListInstalledPrograms()
    {
        if (!OperatingSystem.IsWindows())
            return _previewPrograms.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();

        var results = new List<InstalledProgramInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ReadUninstallHive(results, seen, RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKLM64");
        ReadUninstallHive(results, seen, RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKLM32");
        ReadUninstallHive(results, seen, RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "HKCU");

        return results
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public OperationResult LaunchUninstaller(string programId)
    {
        if (string.IsNullOrWhiteSpace(programId))
            return new OperationResult(false, "Thiếu mã ứng dụng cần gỡ cài đặt.");

        if (!OperatingSystem.IsWindows())
        {
            var idx = _previewPrograms.FindIndex(p => p.Id.Equals(programId, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return new OperationResult(false, "Không tìm thấy ứng dụng trong danh sách.");
            var removed = _previewPrograms[idx];
            _previewPrograms.RemoveAt(idx);
            _audit.Record("Programs", $"Uninstall:{removed.Name}", true, "Preview uninstall");
            return new OperationResult(true, $"Đã chạy trình gỡ cài đặt chính hãng cho {removed.Name} (chế độ xem trước).");
        }

        // Security: always re-read the official UninstallCommand from Windows Registry by ID
        var target = ListInstalledPrograms().FirstOrDefault(p => p.Id.Equals(programId, StringComparison.OrdinalIgnoreCase));
        if (target == null)
            return new OperationResult(false, "Không tìm thấy ứng dụng trong Windows Registry (có thể đã được gỡ trước đó).");

        if (string.IsNullOrWhiteSpace(target.UninstallCommand))
            return new OperationResult(false, $"Ứng dụng '{target.Name}' không đăng ký lệnh gỡ cài đặt chuẩn trong Registry.");

        try
        {
            if (target.IsMsi)
            {
                var guidMatch = MsiGuidRegex.Match(target.UninstallCommand);
                if (!guidMatch.Success)
                    return new OperationResult(false, "Không trích xuất được ProductCode MSI hợp lệ.");

                Process.Start(new ProcessStartInfo
                {
                    FileName = "msiexec.exe",
                    Arguments = $"/x {guidMatch.Value}",
                    UseShellExecute = true
                });
            }
            else
            {
                var (exePath, args) = SplitCommandLine(target.UninstallCommand);
                if (string.IsNullOrWhiteSpace(exePath))
                    return new OperationResult(false, "Không phân tích được đường dẫn trình gỡ cài đặt.");

                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args,
                    UseShellExecute = true
                });
            }

            _audit.Record("Programs", $"Uninstall:{target.Name}", true, $"Launched official uninstaller ({target.RegistrySource}).");
            return new OperationResult(true, $"Đã mở trình gỡ cài đặt chính hãng cho '{target.Name}'. Hãy làm theo hướng dẫn trên màn hình và bấm Làm mới sau khi xong.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == SafeProcessRunner.UacCancelledExitCode)
        {
            return new OperationResult(false, "Bạn đã hủy xác nhận quyền Administrator (UAC).");
        }
        catch (Exception ex)
        {
            _audit.Record("Programs", $"Uninstall:{target.Name}", false, ex.Message, "warning");
            return new OperationResult(false, $"Không thể khởi chạy trình gỡ cài đặt: {ex.Message}");
        }
    }

    public OperationResult OpenInstallFolder(string programId)
    {
        if (string.IsNullOrWhiteSpace(programId))
            return new OperationResult(false, "Thiếu mã ứng dụng.");

        var target = ListInstalledPrograms().FirstOrDefault(p => p.Id.Equals(programId, StringComparison.OrdinalIgnoreCase));
        if (target == null)
            return new OperationResult(false, "Không tìm thấy ứng dụng.");

        if (!OperatingSystem.IsWindows())
            return new OperationResult(true, $"Thư mục cài đặt: {(string.IsNullOrWhiteSpace(target.InstallLocation) ? "(Không khai báo)" : target.InstallLocation)}");

        if (string.IsNullOrWhiteSpace(target.InstallLocation) || !Directory.Exists(target.InstallLocation))
            return new OperationResult(false, "Ứng dụng này không khai báo đường dẫn thư mục cài đặt hợp lệ trong Registry.");

        try
        {
            var psi = new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = false };
            psi.ArgumentList.Add(target.InstallLocation);
            Process.Start(psi);
            return new OperationResult(true, $"Đã mở thư mục: {target.InstallLocation}");
        }
        catch (Exception ex)
        {
            return new OperationResult(false, $"Không thể mở File Explorer: {ex.Message}");
        }
    }

    [SupportedOSPlatform("windows")]
    private static void ReadUninstallHive(
        List<InstalledProgramInfo> list,
        HashSet<string> seen,
        RegistryHive hive,
        RegistryView view,
        string subKeyPath,
        string sourceLabel)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstallKey = root.OpenSubKey(subKeyPath, false);
            if (uninstallKey == null) return;

            foreach (var subName in uninstallKey.GetSubKeyNames())
            {
                try
                {
                    using var appKey = uninstallKey.OpenSubKey(subName, false);
                    if (appKey == null) continue;

                    var displayName = appKey.GetValue("DisplayName")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(displayName)) continue;

                    // Skip hidden system components and Windows KB patches
                    if (appKey.GetValue("SystemComponent") is int sc && sc == 1) continue;
                    var releaseType = appKey.GetValue("ReleaseType")?.ToString() ?? "";
                    if (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
                        releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrWhiteSpace(appKey.GetValue("ParentKeyName")?.ToString())) continue;

                    var uninstallCmd = appKey.GetValue("UninstallString")?.ToString()?.Trim() ?? "";
                    if (string.IsNullOrWhiteSpace(uninstallCmd)) continue;

                    var version = appKey.GetValue("DisplayVersion")?.ToString()?.Trim() ?? "";
                    var publisher = appKey.GetValue("Publisher")?.ToString()?.Trim() ?? "Unknown";
                    var dedupKey = $"{displayName}|{version}";
                    if (!seen.Add(dedupKey)) continue;

                    long sizeKb = 0;
                    var rawSize = appKey.GetValue("EstimatedSize");
                    if (rawSize != null)
                    {
                        try { sizeKb = Math.Max(0, Convert.ToInt64(rawSize, CultureInfo.InvariantCulture)); } catch { }
                    }

                    var installDate = FormatRegistryDate(appKey.GetValue("InstallDate")?.ToString());
                    var installLocation = NormalizeInstallLocation(appKey.GetValue("InstallLocation")?.ToString(), uninstallCmd);
                    bool isMsi = uninstallCmd.Contains("msiexec", StringComparison.OrdinalIgnoreCase) && MsiGuidRegex.IsMatch(uninstallCmd);

                    list.Add(new InstalledProgramInfo(
                        Id: $"{sourceLabel}:{subName}",
                        Name: displayName,
                        Publisher: publisher,
                        Version: version,
                        InstallDate: installDate,
                        EstimatedSizeKb: sizeKb,
                        InstallLocation: installLocation,
                        UninstallCommand: uninstallCmd,
                        RegistrySource: sourceLabel,
                        IsMsi: isMsi));
                }
                catch { }
            }
        }
        catch { }
    }

    internal static (string FileName, string Arguments) SplitCommandLine(string commandLine)
    {
        var trimmed = (commandLine ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)) return ("", "");

        if (trimmed.StartsWith('"'))
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
            {
                var exe = trimmed[1..endQuote].Trim();
                var args = endQuote + 1 < trimmed.Length ? trimmed[(endQuote + 1)..].Trim() : "";
                return (exe, args);
            }
        }

        // Handle unquoted paths containing spaces ending in .exe/.cmd/.bat (e.g. C:\Program Files\App\unins000.exe /SILENT)
        var exeMatch = Regex.Match(trimmed, @"^(.*?\.(?:exe|msi|bat|cmd))(?:\s+(.*))?$", RegexOptions.IgnoreCase);
        if (exeMatch.Success)
        {
            return (exeMatch.Groups[1].Value.Trim(), exeMatch.Groups[2].Value.Trim());
        }

        int firstSpace = trimmed.IndexOf(' ');
        if (firstSpace > 0)
            return (trimmed[..firstSpace].Trim(), trimmed[(firstSpace + 1)..].Trim());

        return (trimmed, "");
    }

    internal static string FormatRegistryDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var s = raw.Trim();
        if (s.Length == 8 && DateTime.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return s;
    }

    private static string NormalizeInstallLocation(string? rawLoc, string uninstallCmd)
    {
        var loc = (rawLoc ?? string.Empty).Trim().Trim('"');
        if (!string.IsNullOrWhiteSpace(loc)) return loc;

        var (exe, _) = SplitCommandLine(uninstallCmd);
        if (!string.IsNullOrWhiteSpace(exe) && !exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var dir = Path.GetDirectoryName(exe);
                if (!string.IsNullOrWhiteSpace(dir)) return dir;
            }
            catch { }
        }
        return "";
    }

    private static List<InstalledProgramInfo> BuildPreviewPrograms() => new()
    {
        new("HKLM64:GoogleChrome", "Google Chrome", "Google LLC", "131.0.6778.205", "2025-11-18", 412_800, @"C:\Program Files\Google\Chrome\Application", @"""C:\Program Files\Google\Chrome\Application\setup.exe"" --uninstall", "HKLM64", false),
        new("HKCU:Zalo", "Zalo PC", "VNG Corporation", "24.11.2", "2025-12-01", 328_400, @"C:\Users\User\AppData\Local\Programs\Zalo", @"""C:\Users\User\AppData\Local\Programs\Zalo\Uninstall Zalo.exe""", "HKCU", false),
        new("HKCU:VSCode", "Microsoft Visual Studio Code", "Microsoft Corporation", "1.96.2", "2025-12-10", 398_200, @"C:\Users\User\AppData\Local\Programs\Microsoft VS Code", @"""C:\Users\User\AppData\Local\Programs\Microsoft VS Code\unins000.exe""", "HKCU", false),
        new("HKLM64:7Zip", "7-Zip 24.09 (x64)", "Igor Pavlov", "24.09", "2025-10-04", 5_400, @"C:\Program Files\7-Zip", @"""C:\Program Files\7-Zip\Uninstall.exe""", "HKLM64", false),
        new("HKLM64:VLC", "VLC media player", "VideoLAN", "3.0.21", "2025-09-20", 142_600, @"C:\Program Files\VideoLAN\VLC", @"""C:\Program Files\VideoLAN\VLC\uninstall.exe""", "HKLM64", false),
        new("HKCU:CapCut", "CapCut PC", "Bytedance Pte. Ltd.", "5.1.0", "2025-12-15", 1_650_000, @"C:\Users\User\AppData\Local\CapCut", @"""C:\Users\User\AppData\Local\CapCut\uninstall.exe""", "HKCU", false),
        new("HKLM64:OBS", "OBS Studio", "OBS Project", "31.0.0", "2025-11-28", 365_000, @"C:\Program Files\obs-studio", @"""C:\Program Files\obs-studio\uninstall.exe""", "HKLM64", false),
        new("HKLM32:UltraViewer", "UltraViewer 6.6", "DucFabulous", "6.6.112", "2025-08-12", 18_200, @"C:\Program Files (x86)\UltraViewer", @"""C:\Program Files (x86)\UltraViewer\unins000.exe""", "HKLM32", false),
        new("HKLM64:Office2024", "Microsoft Office LTSC Professional Plus 2024", "Microsoft Corporation", "16.0.17932.20190", "2025-10-11", 3_840_000, @"C:\Program Files\Microsoft Office", @"MsiExec.exe /X{90160000-0011-0000-1000-0000000FF1CE}", "HKLM64", true),
        new("HKLM64:WinRAR", "WinRAR 7.01 (64-bit)", "win.rar GmbH", "7.01.0", "2025-07-02", 9_800, @"C:\Program Files\WinRAR", @"""C:\Program Files\WinRAR\uninstall.exe""", "HKLM64", false)
    };
}
