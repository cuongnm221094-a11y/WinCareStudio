using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Safe 14-group deep system cleaner combining PC Care Pro's 12 Vietnamese/office app groups
/// (with active-process protection & Recycle Bin unchecked by default) plus HyperLis's
/// Minidumps and Windows Update Cache (with proper wuauserv/bits service pause/resume).
/// </summary>
public sealed class CleanerService
{
    private readonly PreferencesStore _prefs;
    private readonly AuditLogger _audit;

    private sealed record GroupSpec(
        string Id,
        string NameVi,
        string NameEn,
        string DescVi,
        string DescEn,
        string Category,
        bool DefaultSelected,
        bool IsRecycleBin,
        string ProcessGuard,
        Func<IReadOnlyList<string>> PathResolver);

    private readonly IReadOnlyList<GroupSpec> _specs;

    public CleanerService(PreferencesStore prefs, AuditLogger audit)
    {
        _prefs = prefs;
        _audit = audit;
        _specs = BuildSpecs();
    }

    public IReadOnlyList<CleanGroupInfo> ScanAllGroups()
    {
        var running = GetRunningProcessNames();
        var results = new List<CleanGroupInfo>(_specs.Count);

        foreach (var spec in _specs)
        {
            var paths = spec.PathResolver().Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            long totalBytes = 0;
            int fileCount = 0;

            if (spec.IsRecycleBin && OperatingSystem.IsWindows())
            {
                (totalBytes, fileCount) = QueryWindowsRecycleBin();
            }
            else
            {
                foreach (var dir in paths)
                {
                    if (!Directory.Exists(dir)) continue;
                    var (bytes, count) = MeasureDirectorySafe(dir);
                    totalBytes += bytes;
                    fileCount += count;
                }
            }

            bool isRunning = !string.IsNullOrEmpty(spec.ProcessGuard) &&
                             spec.ProcessGuard.Split('|').Any(p => running.Contains(p));

            results.Add(new CleanGroupInfo(
                Id: spec.Id,
                NameVi: spec.NameVi,
                NameEn: spec.NameEn,
                DescriptionVi: spec.DescVi,
                DescriptionEn: spec.DescEn,
                Category: spec.Category,
                DefaultSelected: spec.DefaultSelected && !isRunning,
                IsRecycleBin: spec.IsRecycleBin,
                AppCurrentlyRunning: isRunning,
                RunningProcessName: spec.ProcessGuard,
                SizeBytes: totalBytes,
                FileCount: fileCount,
                Paths: paths));
        }

        return results;
    }

    public async Task<CleanExecutionSummary> CleanGroupsAsync(IEnumerable<string> selectedGroupIds)
    {
        var selectedSet = new HashSet<string>(selectedGroupIds, StringComparer.OrdinalIgnoreCase);
        var running = GetRunningProcessNames();
        long freedBytes = 0;
        int deletedFiles = 0;
        int skippedLocked = 0;
        var warnings = new List<string>();
        var logs = new List<string>();

        foreach (var spec in _specs)
        {
            if (!selectedSet.Contains(spec.Id)) continue;

            // Active-app guard protects browser sessions and Zalo databases
            if (!string.IsNullOrEmpty(spec.ProcessGuard) &&
                spec.ProcessGuard.Split('|').Any(p => running.Contains(p)))
            {
                warnings.Add($"Skipped '{spec.NameEn}' because {spec.ProcessGuard} is currently open.");
                continue;
            }

            if (spec.IsRecycleBin)
            {
                if (OperatingSystem.IsWindows())
                {
                    var (rbBytes, rbCount) = QueryWindowsRecycleBin();
                    var hr = SHEmptyRecycleBin(IntPtr.Zero, null, 0x00000001 | 0x00000002 | 0x00000004);
                    if (hr == 0)
                    {
                        freedBytes += rbBytes;
                        deletedFiles += rbCount;
                        logs.Add($"Emptied Recycle Bin ({rbCount} items).");
                    }
                    else
                    {
                        warnings.Add($"Recycle Bin returned HRESULT 0x{hr:X8}.");
                    }
                }
                else
                {
                    logs.Add("Recycle Bin clean simulated on non-Windows host.");
                }
                continue;
            }

            bool pausedUpdateService = false;
            if (spec.Id == "windows-update-cache" && OperatingSystem.IsWindows())
            {
                await SafeProcessRunner.RunAsync("net.exe", new[] { "stop", "wuauserv" }, 15_000);
                await SafeProcessRunner.RunAsync("net.exe", new[] { "stop", "bits" }, 15_000);
                pausedUpdateService = true;
            }

            try
            {
                long groupBytes = 0;
                int groupFiles = 0;

                foreach (var dir in spec.PathResolver())
                {
                    if (!Directory.Exists(dir)) continue;
                    // Strict safety guard: never clean anything outside allowed temp/cache locations
                    if (!IsSafeCleanDirectory(dir))
                    {
                        warnings.Add($"Blocked unsafe cleanup path: {dir}");
                        continue;
                    }

                    var (b, f, skipped) = DeleteDirectoryContentsSafe(dir);
                    groupBytes += b;
                    groupFiles += f;
                    skippedLocked += skipped;
                }

                freedBytes += groupBytes;
                deletedFiles += groupFiles;
                logs.Add($"{spec.NameEn}: freed {groupBytes / (1024.0 * 1024.0):F1} MB ({groupFiles} files).");
            }
            finally
            {
                if (pausedUpdateService && OperatingSystem.IsWindows())
                {
                    await SafeProcessRunner.RunAsync("net.exe", new[] { "start", "wuauserv" }, 15_000);
                    await SafeProcessRunner.RunAsync("net.exe", new[] { "start", "bits" }, 15_000);
                }
            }
        }

        _prefs.AddJunkCleaned(freedBytes / (1024.0 * 1024.0));
        _audit.Record("Cleaner", "DeepClean", true,
            $"Freed {freedBytes / (1024.0 * 1024.0):F1} MB ({deletedFiles} files deleted, {skippedLocked} in-use skipped).");

        return new CleanExecutionSummary(freedBytes, deletedFiles, skippedLocked, warnings, logs);
    }

    public static bool IsSafeCleanDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var norm = Path.GetFullPath(path).Replace('/', '\\').ToLowerInvariant();
        string[] allowedTokens =
        {
            "temp", "cache", "gpucache", "code cache", "crashdumps", "wer",
            "prefetch", "minidump", "softwaredistribution\\download", "thumbnails", "logs",
            "wincare_test_clean"
        };
        return allowedTokens.Any(t => norm.Contains(t, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<GroupSpec> BuildSpecs()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string userTemp = Path.GetTempPath();

        return new List<GroupSpec>
        {
            new("user-temp", "Tệp tạm người dùng (%TEMP%)", "User Temporary Files (%TEMP%)",
                "Các file nháp sinh ra khi cài đặt, giải nén hoặc mở phần mềm.",
                "Temporary scratch files created by applications and installers.",
                "system", true, false, "", () => new[] { userTemp }),

            new("win-temp", "Tệp tạm hệ thống (Windows Temp)", "Windows System Temp",
                "File rác tạm thời của dịch vụ hệ điều hành Windows.",
                "System-level temporary files in Windows\\Temp.",
                "system", true, false, "", () => string.IsNullOrEmpty(winDir) ? Array.Empty<string>() : new[] { Path.Combine(winDir, "Temp") }),

            new("chrome-cache", "Bộ nhớ đệm Google Chrome", "Google Chrome Cache",
                "Chỉ dọn Cache & GPUCache — tuyệt đối giữ mật khẩu, lịch sử & cookie.",
                "Cleans Cache & GPUCache only — preserves passwords, history, and logins.",
                "browser", true, false, "chrome", () => new[]
                {
                    Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Cache"),
                    Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Code Cache"),
                    Path.Combine(local, "Google", "Chrome", "User Data", "Default", "GPUCache")
                }),

            new("edge-cache", "Bộ nhớ đệm Microsoft Edge", "Microsoft Edge Cache",
                "Dọn ảnh/script đệm lướt web — giữ nguyên phiên đăng nhập.",
                "Clears browser web cache while keeping signed-in accounts intact.",
                "browser", true, false, "msedge", () => new[]
                {
                    Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Cache"),
                    Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Code Cache"),
                    Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "GPUCache")
                }),

            new("coccoc-cache", "Bộ nhớ đệm Cốc Cốc", "Cốc Cốc Browser Cache",
                "Tệp tải tạm của trình duyệt Cốc Cốc — giữ dấu trang & mật khẩu.",
                "Temporary cache files from Cốc Cốc browser.",
                "browser", true, false, "browser", () => new[]
                {
                    Path.Combine(local, "CocCoc", "Browser", "User Data", "Default", "Cache"),
                    Path.Combine(local, "CocCoc", "Browser", "User Data", "Default", "Code Cache")
                }),

            new("firefox-brave-cache", "Bộ nhớ đệm Firefox / Brave", "Firefox & Brave Cache",
                "Dọn cache lướt web của Firefox và Brave an toàn.",
                "Clears cached web assets for Firefox and Brave.",
                "browser", true, false, "firefox|brave", () => new[]
                {
                    Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Cache"),
                    Path.Combine(local, "Mozilla", "Firefox", "Profiles")
                }),

            new("zalo-cache", "Bộ đệm tạm Zalo PC (Cache/GPUCache)", "Zalo PC Temporary Cache",
                "Chỉ dọn Cache/GPUCache tạm — giữ nguyên 100% tin nhắn, ảnh & tệp đã nhận.",
                "Cleans only Zalo render/GPU cache — 100% preserves messages and received files.",
                "office-app", true, false, "Zalo", () => new[]
                {
                    Path.Combine(roaming, "ZaloData", "Cache"),
                    Path.Combine(roaming, "ZaloData", "Code Cache"),
                    Path.Combine(roaming, "ZaloData", "GPUCache")
                }),

            new("capcut-cache", "Bộ đệm dựng video CapCut PC", "CapCut PC Render Cache",
                "Dọn cache xem trước & log tạm — giữ nguyên 100% dự án đang dựng.",
                "Removes temporary preview cache while preserving all editing projects.",
                "office-app", true, false, "CapCut", () => new[]
                {
                    Path.Combine(local, "CapCut", "User Data", "Cache"),
                    Path.Combine(local, "CapCut", "User Data", "Log")
                }),

            new("telegram-cache", "Bộ đệm media tạm Telegram Desktop", "Telegram Desktop Media Cache",
                "Dọn cache ảnh/video tạm trên ổ C — không đăng xuất tài khoản.",
                "Clears local media cache without signing out or touching cloud history.",
                "office-app", true, false, "Telegram", () => new[]
                {
                    Path.Combine(roaming, "Telegram Desktop", "tdata", "user_data", "cache")
                }),

            new("teams-zoom-cache", "Bộ đệm họp trực tuyến Teams & Zoom", "Microsoft Teams & Zoom Cache",
                "Dọn bộ đệm WebView tạm giúp mở Teams/Zoom nhanh và nhẹ ổ C hơn.",
                "Clears temporary WebView caches for smoother online meetings.",
                "office-app", true, false, "ms-teams|Teams|Zoom", () => new[]
                {
                    Path.Combine(roaming, "Microsoft", "Teams", "Cache"),
                    Path.Combine(roaming, "Microsoft", "Teams", "GPUCache"),
                    Path.Combine(roaming, "Zoom", "logs")
                }),

            new("crash-dumps", "Báo cáo lỗi ứng dụng (CrashDumps & WER)", "Crash Dumps & Windows Error Reports",
                "Các bản ghi lỗi cũ khi phần mềm bị đóng đột ngột.",
                "Old crash dump logs generated by Windows Error Reporting.",
                "system", true, false, "", () => new[]
                {
                    Path.Combine(local, "CrashDumps"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER", "ReportQueue")
                }),

            new("minidumps", "Tệp báo lỗi màn hình xanh (Minidumps)", "Windows BSOD Minidumps",
                "Tệp chẩn đoán cũ trong Windows\\Minidump (tích hợp từ HyperLis).",
                "Legacy BSOD crash minidump logs in Windows\\Minidump.",
                "system", true, false, "", () => string.IsNullOrEmpty(winDir) ? Array.Empty<string>() : new[] { Path.Combine(winDir, "Minidump") }),

            new("windows-update-cache", "Bộ đệm tải xuống Windows Update", "Windows Update Download Cache",
                "Tự động tạm dừng wuauserv/bits an toàn trước khi dọn SoftwareDistribution\\Download.",
                "Safely pauses wuauserv/bits before clearing SoftwareDistribution\\Download.",
                "system", false, false, "", () => string.IsNullOrEmpty(winDir) ? Array.Empty<string>() : new[] { Path.Combine(winDir, "SoftwareDistribution", "Download") }),

            new("recycle-bin", "Thùng rác Windows (Mặc định giữ lại)", "Windows Recycle Bin (Kept by Default)",
                "Chỉ dọn khi bạn chủ động đánh dấu để tránh mất tệp vừa xóa nhầm.",
                "Unchecked by default to protect recently deleted personal files.",
                "recycle", false, true, "", () => Array.Empty<string>())
        };
    }

    private static HashSet<string> GetRunningProcessNames()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try { set.Add(p.ProcessName); } catch { } finally { p.Dispose(); }
            }
        }
        catch { }
        return set;
    }

    private static (long Bytes, int Count) MeasureDirectorySafe(string root)
    {
        long bytes = 0;
        int count = 0;
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            try
            {
                var info = new DirectoryInfo(dir);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                foreach (var file in info.EnumerateFiles())
                {
                    try
                    {
                        bytes += file.Length;
                        count++;
                    }
                    catch { }
                }
                foreach (var sub in info.EnumerateDirectories())
                {
                    stack.Push(sub.FullName);
                }
            }
            catch { }
        }
        return (bytes, count);
    }

    private static (long Bytes, int Deleted, int Skipped) DeleteDirectoryContentsSafe(string root)
    {
        long bytes = 0;
        int deleted = 0;
        int skipped = 0;
        var dirs = new List<string>();
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            try
            {
                var di = new DirectoryInfo(current);
                if (di.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                foreach (var fi in di.EnumerateFiles())
                {
                    try
                    {
                        var len = fi.Length;
                        if (fi.IsReadOnly) fi.IsReadOnly = false;
                        fi.Delete();
                        bytes += len;
                        deleted++;
                    }
                    catch
                    {
                        skipped++;
                    }
                }

                foreach (var sub in di.EnumerateDirectories())
                {
                    if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        dirs.Add(sub.FullName);
                        stack.Push(sub.FullName);
                    }
                }
            }
            catch
            {
                skipped++;
            }
        }

        // Clean empty subdirectories bottom-up
        for (int i = dirs.Count - 1; i >= 0; i--)
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(dirs[i]).Any())
                    Directory.Delete(dirs[i], false);
            }
            catch { }
        }

        return (bytes, deleted, skipped);
    }

    [SupportedOSPlatform("windows")]
    private static (long Bytes, int Count) QueryWindowsRecycleBin()
    {
        var info = new SHQUERYRBINFO { cbSize = (uint)Marshal.SizeOf<SHQUERYRBINFO>() };
        int hr = SHQueryRecycleBin(null, ref info);
        return hr == 0 ? (info.i64Size, (int)Math.Min(int.MaxValue, info.i64NumItems)) : (0, 0);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct SHQUERYRBINFO
    {
        public uint cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("Shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint dwFlags);
}
