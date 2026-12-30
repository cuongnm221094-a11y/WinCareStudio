# WinCare Studio v1.3.0

**Bộ công cụ Chăm sóc Windows, Overlay HUD (CPU/GPU/RAM/FPS), Bảo mật Két AES-256-GCM, Cứu ổ C Zalo, Quản Lý Driver, Wi-Fi QR, Gỡ Phần Mềm Win32 & Kiểm Tra Phần Cứng — Kiến trúc viết mới hoàn toàn và rà soát bảo mật nghiêm ngặt.**

## Kiến Trúc & Công Nghệ
- **Core Engine (`src/WinCare.Core`)**: `.NET 8` C#, thực thi 100% cục bộ, `SafeProcessRunner` dùng duy nhất `ArgumentList` (triệt tiêu 100% lỗi Command Injection) kèm tự nâng quyền UAC an toàn khi cần thao tác quản trị mạng/driver.
- **Windows Desktop Shell (`src/WinCare.Desktop`)**: Native Windows x64 GUI (`WinForms + Microsoft.Web.WebView2`), giao tiếp qua **IPC `WebMessageReceived` (0 cổng mạng TCP mở trên Windows)**, Khay hệ thống mở < 0.02s, Tự cứu RAM 24/7 bằng Win32 API gốc và **Bảng Overlay HUD 32-bit ARGB nổi trên mọi ứng dụng** (`Ctrl+Shift+O`, 0% tiêm DLL).
- **Frontend UI (`src/ui`)**: HTML5 / CSS3 / ES2022 thuần tốc độ tức thì, **8 giao diện thiết kế cao cấp**, **Song ngữ Việt / Anh**, biểu đồ Canvas HiDPI (Health Gauge, CPU/RAM Sparklines, Squarified Treemap tương tác, Live Ping Oscilloscope), mã hóa QR ISO/IEC 18004 100% offline, phím tắt `Ctrl+K` Command Palette và Nhật ký kiểm toán (Audit Drawer).

## 8 Phân Hệ Chính
1. **Tổng Quan, Overlay HUD & RAM 24/7**: Chấm điểm sức khỏe `/100`, **Bảng Theo Dõi Overlay HUD kiểu MSI Afterburner** (CPU `GetSystemTimes`, GPU `nvml.dll`/WinGPU, RAM, FPS & Frametime graph qua DXGI ETW / DWM — 3 giao diện, 4 góc/kéo thả, xuyên chuột, phím tắt toàn cục `Ctrl+Shift+O`), Tối ưu 1-Click, Tự cứu RAM gốc Win32, Theo dõi Pin/GPU/Nguồn & Chống mòn SSD.
2. **Dọn Rác, Ổ Đĩa & Zalo**: Dọn sâu 14 nhóm an toàn (tự bảo vệ app đang mở, mặc định giữ Thùng rác), Chuyển trọn bộ Zalo C: → D:/E: giao dịch 5 bước qua NTFS Junction, Phân tích ổ đĩa Squarified Treemap & Quét trùng lặp 3-Stage SHA-256.
3. **Két AES-256-GCM & Bản Quyền**: Mã hóa thư mục xác thực AES-256-GCM + PBKDF2-HMAC-SHA256 (310.000 vòng) + Mã khôi phục `WC-RK-...` sống sót sau khi cài lại Win; Bản quyền chính hãng (`slmgr` đã vá regex) & Sao lưu BitLocker.
4. **Tối Ưu, Startup & Gỡ App**: 12 tinh chỉnh an toàn có thể hoàn tác (không tắt Defender/SmartScreen/UAC), Quản lý Khởi động StartupApproved + sao lưu JSON, **Gỡ Bỏ Phần Mềm Win32 (HKLM64/HKLM32/HKCU & MSI)** an toàn qua lệnh gỡ gốc đã xác thực & Gỡ Bloatware UWP có lớp bảo vệ lõi Windows.
5. **Cấp Cứu, Máy In & Test Phần Cứng**: Cứu đơ Taskbar/Explorer, Icon trắng, SFC + DISM, sửa lỗi máy in `0x00000709` bằng chính sách RPC chính thức của Microsoft (**không thay thế file System32**), kiểm soát Windows Update thông minh, và **Bộ Kiểm Tra Phần Cứng Toàn Diện** (chi tiết từng thanh RAM DIMM/DDR/Bus, Test điểm chết màn hình toàn màn hình, Test Bàn phím ANSI trực quan, Test Chuột 5 nút & Polling Rate Hz, Test Loa Stereo Trái/Phải & Micro).
6. **Mạng, Wi-Fi & DNS**: Tự ưu tiên card mạng đang có Internet, cảnh báo card không có Gateway/APIPA, đổi nhanh DNS (Cloudflare, Google, Quad9, AdGuard, OpenDNS, DHCP) + DNS IPv4 tùy chỉnh tự nâng quyền UAC 1 lần, biểu đồ Ping & Jitter trực tiếp, Reset DNS/Winsock, và **Quản Lý Wi-Fi** (tín hiệu/tốc độ sóng hiện tại, xem/sao chép mật khẩu Wi-Fi đã lưu 100% offline, tạo **mã QR chia sẻ Wi-Fi offline**, sao lưu XML & xóa hồ sơ cũ).
7. **Kho App, Driver & IT Pro**: Kho **75 ứng dụng & Runtime WinGet chính chủ** (9 danh mục, bộ lọc tìm nhanh, 3 gói cài nhanh 1-Click, chọn cài hàng loạt theo tiến độ thực & tìm trực tiếp 10.000+ phần mềm trên Microsoft WinGet), **Quản Lý Driver Chuyên Nghiệp** (liệt kê & phân nhóm DriverStore theo Class GUID, tính dung lượng thực, tự phát hiện bản driver cũ trùng lặp, sao lưu DISM, khôi phục & xóa an toàn không `/force`), Trình tạo XML Microsoft Office ODT, Tra cứu Driver OEM & Unattend XML Studio an toàn.
8. **Trợ Lý Cục Bộ, 8 Giao Diện & Cập Nhật**: Trợ lý chẩn đoán 100% offline kèm nút sửa 1-Click, 8 giao diện thiết kế, Cập nhật xác thực SHA-256 + trì hoãn 7/30/90 ngày.

## Lệnh Build & Kiểm Thử
```bash
# Chạy toàn bộ bộ kiểm thử bảo mật, DNS, WinGet & mã hóa
dotnet test

# Build bản phát hành Windows 10/11 (x64)
dotnet publish src/WinCare.Desktop/WinCare.Desktop.csproj -c Release -r win-x64 --self-contained false -o dist/win-x64

# Chạy máy chủ xem trước giao diện đa nền tảng (Linux / macOS / Windows)
dotnet run --project src/WinCare.PreviewServer/WinCare.PreviewServer.csproj
```

## Tác Giả & Ủng Hộ Dự Án (Author & Donate)
- **Tác giả:** **CuongPBM**
- **Giới thiệu:** *"Xin chào, mình là Cường. Mình làm nội dung chia sẻ sách trên YouTube, TikTok, và thỉnh thoảng tìm tòi vọc vạch vài phần mềm nhỏ để phục vụ cho nhu cầu công việc."*
- **Website:** https://cuongpbm.com/
- **GitHub:** https://github.com/cuongnm221094-a11y

Nếu **WinCare Studio** hữu ích cho bạn, bạn có thể mời mình một ly cà phê để tiếp thêm động lực duy trì và cập nhật phần mềm hoàn toàn miễn phí:

- **Ngân hàng:** Vietcombank (VCB)
- **Số tài khoản:** `1017851916`
- **Nội dung chuyển khoản:** `Ung ho WinCare Studio`

<p align="left">
  <img src="docs/vietqr-donate.png" alt="VietQR Donate - Vietcombank 1017851916 - CuongPBM" width="260" />
</p>

