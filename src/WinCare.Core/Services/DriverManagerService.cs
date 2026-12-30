using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Third-party Windows Driver Store Manager powered by official Microsoft pnputil.exe & dism.exe.
/// Supports locale-independent Class GUID grouping, real FileRepository size calculation,
/// automatic superseded (old duplicate) version detection, UAC-elevated backup, restore, and safe removal.
/// </summary>
public sealed class DriverManagerService
{
    private readonly AuditLogger _audit;
    private readonly List<DriverPackageInfo> _previewDrivers;

    private static readonly Regex OemInfRegex = new(@"\boem\d+\.inf\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GuidRegex = new(@"\{[0-9a-fA-F\-]{36}\}", RegexOptions.Compiled);
    private static readonly Regex DateVersionRegex = new(@"(\d{2}/\d{2}/\d{4})\s+([\d.]+)", RegexOptions.Compiled);

    public DriverManagerService(AuditLogger audit)
    {
        _audit = audit;
        _previewDrivers = MarkSupersededDrivers(BuildPreviewDrivers());
    }

    public async Task<IReadOnlyList<DriverPackageInfo>> ListThirdPartyDriversAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return _previewDrivers.ToList();
        }

        try
        {
            var res = await SafeProcessRunner.RunAsync("pnputil.exe", new[] { "/enum-drivers" }, 30_000, ct: ct).ConfigureAwait(false);
            if (res.ExitCode != 0 && string.IsNullOrWhiteSpace(res.StandardOutput))
                return Array.Empty<DriverPackageInfo>();

            var parsed = ParsePnpUtilEnumOutput(res.StandardOutput);
            var repoSizes = IndexDriverStoreSizes();

            var enriched = new List<DriverPackageInfo>(parsed.Count);
            foreach (var d in parsed)
            {
                long size = LookupDriverSize(repoSizes, d.OriginalName);
                enriched.Add(d with { SizeBytes = size });
            }

            return MarkSupersededDrivers(enriched);
        }
        catch (Exception ex)
        {
            _audit.Record("Drivers", "EnumDrivers", false, ex.Message, "warning");
            return Array.Empty<DriverPackageInfo>();
        }
    }

    public async Task<OperationResult> BackupAllDriversAsync(string targetFolder, CancellationToken ct = default)
    {
        if (!InputValidator.IsSafeUserFolderPath(targetFolder))
            return new OperationResult(false, "Vui lòng chọn thư mục sao lưu hợp lệ (không nằm trong thư mục hệ thống Windows).");

        var fullTarget = Path.GetFullPath(targetFolder.Trim());
        Directory.CreateDirectory(fullTarget);

        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Drivers", "BackupAll", true, $"Preview backup target verified: {fullTarget}");
            return new OperationResult(true, $"Đã xác thực thư mục sao lưu: {fullTarget} (trên Windows sẽ chạy DISM xuất toàn bộ driver bên thứ ba).");
        }

        var res = await SafeProcessRunner.RunElevatedPowerShellWithLogAsync(logPath =>
        {
            var safeTarget = EscapePsSingleQuoted(fullTarget);
            var safeLog = EscapePsSingleQuoted(logPath);
            return $@"
$ErrorActionPreference = 'Stop'
$dest = '{safeTarget}'
$logPath = '{safeLog}'
try {{
  if (-not (Test-Path -LiteralPath $dest)) {{ New-Item -ItemType Directory -Path $dest -Force | Out-Null }}
  $out = & dism.exe /online /export-driver ""/destination:$dest"" 2>&1 | Out-String
  if ($LASTEXITCODE -ne 0) {{ throw ""DISM thất bại (mã $LASTEXITCODE): $($out.Trim())"" }}
  $count = (Get-ChildItem -LiteralPath $dest -Filter '*.inf' -Recurse -ErrorAction SilentlyContinue | Measure-Object).Count
  Set-Content -Path $logPath -Value ""OK|$count"" -Encoding UTF8
  exit 0
}} catch {{
  Set-Content -Path $logPath -Value $_.Exception.Message -Encoding UTF8
  exit 1
}}
";
        }, timeoutMs: 360_000, ct: ct).ConfigureAwait(false);

        if (res.ExitCode == SafeProcessRunner.UacCancelledExitCode)
            return new OperationResult(false, "Bạn đã hủy xác nhận quyền Administrator (UAC).");

        bool ok = res.ExitCode == 0;
        string countSuffix = "";
        if (ok && res.StandardOutput.StartsWith("OK|", StringComparison.OrdinalIgnoreCase))
        {
            var n = res.StandardOutput.Split('|').ElementAtOrDefault(1);
            if (!string.IsNullOrWhiteSpace(n)) countSuffix = $" ({n} tệp .inf)";
        }

        _audit.Record("Drivers", "BackupAll", ok, $"Target={fullTarget}, Exit={res.ExitCode}");
        return new OperationResult(ok, ok
            ? $"Đã sao lưu toàn bộ driver bên thứ ba vào {fullTarget}{countSuffix}."
            : $"Không thể sao lưu driver: {TrimMessage(res.StandardError)}");
    }

    public async Task<OperationResult> RestoreDriversFromFolderAsync(string sourceFolder, CancellationToken ct = default)
    {
        if (!InputValidator.IsSafeUserFolderPath(sourceFolder))
            return new OperationResult(false, "Đường dẫn thư mục khôi phục driver không hợp lệ.");

        var fullSource = Path.GetFullPath(sourceFolder.Trim());
        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Drivers", "Restore", true, $"Preview restore source verified: {fullSource}");
            return new OperationResult(true, $"Đã kiểm tra thư mục khôi phục: {fullSource} (trên Windows sẽ chạy pnputil /add-driver /subdirs /install).");
        }

        if (!Directory.Exists(fullSource))
            return new OperationResult(false, $"Thư mục không tồn tại: {fullSource}");

        bool hasInf = Directory.EnumerateFiles(fullSource, "*.inf", SearchOption.AllDirectories).Any();
        if (!hasInf)
            return new OperationResult(false, "Không tìm thấy tệp .inf nào trong thư mục đã chọn.");

        var res = await SafeProcessRunner.RunElevatedPowerShellWithLogAsync(logPath =>
        {
            var safeSrc = EscapePsSingleQuoted(fullSource);
            var safeLog = EscapePsSingleQuoted(logPath);
            return $@"
$ErrorActionPreference = 'Stop'
$src = '{safeSrc}'
$logPath = '{safeLog}'
try {{
  $pattern = Join-Path $src '*.inf'
  $out = & pnputil.exe /add-driver $pattern /subdirs /install 2>&1 | Out-String
  if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 3010) {{ throw ""pnputil thất bại (mã $LASTEXITCODE): $($out.Trim())"" }}
  $reboot = if ($LASTEXITCODE -eq 3010) {{ 'REBOOT' }} else {{ 'OK' }}
  Set-Content -Path $logPath -Value $reboot -Encoding UTF8
  exit 0
}} catch {{
  Set-Content -Path $logPath -Value $_.Exception.Message -Encoding UTF8
  exit 1
}}
";
        }, timeoutMs: 360_000, ct: ct).ConfigureAwait(false);

        if (res.ExitCode == SafeProcessRunner.UacCancelledExitCode)
            return new OperationResult(false, "Bạn đã hủy xác nhận quyền Administrator (UAC).");

        bool ok = res.ExitCode == 0;
        bool needReboot = res.StandardOutput.Contains("REBOOT", StringComparison.OrdinalIgnoreCase);
        _audit.Record("Drivers", "Restore", ok, $"Source={fullSource}, Exit={res.ExitCode}, Reboot={needReboot}");
        return new OperationResult(ok, ok
            ? (needReboot
                ? $"Đã khôi phục driver từ {fullSource}. Khởi động lại máy để hoàn tất cài đặt thiết bị."
                : $"Đã khôi phục thành công các gói driver từ {fullSource}.")
            : $"Khôi phục driver gặp lỗi: {TrimMessage(res.StandardError)}");
    }

    public async Task<OperationResult> DeleteDriversAsync(IReadOnlyList<string> publishedNames, CancellationToken ct = default)
    {
        var valid = publishedNames
            .Where(InputValidator.IsValidPublishedInfName)
            .Select(n => n.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (valid.Count == 0)
            return new OperationResult(false, "Không có gói driver oemXX.inf hợp lệ nào được chọn.");

        if (!OperatingSystem.IsWindows())
        {
            int removed = _previewDrivers.RemoveAll(d => valid.Contains(d.PublishedName, StringComparer.OrdinalIgnoreCase));
            var refreshed = MarkSupersededDrivers(_previewDrivers);
            _previewDrivers.Clear();
            _previewDrivers.AddRange(refreshed);
            _audit.Record("Drivers", "Delete", true, $"Preview removed {removed} driver(s): {string.Join(", ", valid)}");
            return new OperationResult(true, $"Đã xóa {removed} gói driver đã chọn (chế độ xem trước).", new { deleted = valid, skippedInUse = Array.Empty<string>() });
        }

        var res = await SafeProcessRunner.RunElevatedPowerShellWithLogAsync(logPath =>
        {
            var safeLog = EscapePsSingleQuoted(logPath);
            var sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Continue'");
            sb.AppendLine($"$logPath = '{safeLog}'");
            sb.AppendLine("$deleted = @()");
            sb.AppendLine("$skipped = @()");
            foreach (var inf in valid)
            {
                // Intentionally omit /force so Windows protects actively in-use critical drivers from being stripped
                sb.AppendLine($"& pnputil.exe /delete-driver '{inf}' 2>&1 | Out-Null");
                sb.AppendLine($"if ($LASTEXITCODE -eq 0 -or $LASTEXITCODE -eq 3010) {{ $deleted += '{inf}' }} else {{ $skipped += '{inf}' }}");
            }
            sb.AppendLine("$summary = ($deleted -join ',') + '|' + ($skipped -join ',')");
            sb.AppendLine("Set-Content -Path $logPath -Value $summary -Encoding UTF8");
            sb.AppendLine("if ($deleted.Count -gt 0) { exit 0 } else { exit 1 }");
            return sb.ToString();
        }, timeoutMs: 120_000, ct: ct).ConfigureAwait(false);

        if (res.ExitCode == SafeProcessRunner.UacCancelledExitCode)
            return new OperationResult(false, "Bạn đã hủy xác nhận quyền Administrator (UAC).");

        var parts = (res.StandardOutput.Length > 0 ? res.StandardOutput : res.StandardError).Split('|');
        var deleted = parts.ElementAtOrDefault(0)?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
        var skipped = parts.ElementAtOrDefault(1)?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();

        bool ok = deleted.Length > 0;
        _audit.Record("Drivers", "Delete", ok, $"Deleted={deleted.Length}, SkippedInUse={skipped.Length}");

        var msg = ok
            ? $"Đã xóa an toàn {deleted.Length} gói driver." + (skipped.Length > 0 ? $" Bỏ qua {skipped.Length} gói đang được thiết bị sử dụng để bảo vệ hệ thống." : "")
            : $"Không thể xóa {skipped.Length} gói driver vì thiết bị đang sử dụng trực tiếp (Windows tự động bảo vệ).";

        return new OperationResult(ok, msg, new { deleted, skippedInUse = skipped });
    }

    internal static List<DriverPackageInfo> ParsePnpUtilEnumOutput(string output)
    {
        var results = new List<DriverPackageInfo>();
        if (string.IsNullOrWhiteSpace(output)) return results;

        var blocks = Regex.Split(output.Replace("\r\n", "\n"), @"\n\s*\n");
        foreach (var rawBlock in blocks)
        {
            var lines = rawBlock
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Contains(':'))
                .ToList();

            if (lines.Count < 3) continue;

            string publishedName = "";
            string originalName = "";
            string providerName = "";
            string className = "";
            string classGuid = "";
            string version = "";
            string date = "";
            var unmatchedValues = new List<string>();

            foreach (var line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon <= 0 || colon >= line.Length - 1) continue;
                var key = line[..colon].Trim();
                var val = line[(colon + 1)..].Trim();
                if (string.IsNullOrEmpty(val)) continue;

                if (string.IsNullOrEmpty(publishedName) && OemInfRegex.IsMatch(val))
                {
                    publishedName = OemInfRegex.Match(val).Value.ToLowerInvariant();
                }
                else if (string.IsNullOrEmpty(originalName) && val.EndsWith(".inf", StringComparison.OrdinalIgnoreCase))
                {
                    originalName = val;
                }
                else if (string.IsNullOrEmpty(classGuid) && GuidRegex.IsMatch(val))
                {
                    classGuid = GuidRegex.Match(val).Value.ToLowerInvariant();
                }
                else if (string.IsNullOrEmpty(version) && DateVersionRegex.IsMatch(val))
                {
                    var m = DateVersionRegex.Match(val);
                    date = m.Groups[1].Value;
                    version = m.Groups[2].Value;
                }
                else if (key.Contains("Provider", StringComparison.OrdinalIgnoreCase))
                {
                    providerName = val;
                }
                else if (key.Contains("Class Name", StringComparison.OrdinalIgnoreCase) || key.Equals("Class", StringComparison.OrdinalIgnoreCase))
                {
                    className = val;
                }
                else if (!key.Contains("Signer", StringComparison.OrdinalIgnoreCase) && !key.Contains("Extension", StringComparison.OrdinalIgnoreCase))
                {
                    unmatchedValues.Add(val);
                }
            }

            if (string.IsNullOrEmpty(publishedName)) continue;

            // Positional fallback for non-English Windows locales where labels are localized
            if (string.IsNullOrEmpty(providerName) && unmatchedValues.Count >= 1)
                providerName = unmatchedValues[0];
            if (string.IsNullOrEmpty(className) && unmatchedValues.Count >= 2)
                className = unmatchedValues[1];

            if (string.IsNullOrEmpty(originalName)) originalName = publishedName;
            if (string.IsNullOrEmpty(providerName)) providerName = "Unknown";
            if (string.IsNullOrEmpty(className)) className = "Other";

            var (catId, catVi, catEn) = ClassifyDriver(classGuid, className);
            results.Add(new DriverPackageInfo(
                PublishedName: publishedName,
                OriginalName: originalName,
                ClassName: className,
                CategoryId: catId,
                CategoryNameVi: catVi,
                CategoryNameEn: catEn,
                ProviderName: providerName,
                Version: version,
                Date: date,
                SizeBytes: 0,
                IsSuperseded: false));
        }

        return results;
    }

    internal static List<DriverPackageInfo> MarkSupersededDrivers(IReadOnlyList<DriverPackageInfo> drivers)
    {
        var supersededSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in drivers.GroupBy(d => $"{d.OriginalName.ToLowerInvariant()}|{d.ProviderName.ToLowerInvariant()}"))
        {
            var list = group.ToList();
            if (list.Count <= 1) continue;

            var ordered = list
                .OrderByDescending(d => ParseComparableVersion(d.Version))
                .ThenByDescending(d => ParseComparableDate(d.Date))
                .ThenByDescending(d => d.PublishedName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (int i = 1; i < ordered.Count; i++)
            {
                supersededSet.Add(ordered[i].PublishedName);
            }
        }

        return drivers
            .Select(d => d with { IsSuperseded = supersededSet.Contains(d.PublishedName) })
            .OrderBy(d => d.CategoryNameVi, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.OriginalName, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(d => ParseComparableVersion(d.Version))
            .ToList();
    }

    internal static (string Id, string Vi, string En) ClassifyDriver(string classGuid, string className)
    {
        switch (classGuid.ToLowerInvariant())
        {
            case "{4d36e972-e325-11ce-bfc1-08002be10318}":
            case "{4d36e974-e325-11ce-bfc1-08002be10318}":
            case "{4d36e973-e325-11ce-bfc1-08002be10318}":
                return ("network", "Card mạng (LAN & Wi-Fi)", "Network (LAN & Wi-Fi)");
            case "{4d36e968-e325-11ce-bfc1-08002be10318}":
                return ("display", "Card màn hình (VGA)", "Display Adapters (GPU)");
            case "{4d36e96c-e325-11ce-bfc1-08002be10318}":
            case "{c166523c-fe0c-4a94-a586-f1a80cfbbf3e}":
                return ("audio", "Âm thanh & Đa phương tiện", "Audio & Multimedia");
            case "{36fc9e60-c465-11cf-8056-444553540000}":
            case "{88bae032-5a81-49f0-bc3d-a4ff138216d6}":
                return ("usb", "Bộ điều khiển & Thiết bị USB", "USB Controllers & Devices");
            case "{4d36e97d-e325-11ce-bfc1-08002be10318}":
                return ("chipset", "Bo mạch chủ & Chipset", "Motherboard & Chipset");
            case "{4d36e967-e325-11ce-bfc1-08002be10318}":
            case "{4d36e97b-e325-11ce-bfc1-08002be10318}":
            case "{4d36e96a-e325-11ce-bfc1-08002be10318}":
                return ("storage", "Ổ đĩa & Lưu trữ (NVMe/SATA)", "Storage & Disk Controllers");
            case "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}":
                return ("bluetooth", "Bluetooth", "Bluetooth");
            case "{4d36e979-e325-11ce-bfc1-08002be10318}":
            case "{1ed2bbf9-11f0-4084-b21f-ad83a8e6dcdc}":
                return ("printer", "Máy in & Máy quét", "Printers & Scanners");
            case "{4d36e96f-e325-11ce-bfc1-08002be10318}":
            case "{4d36e96b-e325-11ce-bfc1-08002be10318}":
            case "{745a17a0-74d3-11d0-b6fe-00a0c90f57da}":
                return ("input", "Bàn phím, Chuột & HID", "Keyboard, Mouse & HID");
            case "{ca3e7ab9-b4c3-4ae6-8251-579ef933890f}":
            case "{6bdd1fc6-810f-11d0-bec7-08002be2092f}":
                return ("camera", "Camera & Hình ảnh", "Camera & Imaging");
        }

        var c = className.ToLowerInvariant();
        if (c.Contains("net")) return ("network", "Card mạng (LAN & Wi-Fi)", "Network (LAN & Wi-Fi)");
        if (c.Contains("display") || c.Contains("vga") || c.Contains("gpu")) return ("display", "Card màn hình (VGA)", "Display Adapters (GPU)");
        if (c.Contains("media") || c.Contains("audio")) return ("audio", "Âm thanh & Đa phương tiện", "Audio & Multimedia");
        if (c.Contains("usb")) return ("usb", "Bộ điều khiển & Thiết bị USB", "USB Controllers & Devices");
        if (c.Contains("system") || c.Contains("chipset")) return ("chipset", "Bo mạch chủ & Chipset", "Motherboard & Chipset");
        if (c.Contains("scsi") || c.Contains("hdc") || c.Contains("disk") || c.Contains("storage")) return ("storage", "Ổ đĩa & Lưu trữ (NVMe/SATA)", "Storage & Disk Controllers");
        if (c.Contains("bluetooth")) return ("bluetooth", "Bluetooth", "Bluetooth");
        if (c.Contains("print")) return ("printer", "Máy in & Máy quét", "Printers & Scanners");
        return ("other", "Thiết bị & Mở rộng khác", "Other Devices & Extensions");
    }

    private static Dictionary<string, long> IndexDriverStoreSizes()
    {
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var repoDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "DriverStore", "FileRepository");
            if (!Directory.Exists(repoDir)) return map;

            foreach (var dir in Directory.EnumerateDirectories(repoDir))
            {
                var folderName = Path.GetFileName(dir);
                var idx = folderName.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
                if (idx <= 0) continue;

                var infKey = folderName[..(idx + 4)];
                long total = 0;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        try { total += new FileInfo(file).Length; } catch { }
                    }
                }
                catch { }

                if (!map.TryGetValue(infKey, out var existing) || total > existing)
                    map[infKey] = total;
            }
        }
        catch { }
        return map;
    }

    private static long LookupDriverSize(Dictionary<string, long> repoSizes, string originalName)
    {
        if (repoSizes.TryGetValue(originalName, out var exact))
            return exact;
        return 0;
    }

    private static Version ParseComparableVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version)) return new Version(0, 0, 0, 0);
        var parts = version.Split('.');
        int a = parts.Length > 0 && int.TryParse(parts[0], out var v0) ? v0 : 0;
        int b = parts.Length > 1 && int.TryParse(parts[1], out var v1) ? v1 : 0;
        int c = parts.Length > 2 && int.TryParse(parts[2], out var v2) ? v2 : 0;
        int d = parts.Length > 3 && int.TryParse(parts[3], out var v3) ? v3 : 0;
        return new Version(Math.Max(0, a), Math.Max(0, b), Math.Max(0, c), Math.Max(0, d));
    }

    private static DateTime ParseComparableDate(string date)
    {
        if (DateTime.TryParseExact(date, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt;
        return DateTime.MinValue;
    }

    private static string EscapePsSingleQuoted(string input) => input.Replace("'", "''");

    private static string TrimMessage(string msg)
    {
        var clean = (msg ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length > 240 ? clean[..240] + "..." : clean;
    }

    private static List<DriverPackageInfo> BuildPreviewDrivers() => new()
    {
        new("oem12.inf", "nv_dispi.inf", "Display", "display", "Card màn hình (VGA)", "Display Adapters (GPU)", "NVIDIA", "32.0.15.6636", "12/03/2024", 1_480_000_000L, false),
        new("oem7.inf",  "nv_dispi.inf", "Display", "display", "Card màn hình (VGA)", "Display Adapters (GPU)", "NVIDIA", "31.0.15.5186", "03/12/2024", 1_320_000_000L, true),
        new("oem15.inf", "netwtw08.inf", "Net", "network", "Card mạng (LAN & Wi-Fi)", "Network (LAN & Wi-Fi)", "Intel", "23.80.1.3", "09/18/2024", 128_500_000L, false),
        new("oem4.inf",  "netwtw08.inf", "Net", "network", "Card mạng (LAN & Wi-Fi)", "Network (LAN & Wi-Fi)", "Intel", "22.250.1.2", "07/20/2023", 114_200_000L, true),
        new("oem19.inf", "rt640x64.inf", "Net", "network", "Card mạng (LAN & Wi-Fi)", "Network (LAN & Wi-Fi)", "Realtek", "10.72.524.2024", "05/24/2024", 4_850_000L, false),
        new("oem22.inf", "wintun.inf", "Net", "network", "Card mạng (LAN & Wi-Fi)", "Network (LAN & Wi-Fi)", "WireGuard LLC", "0.14.0.0", "10/13/2021", 52_000L, false),
        new("oem9.inf",  "hdxrt.inf", "MEDIA", "audio", "Âm thanh & Đa phương tiện", "Audio & Multimedia", "Realtek Semiconductor Corp.", "6.0.9689.1", "06/18/2024", 184_000_000L, false),
        new("oem3.inf",  "hdxrt.inf", "MEDIA", "audio", "Âm thanh & Đa phương tiện", "Audio & Multimedia", "Realtek Semiconductor Corp.", "6.0.9514.1", "05/09/2023", 172_500_000L, true),
        new("oem10.inf", "heci.inf", "System", "chipset", "Bo mạch chủ & Chipset", "Motherboard & Chipset", "Intel", "2414.6.1.0", "04/02/2024", 31_400_000L, false),
        new("oem11.inf", "iastorvd.inf", "SCSIAdapter", "storage", "Ổ đĩa & Lưu trữ (NVMe/SATA)", "Storage & Disk Controllers", "Intel Corporation", "20.0.0.1038", "02/19/2024", 18_900_000L, false),
        new("oem18.inf", "ibtusb.inf", "Bluetooth", "bluetooth", "Bluetooth", "Bluetooth", "Intel Corporation", "23.80.0.3", "08/27/2024", 42_100_000L, false),
        new("oem21.inf", "usbvideo_ext.inf", "USB", "usb", "Bộ điều khiển & Thiết bị USB", "USB Controllers & Devices", "Logitech", "2.4.18.0", "01/15/2024", 14_300_000L, false)
    };
}
