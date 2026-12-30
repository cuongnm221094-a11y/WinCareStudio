using System.Security.Cryptography;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// 100% Local-First Diagnostic Assistant & FAQ Engine.
/// Evaluates live machine state (RAM, disk space, Zalo, printer, update policy) completely offline
/// with zero external telemetry and recommends direct 1-Click remediation actions.
/// </summary>
public sealed class AssistantService
{
    private readonly SystemTelemetryService _telemetry;

    public AssistantService(SystemTelemetryService telemetry)
    {
        _telemetry = telemetry;
    }

    public AssistantReply Ask(string question)
    {
        var q = (question ?? string.Empty).Trim().ToLowerInvariant();
        var snap = _telemetry.GetSnapshot();

        if (ContainsAny(q, "zalo", "ổ c", "o c", "đầy", "day", "dung lượng", "storage", "disk", "full"))
        {
            return new AssistantReply(
                AnswerVi: $"Ổ đĩa chính hiện có {snap.Disks.FirstOrDefault()?.FreeGb ?? 0:F1} GB trống. Nguyên nhân phổ biến nhất gây đầy ổ C tại Việt Nam là dữ liệu Zalo (ZaloData & Zalo Received Files) và tệp tạm trình duyệt. Bạn có thể chuyển toàn bộ Zalo sang ổ D/E bằng cầu nối NTFS Junction (giữ 100% tin nhắn & ảnh) hoặc quét dọn 14 nhóm rác an toàn ngay bên dưới.",
                AnswerEn: $"Your primary volume currently has {snap.Disks.FirstOrDefault()?.FreeGb ?? 0:F1} GB free. The top culprits are Zalo media folders, browser caches, and duplicate downloads. Move Zalo to D:/E: via safe NTFS Junction or run the 14-group deep cleaner below.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:storage:zalo", "Mở Chuyển Zalo sang D/E", "Open Zalo Migrator"),
                    new AssistantQuickAction("nav:storage:cleaner", "Quét Dọn Rác 14 Nhóm", "Scan 14 Junk Groups"),
                    new AssistantQuickAction("nav:storage:duplicates", "Quét Tệp Trùng Lặp", "Find Duplicate Files")
                });
        }

        if (ContainsAny(q, "ram", "lag", "chậm", "cham", "đơ", "do", "treo", "memory", "slow"))
        {
            return new AssistantReply(
                AnswerVi: $"RAM hiện đang dùng {snap.RamUsedGb:F1}/{snap.RamTotalGb:F1} GB ({snap.RamPercent:F0}%), bộ nhớ đệm Standby ~{snap.StandbyRamMb:F0} MB. Bạn có thể bấm Giải phóng RAM ngay (dùng Win32 API gốc, không làm tắt ứng dụng đang mở) và bật Tự cứu RAM 24/7 khi vượt 85%.",
                AnswerEn: $"RAM usage is currently {snap.RamUsedGb:F1}/{snap.RamTotalGb:F1} GB ({snap.RamPercent:F0}%) with ~{snap.StandbyRamMb:F0} MB Standby. Trigger Safe RAM Reclaim (native Win32, keeps open apps safe) and keep 24/7 Auto-Rescue enabled.",
                Actions: new[]
                {
                    new AssistantQuickAction("action:reclaim-ram", "Giải Phóng RAM Ngay", "Reclaim RAM Now"),
                    new AssistantQuickAction("nav:optimize:startup", "Tắt Ứng Dụng Khởi Động Cùng Win", "Manage Startup Apps")
                });
        }

        if (ContainsAny(q, "máy in", "may in", "printer", "0x0000011b", "0x00000709", "709", "11b", "lan"))
        {
            return new AssistantReply(
                AnswerVi: "WinCare Studio sửa lỗi máy in mạng LAN 0x00000709 bằng chính sách RPC Named Pipe chính thức của Microsoft — KHÔNG ghi đè file System32 (spoolsv.exe / win32spl.dll) nên hoàn toàn không gây lỗi PrintNightmare hay hỏng Windows Update. Lỗi 0x0000011b có kèm nút Hoàn tác 1-Click khi máy chủ in đã được vá.",
                AnswerEn: "WinCare Studio fixes LAN printer error 0x00000709 using Microsoft's official RPC Named Pipe policy without replacing signed System32 spooler files. Error 0x0000011b compatibility includes a clear warning and 1-Click Rollback.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:rescue:printer", "Mở Cấp Cứu Máy In LAN", "Open Safe Printer Rescue")
                });
        }

        if (ContainsAny(q, "khóa", "khoa", "mật khẩu", "mat khau", "vault", "lock", "thư mục", "folder", "bảo mật", "encrypt"))
        {
            return new AssistantReply(
                AnswerVi: "Két Khóa Thư Mục của WinCare Studio mã hóa dữ liệu thực sự bằng AES-256-GCM (xác thực chống sửa đổi) + PBKDF2-HMAC-SHA256 (310.000 vòng). Mỗi két đều cấp Mã Khôi Phục Khẩn Cấp WC-RK-... và lưu metadata ngay trong thư mục két nên dù cài lại Windows ổ C, dữ liệu trên ổ D/E/USB vẫn mở khóa bình thường 100%.",
                AnswerEn: "WinCare Folder Vault uses authenticated AES-256-GCM encryption + PBKDF2-HMAC-SHA256 (310,000 iterations) with an independent WC-RK emergency recovery key. Vault containers on D:/E:/USB remain fully recoverable even after reinstalling Windows on C:.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:vault:locker", "Mở Két Khóa AES-256-GCM", "Open AES-256-GCM Vault")
                });
        }

        if (ContainsAny(q, "update", "cập nhật", "cap nhat", "taskbar", "icon", "trắng", "trang", "sfc", "bitlocker"))
        {
            return new AssistantReply(
                AnswerVi: "Phân hệ Cấp Cứu Lỗi Văn Phòng hỗ trợ sửa nhanh 1-Click: khởi động lại Taskbar/Explorer, sửa trắng icon, tự phục hồi tệp hệ thống (SFC + DISM), chặn tự động cập nhật Windows Update thông minh (vẫn tải được Microsoft Store) và sao lưu mã khóa BitLocker chống màn hình xanh.",
                AnswerEn: "The Rescue Hub provides 1-click fixes for frozen Taskbar/Explorer, blank icons, SFC + DISM integrity repair, Smart Windows Update control (keeps Microsoft Store working), and BitLocker Recovery Key backup.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:rescue:office", "Mở Cấp Cứu Văn Phòng", "Open Office Rescue"),
                    new AssistantQuickAction("nav:vault:license", "Sao Lưu Mã BitLocker", "Backup BitLocker Keys")
                });
        }

        if (ContainsAny(q, "driver", "trình điều khiển", "vga", "card màn hình", "sao lưu driver"))
        {
            return new AssistantReply(
                AnswerVi: "Phân hệ Quản Lý Driver Chuyên Nghiệp hỗ trợ quét toàn bộ driver bên thứ ba trong DriverStore, tự phân loại theo thiết bị, phát hiện các bản driver cũ trùng lặp để dọn dẹp an toàn (không dùng /force), cũng như sao lưu DISM và khôi phục 1-Click khi cài lại Windows.",
                AnswerEn: "The Driver Store Manager enumerates third-party packages via pnputil, groups them by device class, detects superseded duplicate versions for safe removal (without /force), and supports 1-click DISM backup & restore.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:itpro:drivers", "Mở Quản Lý Driver", "Open Driver Manager")
                });
        }

        if (ContainsAny(q, "wifi", "wi-fi", "mật khẩu wifi", "qr wifi", "pass wifi", "mạng không dây"))
        {
            return new AssistantReply(
                AnswerVi: "Phân hệ Quản Lý Wi-Fi giúp xem cường độ sóng, tốc độ Rx/Tx hiện tại, xem hoặc sao chép mật khẩu các mạng Wi-Fi đã lưu 100% offline, tạo mã QR cho điện thoại quét kết nối ngay, xuất sao lưu XML và xóa hồ sơ Wi-Fi cũ.",
                AnswerEn: "The Wi-Fi Manager displays live signal & link speed, reveals/copies saved Wi-Fi passwords 100% offline, generates scannable Wi-Fi QR codes, exports XML backups, and forgets stale networks.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:network:wifi", "Mở Quản Lý Wi-Fi & QR", "Open Wi-Fi Manager")
                });
        }

        if (ContainsAny(q, "gỡ", "go phan mem", "uninstall", "xóa phần mềm", "phần mềm đã cài"))
        {
            return new AssistantReply(
                AnswerVi: "Bạn có thể quản lý và gỡ bỏ tất cả phần mềm Win32 đã cài đặt (tìm kiếm nhanh, sắp xếp theo dung lượng/ngày cài, mở thư mục cài đặt và chạy trình gỡ cài đặt gốc an toàn) hoặc gỡ Bloatware UWP theo Preset.",
                AnswerEn: "You can search, sort by size/date, open install directories, and launch official uninstallers for all Win32 programs, or safely debloat UWP apps.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:optimize:programs", "Mở Gỡ Phần Mềm Win32", "Open Win32 Uninstaller"),
                    new AssistantQuickAction("nav:optimize:uwp", "Mở Gỡ Bloatware UWP", "Open UWP Remover")
                });
        }

        if (ContainsAny(q, "test", "kiểm tra phần cứng", "điểm chết", "bàn phím", "chuột", "loa", "micro", "mic", "dimm", "hardware"))
        {
            return new AssistantReply(
                AnswerVi: "Bộ Kiểm Tra Phần Cứng (Hardware Diagnostics) hiển thị chi tiết từng thanh RAM DIMM (DDR/Bus/Hãng), BIOS và tích hợp đầy đủ bài test: điểm chết màn hình toàn màn hình, bàn phím trực quan, chuột 5 nút & Polling Rate (Hz), loa Stereo Trái/Phải và độ nhạy Micro.",
                AnswerEn: "Hardware Diagnostics inspects physical RAM DIMM slots & BIOS and provides interactive Fullscreen Dead-Pixel, ANSI Keyboard, 5-button Mouse/Polling Hz, Stereo Speaker (L/R), and live Microphone tests.",
                Actions: new[]
                {
                    new AssistantQuickAction("nav:rescue:hardware", "Mở Kiểm Tra Phần Cứng", "Open Hardware Diagnostics")
                });
        }

        return new AssistantReply(
            AnswerVi: $"Điểm sức khỏe hiện tại của máy là {snap.HealthScore}/100 (RAM {snap.RamPercent:F0}%, CPU {snap.CpuUsagePercent:F0}%). Bạn có thể hỏi tôi về: Quản lý Driver, mật khẩu & QR Wi-Fi, gỡ phần mềm Win32, kiểm tra phần cứng (điểm chết/phím/chuột/loa), cứu ổ C Zalo, máy in 0x00000709 hoặc Két AES-256!",
            AnswerEn: $"Your system health score is {snap.HealthScore}/100 (RAM {snap.RamPercent:F0}%, CPU {snap.CpuUsagePercent:F0}%). Ask me about Driver Manager, Wi-Fi passwords/QR, Win32 Uninstaller, Hardware Diagnostics, Zalo C: rescue, LAN printer fixes, or AES-256 Vault!",
            Actions: new[]
            {
                new AssistantQuickAction("action:quick-optimize", "Tối Ưu Toàn Diện 1-Click", "1-Click Full Optimize"),
                new AssistantQuickAction("nav:storage:cleaner", "Quét Dọn Rác Sâu", "Deep System Clean")
            });
    }

    private static bool ContainsAny(string text, params string[] terms) =>
        terms.Any(t => text.Contains(t, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Hardened Auto-Updater verifier:
/// Enforces strict HTTPS GitHub domain allowlist + mandatory SHA-256 integrity check
/// and supports 7-day / 1-month / 3-month update snoozing.
/// </summary>
public sealed class UpdateVerifierService
{
    public const string CurrentVersion = "1.3.0";
    private readonly PreferencesStore _prefs;
    private readonly AuditLogger _audit;

    public UpdateVerifierService(PreferencesStore prefs, AuditLogger audit)
    {
        _prefs = prefs;
        _audit = audit;
    }

    public UpdateCheckResult CheckStatus()
    {
        var prefs = _prefs.GetPreferences();
        bool snoozed = prefs.UpdateSnoozedUntil.HasValue && prefs.UpdateSnoozedUntil.Value > DateTimeOffset.UtcNow;

        return new UpdateCheckResult(
            CurrentVersion: CurrentVersion,
            UpdateAvailable: false,
            Snoozed: snoozed,
            SnoozedUntil: snoozed ? prefs.UpdateSnoozedUntil : null,
            Latest: new UpdateManifest(
                Version: CurrentVersion,
                PublishedAt: "2026-12-30",
                ReleaseNotesVi: "WinCare Studio v1.3.0 — Bổ sung 4 phân hệ chuyên sâu: Quản lý Driver Chuyên Nghiệp (sao lưu/khôi phục/dọn bản cũ), Quản lý Wi-Fi & Mã QR chia sẻ offline, Gỡ Phần Mềm Win32 toàn diện & Kiểm Tra Phần Cứng (RAM DIMM, Điểm chết màn hình, Bàn phím, Chuột Hz, Loa Stereo & Micro).",
                ReleaseNotesEn: "WinCare Studio v1.3.0 — Added 4 new modules: Professional Driver Store Manager (backup/restore/clean superseded), Wi-Fi Password & Offline Share QR Manager, Win32 Programs Uninstaller, and Hardware Diagnostics (RAM DIMMs, Dead-Pixel, Keyboard, Mouse Hz, Stereo Audio & Mic).",
                DownloadUrl: "https://github.com/cuongnm221094-a11y/WinCareStudio/releases/latest",
                ExpectedSha256: "0000000000000000000000000000000000000000000000000000000000000000",
                SizeBytes: 0));
    }

    public OperationResult SnoozeUpdates(int days)
    {
        if (days is not (0 or 7 or 30 or 90))
            return new OperationResult(false, "Allowed snooze durations: 0 (clear), 7, 30, or 90 days.");

        DateTimeOffset? until = days == 0 ? null : DateTimeOffset.UtcNow.AddDays(days);
        var current = _prefs.GetPreferences();
        _prefs.SavePreferences(current with { UpdateSnoozedUntil = until });
        _audit.Record("Updater", "Snooze", true, until.HasValue ? $"Snoozed until {until:yyyy-MM-dd}" : "Cleared snooze.");
        return new OperationResult(true, until.HasValue ? $"Update reminders snoozed for {days} days." : "Update notifications re-enabled.", new { snoozedUntil = until });
    }

    public static OperationResult VerifyDownloadedPackage(string filePath, string downloadUrl, string expectedSha256)
    {
        if (!InputValidator.IsAllowedUpdateUrl(downloadUrl))
            return new OperationResult(false, "Blocked untrusted update origin. Only official HTTPS GitHub Releases URLs are permitted.");

        if (!InputValidator.IsValidSha256(expectedSha256))
            return new OperationResult(false, "Invalid SHA-256 manifest digest.");

        if (!File.Exists(filePath))
            return new OperationResult(false, "Downloaded package file does not exist.");

        using var fs = File.OpenRead(filePath);
        var actual = Convert.ToHexString(SHA256.HashData(fs));
        bool match = CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(actual.ToUpperInvariant()),
            System.Text.Encoding.ASCII.GetBytes(expectedSha256.Trim().ToUpperInvariant()));

        return match
            ? new OperationResult(true, "SHA-256 package integrity verified cleanly.", new { sha256 = actual })
            : new OperationResult(false, $"SHA-256 mismatch! Expected {expectedSha256}, computed {actual}. Package rejected.");
    }
}
