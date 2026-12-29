export const THEMES = [
  { id: "obsidian-slate",  nameVi: "Obsidian Slate (Mặc định)", nameEn: "Obsidian Slate (Default)",  light: false, bg: "#0B0F14", surface: "#141B24", accent: "#2F9BFF" },
  { id: "alabaster-light", nameVi: "Sáng Thanh Lịch (Daylight)", nameEn: "Alabaster Daylight",       light: true,  bg: "#F4F6F9", surface: "#FFFFFF", accent: "#0E6CE8" },
  { id: "sage-mint",       nameVi: "Xanh Bạc Hà Dịu Mắt",        nameEn: "Sage Mint Botanical",      light: true,  bg: "#EDF6F2", surface: "#FFFFFF", accent: "#0D9488" },
  { id: "warm-sand",       nameVi: "Hoàng Hôn Ấm Áp",            nameEn: "Warm Sand Editorial",      light: true,  bg: "#F6F1E9", surface: "#FFFDF9", accent: "#C85D25" },
  { id: "rose-quartz",     nameVi: "Hồng Phấn Pastel",           nameEn: "Rose Quartz Pearl",        light: true,  bg: "#FBF2F5", surface: "#FFFFFF", accent: "#C93B6B" },
  { id: "royal-brass",     nameVi: "Hoàng Gia Ánh Kim 24K",      nameEn: "Royal Brass 24K",          light: false, bg: "#100F0D", surface: "#1C1915", accent: "#D4A843" },
  { id: "nordic-frost",    nameVi: "Băng Bắc Cực (Nordic)",      nameEn: "Nordic Frost Steel",       light: false, bg: "#0B121D", surface: "#152134", accent: "#38BDF8" },
  { id: "deep-ocean",      nameVi: "Đại Dương Sâu (Deep Teal)",  nameEn: "Deep Ocean Teal",          light: false, bg: "#071318", surface: "#10232B", accent: "#14B8A6" }
];

export const DICT = {
  vi: {
    brandSubtitle: "Care • AES-256 Vault • IT Pro",
    quickSearch: "Tìm nhanh công cụ...",
    navGroupCare: "Chăm sóc & Lưu trữ",
    navGroupSystem: "Hệ thống & Kỹ thuật",
    navDashboard: "Tổng Quan & RAM",
    navStorage: "Dọn Rác, Ổ Đĩa & Zalo",
    navVault: "Két AES-256 & Bản Quyền",
    navOptimize: "Tối Ưu, Startup & UWP",
    navRescue: "Cấp Cứu Lỗi & Máy In",
    navNetwork: "Mạng, DNS & Ping",
    navItPro: "Kho App & Triển Khai IT",
    navAssistant: "Trợ Lý, Theme & Cài Đặt",
    guardRam: "RAM 24/7",
    guardMode: "Môi trường",
    createRestorePoint: "Tạo Điểm Khôi Phục",
    authorDonateBtn: "Tác Giả & Ủng Hộ",
    donateModalTitle: "Thông Tin Tác Giả & Ủng Hộ Dự Án",
    donateModalSub: "Quét mã VietQR chuẩn NAPAS 247 (100% offline) hoặc sao chép số tài khoản Vietcombank",
    auditLog: "Nhật ký",
    themeBtn: "Giao diện",
    quickOptimizeBtn: "Tối Ưu 1-Click",
    auditDrawerTitle: "Nhật Ký Kiểm Toán Hệ Thống",
    auditDrawerSub: "Mọi thao tác hệ thống đều minh bạch 100% cục bộ",
    routes: {
      dashboard: ["Tổng Quan Sức Khỏe & RAM 24/7", "Theo dõi phần cứng thời gian thực, tự cứu RAM an toàn & chống mòn SSD"],
      storage:   ["Dọn Rác Sâu, Ổ Đĩa Treemap & Cứu Ổ C Zalo", "Dọn 14 nhóm an toàn, chuyển Zalo bằng NTFS Junction & dò trùng lặp 3 tầng"],
      vault:     ["Két Khóa AES-256-GCM & Bản Quyền Chính Hãng", "Mã hóa thư mục xác thực + Mã khôi phục khẩn cấp & Sao lưu BitLocker"],
      optimize:  ["Tối Ưu Windows, Startup & Gỡ Bloatware UWP", "Tinh chỉnh hiệu năng đã kiểm duyệt bảo mật — không tắt SmartScreen/Defender/UAC"],
      rescue:    ["Cấp Cứu Lỗi Văn Phòng, Máy In LAN & Update", "Sửa lỗi 0x00000709 chuẩn Microsoft (không thay System32), cứu Taskbar & SFC/DISM"],
      network:   ["Mạng, Đổi DNS Nhanh & Biểu Đồ Ping Thực Tế", "Thông số card mạng, chuyển DNS an toàn (ArgumentList) & đo jitter trực tiếp"],
      itpro:     ["Kho Phần Mềm WinGet & Công Cụ Triển Khai IT", "Cài nhanh Runtime/App chính chủ, cấu hình Office ODT, Driver OEM & Unattend XML"],
      assistant: ["Trợ Lý Chẩn Đoán Cục Bộ, 8 Giao Diện & Tác Giả", "100% offline • 8 bộ giao diện chuẩn thiết kế • Cập nhật xác thực SHA-256 & Ủng hộ dự án"]
    }
  },
  en: {
    brandSubtitle: "Care • AES-256 Vault • IT Pro",
    quickSearch: "Quick jump to tool...",
    navGroupCare: "Care & Storage",
    navGroupSystem: "System & Engineering",
    navDashboard: "Overview & 24/7 RAM",
    navStorage: "Cleaner, Disk & Zalo",
    navVault: "AES-256 Vault & License",
    navOptimize: "Tweaks, Startup & UWP",
    navRescue: "Office Rescue & Printer",
    navNetwork: "Network, DNS & Ping",
    navItPro: "App Hub & IT Pro Tools",
    navAssistant: "Assistant, Themes & About",
    guardRam: "24/7 RAM",
    guardMode: "Runtime",
    createRestorePoint: "Create Restore Point",
    authorDonateBtn: "Author & Donate",
    donateModalTitle: "Author Info & Support the Project",
    donateModalSub: "Scan the 100% offline NAPAS 247 VietQR code or copy the Vietcombank account number",
    auditLog: "Audit Log",
    themeBtn: "Theme",
    quickOptimizeBtn: "1-Click Optimize",
    auditDrawerTitle: "Local Security Audit Log",
    auditDrawerSub: "Every system change is transparently recorded locally",
    routes: {
      dashboard: ["System Health & 24/7 Smart RAM", "Real-time hardware telemetry, native Win32 RAM reclaim & SSD wear guard"],
      storage:   ["Deep Cleaner, Treemap & Zalo Migration", "14 safe junk groups, transactional Zalo NTFS Junction & 3-Stage duplicate finder"],
      vault:     ["AES-256-GCM Vault & Genuine Licensing", "Authenticated folder encryption with WC-RK recovery key & BitLocker backup"],
      optimize:  ["Safe Windows Tweaks, Startup & UWP Debloat", "Security-audited optimizations — never disables Defender, SmartScreen, or UAC"],
      rescue:    ["Office Rescue, Safe LAN Printer & Update", "Microsoft-policy 0x00000709 fix (no System32 tampering), Taskbar & SFC/DISM"],
      network:   ["Network Adapters, DNS Switcher & Live Ping", "Zero-injection DNS switching, live latency oscilloscope & stack reset"],
      itpro:     ["WinGet Software Hub & IT Deployment Tools", "Official runtimes/apps, Microsoft Office ODT XML, OEM drivers & Unattend XML"],
      assistant: ["Local Diagnostic Assistant, Themes & About", "100% offline diagnostics • 8 curated themes • SHA-256 updates & Author Donate"]
    }
  }
};

export function formatBytes(bytes) {
  if (!bytes || bytes <= 0) return "0 B";
  const units = ["B", "KB", "MB", "GB", "TB"];
  let idx = 0;
  let val = Number(bytes);
  while (val >= 1024 && idx < units.length - 1) {
    val /= 1024;
    idx++;
  }
  return `${val.toFixed(idx >= 2 ? 2 : 0)} ${units[idx]}`;
}

export function escapeHtml(str) {
  return String(str ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}
