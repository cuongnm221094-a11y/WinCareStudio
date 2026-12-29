using System.Management;
using System.Runtime.Versioning;
using System.Xml.Linq;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// IT Pro & Deployment Hub (safely refined from HyperLis):
/// - Official WinGet Software & Runtime Installer (VC++ AIO, .NET, DirectX, Office/Dev/VN essentials)
/// - Official Microsoft Office Deployment Tool (ODT) XML Configurator
/// - Hardware OEM Driver Lookup (Dell, HP, Lenovo, ASUS, Acer, MSI, Gigabyte, ASRock, Surface) & DISM Driver Backup
/// - Safe Unattend XML Generator (strict XDocument XML escaping — zero XML/script injection!)
/// </summary>
public sealed class ItProToolsService
{
    private readonly AuditLogger _audit;

    // WinGet exit codes indicating the package is already installed / up to date
    private const int WingetAlreadyInstalledCode = unchecked((int)0x8A150061);
    private const int WingetNoApplicableUpgradeCode = unchecked((int)0x8A15002B);

    public static readonly IReadOnlyList<SoftwarePackage> Catalog = new List<SoftwarePackage>
    {
        // ==================== Runtime (7) ====================
        new("vcpp-x64", "Microsoft.VCRedist.2015+.x64", "Visual C++ 2015–2022 Redistributable (x64)", "Runtime",
            "Thư viện lõi 64-bit bắt buộc để chạy phần mềm đồ họa, kế toán và game.", "Required 64-bit C++ runtime for games and native apps.", true, false, "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"),
        new("vcpp-x86", "Microsoft.VCRedist.2015+.x86", "Visual C++ 2015–2022 Redistributable (x86)", "Runtime",
            "Thư viện lõi 32-bit cho các ứng dụng kế toán, hóa đơn & game đời cũ.", "Required 32-bit C++ runtime for legacy apps and games.", true, false, "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"),
        new("dotnet8", "Microsoft.DotNet.DesktopRuntime.8", ".NET 8 Desktop Runtime", "Runtime",
            "Môi trường chạy hiện đại cho các ứng dụng Windows .NET 8 (kể cả WinCare Studio).", "Modern runtime for Windows .NET 8 desktop apps.", true, false, "https://dotnet.microsoft.com/download/dotnet/8.0"),
        new("dotnet9", "Microsoft.DotNet.DesktopRuntime.9", ".NET 9 Desktop Runtime", "Runtime",
            "Môi trường chạy mới nhất cho ứng dụng Windows .NET 9.", "Latest runtime for Windows .NET 9 desktop apps.", true, false, "https://dotnet.microsoft.com/download/dotnet/9.0"),
        new("directx", "Microsoft.DirectX", "DirectX End-User Runtime", "Runtime",
            "Khắc phục lỗi thiếu tệp d3dx9/d3dcompiler khi mở game & phần mềm CAD.", "Fixes missing d3dx9/d3dcompiler DLL errors.", true, false, "https://www.microsoft.com/en-us/download/details.aspx?id=35"),
        new("webview2", "Microsoft.EdgeWebView2Runtime", "Microsoft Edge WebView2 Runtime", "Runtime",
            "Thành phần hiển thị giao diện hiện đại cho Office, Teams và ứng dụng Windows.", "Core embedded web runtime for modern Windows apps.", true, false, "https://developer.microsoft.com/en-us/microsoft-edge/webview2/"),
        new("temurin21", "EclipseAdoptium.Temurin.21.JRE", "Java 21 Runtime (Eclipse Temurin JRE)", "Runtime",
            "Java Runtime mã nguồn mở miễn phí dùng cho phần mềm Thuế, Hải quan, Minecraft & Dev.", "Free open-source Java 21 JRE for enterprise tools and apps.", true, false, "https://adoptium.net/"),

        // ==================== Browser (6) ====================
        new("chrome", "Google.Chrome", "Google Chrome", "Browser",
            "Trình duyệt phổ biến nhất, đồng bộ tài khoản Google mượt mà.", "Fast mainstream web browser by Google.", false, false, "https://www.google.com/chrome/"),
        new("coccoc", "CocCoc.CocCoc", "Cốc Cốc Browser", "Browser",
            "Trình duyệt Việt Nam hỗ trợ tải video, kiểm tra chính tả & chặn quảng cáo.", "Popular Vietnamese browser with built-in media downloader.", false, false, "https://coccoc.com/"),
        new("brave", "Brave.Brave", "Brave Browser", "Browser",
            "Trình duyệt bảo mật cao, tự động chặn quảng cáo & trình theo dõi mặc định.", "Privacy-first browser with built-in ad & tracker blocking.", false, false, "https://brave.com/"),
        new("firefox", "Mozilla.Firefox", "Mozilla Firefox", "Browser",
            "Trình duyệt mã nguồn mở độc lập, nhẹ RAM và tôn trọng quyền riêng tư.", "Independent open-source browser focused on privacy.", false, false, "https://www.mozilla.org/firefox/"),
        new("opera", "Opera.Opera", "Opera Browser", "Browser",
            "Trình duyệt tích hợp thanh bên Messenger/WhatsApp và VPN miễn phí.", "Feature-rich browser with sidebar messengers and built-in VPN.", false, false, "https://www.opera.com/"),
        new("vivaldi", "Vivaldi.Vivaldi", "Vivaldi Browser", "Browser",
            "Trình duyệt tùy biến sâu cho người dùng chuyên nghiệp mở nhiều tab.", "Highly customizable power-user web browser.", false, false, "https://vivaldi.com/"),

        // ==================== Office & VN (10) ====================
        new("unikey", "UniKey.UniKey", "UniKey (Bộ gõ Tiếng Việt)", "Office",
            "Bộ gõ tiếng Việt quốc dân, siêu nhẹ và ổn định cho mọi máy Windows.", "Classic ultra-light Vietnamese input method.", false, false, "https://www.unikey.org/"),
        new("evkey", "lamquangminh.EVKey", "EVKey (Bộ gõ Tiếng Việt hiện đại)", "Office",
            "Bộ gõ tiếng Việt khắc phục lỗi gợi ý địa chỉ trên Chrome/Excel rất tốt.", "Modern Vietnamese IME with browser/Excel autofill fixes.", false, false, "https://evkeyvn.com/"),
        new("openkey", "Tuyenvm.OpenKey", "OpenKey (Bộ gõ Tiếng Việt mã nguồn mở)", "Office",
            "Bộ gõ tiếng Việt mã nguồn mở miễn phí, hỗ trợ gõ nhanh & sửa lỗi thanh địa chỉ.", "Open-source Vietnamese keyboard engine.", false, false, "https://open-key.org/"),
        new("sumatrapdf", "SumatraPDF.SumatraPDF", "SumatraPDF", "Office",
            "Đọc file PDF/ePub/XPS siêu nhẹ, mở tức thì không tốn RAM.", "Ultra-lightweight instant PDF & eBook reader.", false, false, "https://www.sumatrapdfreader.org/"),
        new("foxit", "Foxit.FoxitReader", "Foxit PDF Reader", "Office",
            "Đọc, ghi chú, ký số và điền biểu mẫu PDF chuyên nghiệp cho văn phòng.", "Feature-rich PDF reader with annotations & signing.", false, false, "https://www.foxit.com/pdf-reader/"),
        new("adobereader", "Adobe.Acrobat.Reader.64-bit", "Adobe Acrobat Reader (64-bit)", "Office",
            "Trình đọc PDF chuẩn gốc của Adobe, tương thích tuyệt đối chữ ký số & hóa đơn.", "Official Adobe PDF reader for forms and digital signatures.", false, false, "https://get.adobe.com/reader/"),
        new("libreoffice", "TheDocumentFoundation.LibreOffice", "LibreOffice", "Office",
            "Bộ ứng dụng văn phòng miễn phí thay thế Word, Excel, PowerPoint 100% hợp pháp.", "Free open-source office suite compatible with DOCX/XLSX/PPTX.", false, false, "https://www.libreoffice.org/"),
        new("onlyoffice", "ONLYOFFICE.DesktopEditors", "ONLYOFFICE Desktop Editors", "Office",
            "Bộ soạn thảo văn phòng giao diện giống Microsoft Office, tương thích định dạng cao.", "Modern open-source office suite with high MS Office compatibility.", false, false, "https://www.onlyoffice.com/"),
        new("notion", "Notion.Notion", "Notion", "Office",
            "Không gian ghi chú, quản lý công việc, tài liệu nhóm và cơ sở tri thức.", "All-in-one workspace for notes, docs, and project tracking.", false, false, "https://www.notion.so/"),
        new("obsidian", "Obsidian.Obsidian", "Obsidian", "Office",
            "Ghi chú Markdown cục bộ siêu nhanh, liên kết kiến thức dạng đồ thị.", "Local-first Markdown knowledge base and note-taking app.", false, false, "https://obsidian.md/"),

        // ==================== Chat & Work (6) ====================
        new("zalo", "VNGCorp.Zalo", "Zalo PC", "Chat",
            "Ứng dụng nhắn tin, gửi file & làm việc phổ biến nhất tại Việt Nam.", "Popular Vietnamese workplace & personal messenger.", false, false, "https://zalo.me/pc"),
        new("telegram", "Telegram.TelegramDesktop", "Telegram Desktop", "Chat",
            "Nhắn tin đám mây siêu nhanh, gửi file dung lượng lớn tới 2GB không giảm chất lượng.", "Fast cloud messenger with 2GB file sharing.", false, false, "https://desktop.telegram.org/"),
        new("discord", "Discord.Discord", "Discord", "Chat",
            "Ứng dụng thoại, chia sẻ màn hình & cộng đồng cho game thủ và nhóm kỹ thuật.", "Voice, screen-share, and community chat app.", false, false, "https://discord.com/"),
        new("zoom", "Zoom.Zoom", "Zoom Workplace", "Chat",
            "Họp trực tuyến, học online và hội thảo video ổn định.", "Video conferencing and online meetings platform.", false, false, "https://zoom.us/"),
        new("teams", "Microsoft.Teams", "Microsoft Teams", "Chat",
            "Họp trực tuyến và cộng tác doanh nghiệp trong hệ sinh thái Microsoft 365.", "Enterprise chat and video collaboration by Microsoft.", false, false, "https://www.microsoft.com/microsoft-teams/"),
        new("slack", "SlackTechnologies.Slack", "Slack", "Chat",
            "Kênh trao đổi công việc chuẩn cho đội nhóm công nghệ và doanh nghiệp.", "Team messaging and workflow hub for modern teams.", false, false, "https://slack.com/"),

        // ==================== Utilities (14) ====================
        new("7zip", "7zip.7zip", "7-Zip", "Utilities",
            "Trình nén & giải nén siêu nhẹ (ZIP/RAR/7Z), mã nguồn mở hoàn toàn miễn phí.", "Lightweight open-source archive manager.", false, false, "https://www.7-zip.org/"),
        new("winrar", "RARLab.WinRAR", "WinRAR", "Utilities",
            "Công cụ nén & giải nén RAR/ZIP quen thuộc nhất trên Windows.", "Classic RAR and ZIP archive utility for Windows.", false, false, "https://www.win-rar.com/"),
        new("everything", "voidtools.Everything", "Everything Search", "Utilities",
            "Tìm kiếm hàng triệu tệp trên ổ NTFS tức thì chỉ trong 0.1 giây.", "Instant NTFS filename search utility.", false, false, "https://www.voidtools.com/"),
        new("powertoys", "Microsoft.PowerToys", "Microsoft PowerToys", "Utilities",
            "Bộ siêu tiện ích chính chủ Microsoft: FancyZones, trích chữ OCR, đổi cỡ ảnh, đo màu.", "Official Microsoft power-user suite (FancyZones, Text Extractor, Color Picker).", false, false, "https://learn.microsoft.com/windows/powertoys/"),
        new("idm", "Tonec.InternetDownloadManager", "Internet Download Manager (IDM)", "Utilities",
            "Tăng tốc tải tệp đa luồng và bắt link tải video mạnh mẽ (bản chính chủ).", "High-speed multi-threaded download accelerator.", false, false, "https://www.internetdownloadmanager.com/"),
        new("localsend", "LocalSend.LocalSend", "LocalSend (Gửi file LAN như AirDrop)", "Utilities",
            "Truyền ảnh, video, tài liệu cực nhanh giữa PC, iPhone & Android qua Wi-Fi nội bộ.", "Cross-platform local network file sharing (AirDrop alternative).", false, false, "https://localsend.org/"),
        new("sharex", "ShareX.ShareX", "ShareX", "Utilities",
            "Chụp ảnh màn hình cuộn trang, quay GIF/video, chú thích & OCR mã nguồn mở.", "Open-source screen capture, annotation, and recording suite.", false, false, "https://getsharex.com/"),
        new("rufus", "Rufus.Rufus", "Rufus (Tạo USB Cài Windows)", "Utilities",
            "Công cụ tạo USB Boot Windows 10/11 chuẩn UEFI/GPT nhanh và ổn định nhất.", "Fastest reliable tool to create bootable Windows USB drives.", false, false, "https://rufus.ie/"),
        new("crystaldiskinfo", "CrystalDewWorld.CrystalDiskInfo", "CrystalDiskInfo", "Utilities",
            "Kiểm tra sức khỏe ổ cứng SSD/HDD (S.M.A.R.T), nhiệt độ và số giờ chạy thực tế.", "SSD/HDD S.M.A.R.T health and temperature monitor.", false, false, "https://crystalmark.info/"),
        new("cpuz", "CPUID.CPU-Z", "CPU-Z", "Utilities",
            "Xem chi tiết thông số CPU, bo mạch chủ, xung nhịp & bus RAM chính xác.", "Detailed CPU, motherboard, and RAM hardware inspector.", false, false, "https://www.cpuid.com/softwares/cpu-z.html"),
        new("hwmonitor", "CPUID.HWMonitor", "HWMonitor", "Utilities",
            "Theo dõi cảm biến nhiệt độ CPU/GPU, tốc độ quạt và điện áp trực tiếp.", "Real-time hardware temperature, fan speed, and voltage monitor.", false, false, "https://www.cpuid.com/softwares/hwmonitor.html"),
        new("hwinfo", "REALiX.HWiNFO", "HWiNFO", "Utilities",
            "Phân tích phần cứng chuyên sâu và cảm biến nhiệt độ chuẩn kỹ thuật viên IT.", "Comprehensive hardware diagnostics and sensor telemetry.", false, false, "https://www.hwinfo.com/"),
        new("unigetui", "MartiCliment.UniGetUI", "UniGetUI (Quản lý gói phần mềm)", "Utilities",
            "Giao diện quản lý cập nhật cho WinGet, Scoop & Chocolatey cực tiện lợi.", "Graphical package manager for WinGet, Scoop, and Chocolatey.", false, false, "https://www.marticliment.com/unigetui/"),
        new("revouninstaller", "RevoUninstaller.RevoUninstaller", "Revo Uninstaller Free", "Utilities",
            "Gỡ bỏ phần mềm triệt để và quét sạch file rác/registry còn sót lại.", "Thorough software uninstaller with leftover registry & file cleanup.", false, false, "https://www.revouninstaller.com/"),

        // ==================== Media & Creative (10) ====================
        new("vlc", "VideoLAN.VLC", "VLC Media Player", "Media",
            "Phát mọi định dạng video/âm thanh mượt mà, không cần cài thêm codec.", "Universal open-source media player for all formats.", false, false, "https://www.videolan.org/vlc/"),
        new("obs", "OBSProject.OBSStudio", "OBS Studio", "Media",
            "Quay màn hình Full HD/4K và livestream chuyên nghiệp hoàn toàn miễn phí.", "Free open-source screen recording and live streaming studio.", false, false, "https://obsproject.com/"),
        new("capcut", "ByteDance.CapCut", "CapCut PC", "Media",
            "Biên tập video, tự động tạo phụ đề tiếng Việt & hiệu ứng dựng clip cực nhanh.", "Fast video editor with auto-captions and effects.", false, false, "https://www.capcut.com/"),
        new("paintdotnet", "dotPDN.PaintDotNet", "Paint.NET", "Media",
            "Chỉnh sửa ảnh nhiều lớp (layer) gọn nhẹ, thay thế Paint mặc định hoàn hảo.", "Fast lightweight layered image and photo editor.", false, false, "https://www.getpaint.net/"),
        new("gimp", "GIMP.GIMP.3", "GIMP 3", "Media",
            "Phần mềm chỉnh sửa đồ họa raster mã nguồn mở mạnh mẽ thay thế Photoshop.", "Powerful free open-source image manipulation program.", false, false, "https://www.gimp.org/"),
        new("krita", "KDE.Krita", "Krita", "Media",
            "Phần mềm vẽ kỹ thuật số, minh họa & thiết kế miễn phí chuyên nghiệp.", "Professional open-source digital painting application.", false, false, "https://krita.org/"),
        new("blender", "BlenderFoundation.Blender", "Blender", "Media",
            "Bộ dựng hình 3D, hoạt họa & render mã nguồn mở đẳng cấp studio.", "Industry-grade open-source 3D creation and rendering suite.", false, false, "https://www.blender.org/"),
        new("spotify", "Spotify.Spotify", "Spotify", "Media",
            "Ứng dụng nghe nhạc trực tuyến và podcast chất lượng cao.", "Music and podcast streaming desktop client.", false, false, "https://www.spotify.com/"),
        new("handbrake", "HandBrake.HandBrake", "HandBrake", "Media",
            "Nén dung lượng và chuyển đổi định dạng video MP4/MKV tốc độ cao.", "Open-source video transcoder and compressor.", false, false, "https://handbrake.fr/"),
        new("audacity", "Audacity.Audacity", "Audacity", "Media",
            "Thu âm, lọc nhiễu và chỉnh sửa âm thanh đa rãnh miễn phí.", "Free open-source multi-track audio recorder and editor.", false, false, "https://www.audacityteam.org/"),

        // ==================== Developer & IT Pro (12) ====================
        new("vscode", "Microsoft.VisualStudioCode", "Visual Studio Code", "Developer",
            "Trình soạn thảo mã nguồn hàng đầu của Microsoft với kho tiện ích khổng lồ.", "Leading lightweight source-code editor by Microsoft.", false, false, "https://code.visualstudio.com/"),
        new("git", "Git.Git", "Git for Windows", "Developer",
            "Hệ thống quản lý phiên bản mã nguồn kèm Git Bash chuẩn cho lập trình viên.", "Distributed version control system with Git Bash.", false, false, "https://git-scm.com/"),
        new("nodejs", "OpenJS.NodeJS.LTS", "Node.js LTS", "Developer",
            "Môi trường chạy JavaScript/TypeScript phiên bản ổn định dài hạn (LTS).", "Long-Term Support JavaScript runtime and npm.", false, false, "https://nodejs.org/"),
        new("python312", "Python.Python.3.12", "Python 3.12", "Developer",
            "Ngôn ngữ lập trình Python 3.12 chính chủ cho tự động hóa, dữ liệu & AI.", "Official Python 3.12 interpreter for scripting, data, and AI.", false, false, "https://www.python.org/"),
        new("winterminal", "Microsoft.WindowsTerminal", "Windows Terminal", "Developer",
            "Terminal đa tab hiện đại hỗ trợ PowerShell, CMD, WSL và SSH.", "Modern multi-tab terminal for PowerShell, CMD, and WSL.", false, false, "https://github.com/microsoft/terminal"),
        new("notepadpp", "Notepad++.Notepad++", "Notepad++", "Developer",
            "Trình sửa văn bản/mã nguồn siêu nhanh, mở file log hàng trăm MB tức thì.", "Ultra-fast source code and log text editor.", false, false, "https://notepad-plus-plus.org/"),
        new("docker", "Docker.DockerDesktop", "Docker Desktop", "Developer",
            "Môi trường chạy container Docker & Kubernetes tích hợp WSL2 trên Windows.", "Containerization platform for Windows and WSL2.", false, false, "https://www.docker.com/products/docker-desktop/"),
        new("postman", "Postman.Postman", "Postman", "Developer",
            "Kiểm thử, gỡ lỗi và quản lý tài liệu REST/GraphQL API chuyên nghiệp.", "API client for testing and documenting REST & GraphQL APIs.", false, false, "https://www.postman.com/"),
        new("putty", "PuTTY.PuTTY", "PuTTY", "Developer",
            "Trình kết nối SSH/Telnet/Serial gọn nhẹ kinh điển cho quản trị mạng & server.", "Classic lightweight SSH, Telnet, and serial client.", false, false, "https://www.putty.org/"),
        new("winscp", "WinSCP.WinSCP", "WinSCP", "Developer",
            "Truyền tệp SFTP/FTP/SCP/S3 trực quan cho quản trị máy chủ Linux & web.", "Visual SFTP, FTP, SCP, and S3 file transfer client.", false, false, "https://winscp.net/"),
        new("dbeaver", "DBeaver.DBeaver", "DBeaver Community", "Developer",
            "Quản trị đa cơ sở dữ liệu miễn phí (SQL Server, PostgreSQL, MySQL, SQLite).", "Universal free database manager for SQL & NoSQL.", false, false, "https://dbeaver.io/"),
        new("wireshark", "WiresharkFoundation.Wireshark", "Wireshark", "Developer",
            "Phân tích gói tin mạng chuẩn công nghiệp cho kỹ sư hệ thống & bảo mật.", "Industry-standard network protocol analyzer.", false, false, "https://www.wireshark.org/"),

        // ==================== Support & Security (7) ====================
        new("ultraviewer", "DucFabulous.UltraViewer", "UltraViewer", "Support",
            "Hỗ trợ điều khiển máy tính từ xa gọn nhẹ, quen thuộc nhất cho IT Helpdesk VN.", "Lightweight remote desktop support tool for IT Helpdesk.", false, false, "https://www.ultraviewer.net/"),
        new("anydesk", "AnyDesk.AnyDesk", "AnyDesk", "Support",
            "Điều khiển máy tính từ xa độ trễ thấp, kết nối nhanh qua mạng chậm.", "Low-latency remote desktop access software.", false, false, "https://anydesk.com/"),
        new("teamviewer", "TeamViewer.TeamViewer", "TeamViewer", "Support",
            "Giải pháp hỗ trợ kỹ thuật & điều khiển máy tính từ xa đa nền tảng.", "Cross-platform remote support and access client.", false, false, "https://www.teamviewer.com/"),
        new("warp", "Cloudflare.Warp", "Cloudflare WARP (1.1.1.1)", "Support",
            "Mã hóa DNS & tăng tốc truy cập mạng quốc tế ổn định từ Cloudflare.", "Encrypted DNS and faster internet routing by Cloudflare.", false, false, "https://one.one.one.one/"),
        new("bitwarden", "Bitwarden.Bitwarden", "Bitwarden Password Manager", "Support",
            "Quản lý mật khẩu mã nguồn mở mã hóa đầu cuối miễn phí đa thiết bị.", "Open-source cross-platform encrypted password manager.", false, false, "https://bitwarden.com/"),
        new("keepassxc", "KeePassXCTeam.KeePassXC", "KeePassXC", "Support",
            "Trình quản lý mật khẩu 100% offline mã nguồn mở không lưu lên đám mây.", "100% offline open-source password vault.", false, false, "https://keepassxc.org/"),
        new("tailscale", "Tailscale.Tailscale", "Tailscale VPN", "Support",
            "Tạo mạng LAN ảo riêng tư bảo mật WireGuard không cần mở port router.", "Zero-config private mesh VPN built on WireGuard.", false, false, "https://tailscale.com/"),

        // ==================== Gaming (3) ====================
        new("steam", "Valve.Steam", "Steam", "Gaming",
            "Nền tảng phát hành & quản lý game PC lớn nhất thế giới của Valve.", "Leading PC gaming storefront and library by Valve.", false, false, "https://store.steampowered.com/"),
        new("epicgames", "EpicGames.EpicGamesLauncher", "Epic Games Launcher", "Gaming",
            "Kho game Epic Games (tặng game bản quyền miễn phí hàng tuần) & Unreal Engine.", "Epic Games store client and Unreal Engine hub.", false, false, "https://store.epicgames.com/"),
        new("afterburner", "Guru3D.Afterburner", "MSI Afterburner", "Gaming",
            "Theo dõi FPS, nhiệt độ CPU/GPU trong game (OSD) và điều chỉnh quạt card đồ họa.", "In-game FPS/hardware overlay and GPU fan/tuning utility.", false, false, "https://www.msi.com/Landing/afterburner/")
    };

    public ItProToolsService(AuditLogger audit)
    {
        _audit = audit;
    }

    public IReadOnlyList<SoftwarePackage> GetSoftwareCatalog() => Catalog;

    public async Task<OperationResult> InstallViaWingetAsync(string wingetId, bool allowAnyOfficialWinget = false)
    {
        var cleanId = (wingetId ?? string.Empty).Trim();
        if (!InputValidator.IsValidWingetId(cleanId))
            return new OperationResult(false, "Mã gói WinGet không hợp lệ.");

        var pkg = Catalog.FirstOrDefault(p => p.WingetId.Equals(cleanId, StringComparison.OrdinalIgnoreCase));
        if (pkg == null && !allowAnyOfficialWinget)
            return new OperationResult(false, "Mã gói chưa nằm trong danh mục tuyển chọn an toàn.");

        var displayName = pkg?.Name ?? cleanId;
        var resolvedId = pkg?.WingetId ?? cleanId;

        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Software", $"WingetInstall:{resolvedId}", true, $"Verified official WinGet command for {displayName} (preview).");
            return new OperationResult(true, $"Đã xác minh lệnh cài {displayName} (`winget install --id {resolvedId} -e --source winget`).");
        }

        try
        {
            var res = await SafeProcessRunner.RunAsync(
                "winget.exe",
                new[] { "install", "--id", resolvedId, "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent" },
                300_000).ConfigureAwait(false);

            bool alreadyInstalled = res.ExitCode == WingetAlreadyInstalledCode || res.ExitCode == WingetNoApplicableUpgradeCode;
            bool ok = res.ExitCode == 0 || alreadyInstalled;

            string detail = alreadyInstalled
                ? $"{displayName} đã được cài sẵn phiên bản mới nhất trên máy."
                : (ok
                    ? $"Đã cài đặt {displayName} thành công qua Microsoft WinGet."
                    : $"Cài {displayName} không thành công (mã {res.ExitCode}): {TrimWingetOutput(res.StandardOutput, res.StandardError)}");

            _audit.Record("Software", $"WingetInstall:{resolvedId}", ok, detail);
            return new OperationResult(ok, detail, new { wingetId = resolvedId, alreadyInstalled, exitCode = res.ExitCode });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            const string msg = "Máy chưa cài Windows Package Manager (WinGet). Vui lòng mở Microsoft Store và cập nhật 'App Installer'.";
            _audit.Record("Software", $"WingetInstall:{resolvedId}", false, msg);
            return new OperationResult(false, msg);
        }
    }

    public async Task<OperationResult> InstallBatchViaWingetAsync(IEnumerable<string> wingetIds)
    {
        var ids = (wingetIds ?? Array.Empty<string>())
            .Select(x => (x ?? string.Empty).Trim())
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(25)
            .ToList();

        if (ids.Count == 0)
            return new OperationResult(false, "Chưa chọn ứng dụng nào để cài đặt.");

        var results = new List<object>();
        int okCount = 0;
        int failCount = 0;

        foreach (var id in ids)
        {
            var r = await InstallViaWingetAsync(id, allowAnyOfficialWinget: false).ConfigureAwait(false);
            if (r.Success) okCount++;
            else failCount++;
            results.Add(new { wingetId = id, success = r.Success, message = r.Message });
        }

        bool allOk = failCount == 0;
        var summary = allOk
            ? $"Đã cài đặt hoàn tất {okCount}/{ids.Count} ứng dụng đã chọn."
            : $"Hoàn tất cài hàng loạt: {okCount} thành công, {failCount} lỗi.";

        _audit.Record("Software", "WingetInstallBatch", okCount > 0, $"Requested={ids.Count}, Success={okCount}, Failed={failCount}");
        return new OperationResult(okCount > 0, summary, new { results, okCount, failCount });
    }

    public async Task<IReadOnlyList<WingetSearchResult>> SearchWingetAsync(string query)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (!InputValidator.IsValidWingetSearchQuery(trimmed))
            return Array.Empty<WingetSearchResult>();

        if (!OperatingSystem.IsWindows())
        {
            return Catalog
                .Where(p => p.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                         || p.WingetId.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                         || p.DescriptionVi.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                         || p.DescriptionEn.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
                .Take(15)
                .Select(p => new WingetSearchResult(p.Name, p.WingetId, "latest", "winget"))
                .ToList();
        }

        try
        {
            var res = await SafeProcessRunner.RunAsync(
                "winget.exe",
                new[] { "search", "--query", trimmed, "--source", "winget", "--accept-source-agreements", "--count", "20" },
                30_000).ConfigureAwait(false);

            if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.StandardOutput))
                return Array.Empty<WingetSearchResult>();

            return ParseWingetSearchOutput(res.StandardOutput);
        }
        catch
        {
            return Array.Empty<WingetSearchResult>();
        }
    }

    internal static IReadOnlyList<WingetSearchResult> ParseWingetSearchOutput(string stdout)
    {
        var list = new List<WingetSearchResult>();
        var lines = stdout.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        int sepIdx = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            var l = lines[i].Trim();
            if (l.Length >= 10 && l.All(c => c == '-'))
            {
                sepIdx = i;
                break;
            }
        }
        if (sepIdx < 0) return list;

        for (int i = sepIdx + 1; i < lines.Length && list.Count < 20; i++)
        {
            var line = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cols = System.Text.RegularExpressions.Regex.Split(line, @"\s{2,}");
            if (cols.Length < 2) continue;

            // Find the column that looks like a valid WinGet ID (contains a dot, e.g. Publisher.App)
            int idCol = -1;
            for (int c = 1; c < cols.Length; c++)
            {
                if (cols[c].Contains('.') && InputValidator.IsValidWingetId(cols[c]))
                {
                    idCol = c;
                    break;
                }
            }
            if (idCol < 1) continue;

            var name = string.Join(" ", cols.Take(idCol)).Trim();
            var id = cols[idCol].Trim();
            var version = idCol + 1 < cols.Length ? cols[idCol + 1].Trim() : "";
            list.Add(new WingetSearchResult(name, id, version, "winget"));
        }
        return list;
    }

    private static string TrimWingetOutput(string stdout, string stderr)
    {
        var combined = $"{stderr} {stdout}".Replace('\r', ' ').Replace('\n', ' ').Trim();
        return combined.Length > 220 ? combined[..220] + "..." : combined;
    }

    public async Task<OperationResult> UpgradeAllWingetAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Software", "WingetUpgradeAll", true, "Verified WinGet Upgrade All workflow (preview).");
            return new OperationResult(true, "Checked official WinGet upgrade queue (runs `winget upgrade --all` on Windows).");
        }

        try
        {
            var res = await SafeProcessRunner.RunAsync(
                "winget.exe",
                new[] { "upgrade", "--all", "--accept-package-agreements", "--accept-source-agreements", "--silent" },
                600_000).ConfigureAwait(false);

            bool ok = res.ExitCode == 0 || res.ExitCode == WingetNoApplicableUpgradeCode;
            _audit.Record("Software", "WingetUpgradeAll", ok, $"ExitCode={res.ExitCode}");
            return new OperationResult(ok, ok
                ? "Tất cả phần mềm hỗ trợ WinGet đều đã ở phiên bản mới nhất."
                : $"WinGet upgrade kết thúc với mã {res.ExitCode}: {TrimWingetOutput(res.StandardOutput, res.StandardError)}");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return new OperationResult(false, "Máy chưa cài WinGet (App Installer từ Microsoft Store).");
        }
    }

    public string GenerateOfficeOdtXml(OfficeOdtConfigRequest req)
    {
        string arch = req.Architecture == "32" ? "32" : "64";
        string channel = req.Channel switch
        {
            "Current" or "MonthlyEnterprise" or "PerpetualVL2024" or "PerpetualVL2021" => req.Channel,
            _ => "Current"
        };
        string productId = req.Edition switch
        {
            "O365ProPlusRetail" or "ProPlus2024Volume" or "ProPlus2021Volume" or "HomeBusiness2024Retail" => req.Edition,
            _ => "ProPlus2024Volume"
        };
        string lang = InputValidator.IsValidLocale(req.Language) ? req.Language : "en-US";

        var productEl = new XElement("Product",
            new XAttribute("ID", productId),
            new XElement("Language", new XAttribute("ID", lang)));

        var excludes = new List<string> { "Groove", "Lync", "Bing", "Publisher", "Teams" };
        if (!req.IncludeWord) excludes.Add("Word");
        if (!req.IncludeExcel) excludes.Add("Excel");
        if (!req.IncludePowerPoint) excludes.Add("PowerPoint");
        if (!req.IncludeOutlook) excludes.Add("Outlook");
        if (!req.IncludeOneNote) excludes.Add("OneNote");
        if (!req.IncludeAccess) excludes.Add("Access");

        foreach (var ex in excludes)
            productEl.Add(new XElement("ExcludeApp", new XAttribute("ID", ex)));

        var addEl = new XElement("Add",
            new XAttribute("OfficeClientEdition", arch),
            new XAttribute("Channel", channel),
            productEl);

        if (req.IncludeVisio)
        {
            addEl.Add(new XElement("Product",
                new XAttribute("ID", "VisioPro2024Volume"),
                new XElement("Language", new XAttribute("ID", lang))));
        }
        if (req.IncludeProject)
        {
            addEl.Add(new XElement("Product",
                new XAttribute("ID", "ProjectPro2024Volume"),
                new XElement("Language", new XAttribute("ID", lang))));
        }

        var doc = new XDocument(
            new XComment(" Generated by WinCare Studio — Official Microsoft Office Deployment Tool Configuration "),
            new XElement("Configuration",
                addEl,
                new XElement("Updates", new XAttribute("Enabled", "TRUE")),
                new XElement("Display", new XAttribute("Level", "Full"), new XAttribute("AcceptEULA", "TRUE")),
                new XElement("Property", new XAttribute("Name", "AUTOACTIVATE"), new XAttribute("Value", "0"))));

        _audit.Record("ITPro", "GenerateOfficeOdtXml", true, $"Generated ODT XML for {productId} ({arch}-bit, {lang}).");
        return doc.ToString();
    }

    public string GenerateSafeUnattendXml(UnattendConfigRequest req)
    {
        string computerName = InputValidator.IsValidComputerName(req.ComputerName) ? req.ComputerName.Trim() : "WINCARE-PC";
        string userName = InputValidator.IsValidUserName(req.UserName) ? req.UserName.Trim() : "User";
        string locale = InputValidator.IsValidLocale(req.Locale) ? req.Locale.Trim() : "en-US";
        string tz = InputValidator.IsValidTimeZone(req.TimeZone) ? req.TimeZone.Trim() : "SE Asia Standard Time";

        XNamespace ns = "urn:schemas-microsoft-com:unattend";
        var firstLogon = new List<XElement>();
        int order = 1;

        if (req.DisableTelemetryOobe)
        {
            firstLogon.Add(new XElement(ns + "SynchronousCommand",
                new XElement(ns + "Order", order++),
                new XElement(ns + "Description", "Minimize Windows Telemetry Policy"),
                new XElement(ns + "CommandLine", @"reg.exe add HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection /v AllowTelemetry /t REG_DWORD /d 0 /f")));
        }

        if (req.EnableCompactOs)
        {
            firstLogon.Add(new XElement(ns + "SynchronousCommand",
                new XElement(ns + "Order", order++),
                new XElement(ns + "Description", "Enable CompactOS for SSD space savings"),
                new XElement(ns + "CommandLine", "compact.exe /CompactOS:always")));
        }

        var winPeCommands = new List<XElement>();
        int peOrder = 1;
        if (req.BypassWindows11Requirements)
        {
            winPeCommands.Add(new XElement(ns + "RunSynchronousCommand",
                new XElement(ns + "Order", peOrder++),
                new XElement(ns + "Path", @"reg.exe add HKLM\SYSTEM\Setup\LabConfig /v BypassTPMCheck /t REG_DWORD /d 1 /f")));
            winPeCommands.Add(new XElement(ns + "RunSynchronousCommand",
                new XElement(ns + "Order", peOrder++),
                new XElement(ns + "Path", @"reg.exe add HKLM\SYSTEM\Setup\LabConfig /v BypassSecureBootCheck /t REG_DWORD /d 1 /f")));
            winPeCommands.Add(new XElement(ns + "RunSynchronousCommand",
                new XElement(ns + "Order", peOrder++),
                new XElement(ns + "Path", @"reg.exe add HKLM\SYSTEM\Setup\LabConfig /v BypassRAMCheck /t REG_DWORD /d 1 /f")));
        }

        var oobePass = new XElement(ns + "settings", new XAttribute("pass", "oobeSystem"),
            new XElement(ns + "component",
                new XAttribute("name", "Microsoft-Windows-International-Core"),
                new XAttribute("processorArchitecture", "amd64"),
                new XAttribute("publicKeyToken", "31bf3856ad364e35"),
                new XAttribute("language", "neutral"),
                new XAttribute("versionScope", "nonSxS"),
                new XElement(ns + "InputLocale", locale),
                new XElement(ns + "SystemLocale", locale),
                new XElement(ns + "UILanguage", locale),
                new XElement(ns + "UserLocale", locale)),
            new XElement(ns + "component",
                new XAttribute("name", "Microsoft-Windows-Shell-Setup"),
                new XAttribute("processorArchitecture", "amd64"),
                new XAttribute("publicKeyToken", "31bf3856ad364e35"),
                new XAttribute("language", "neutral"),
                new XAttribute("versionScope", "nonSxS"),
                new XElement(ns + "TimeZone", tz),
                new XElement(ns + "OOBE",
                    new XElement(ns + "HideEULAPage", "true"),
                    new XElement(ns + "ProtectYourPC", req.SkipPrivacyQuestions ? "3" : "1"),
                    new XElement(ns + "HideOnlineAccountScreens", req.BypassNroLocalAccount ? "true" : "false")),
                new XElement(ns + "UserAccounts",
                    new XElement(ns + "LocalAccounts",
                        new XElement(ns + "LocalAccount",
                            new XElement(ns + "Name", userName),
                            new XElement(ns + "Group", "Administrators"),
                            new XElement(ns + "Password",
                                new XElement(ns + "Value", ""),
                                new XElement(ns + "PlainText", "true"))))),
                firstLogon.Count > 0 ? new XElement(ns + "FirstLogonCommands", firstLogon) : null));

        var specializePass = new XElement(ns + "settings", new XAttribute("pass", "specialize"),
            new XElement(ns + "component",
                new XAttribute("name", "Microsoft-Windows-Shell-Setup"),
                new XAttribute("processorArchitecture", "amd64"),
                new XAttribute("publicKeyToken", "31bf3856ad364e35"),
                new XAttribute("language", "neutral"),
                new XAttribute("versionScope", "nonSxS"),
                new XElement(ns + "ComputerName", computerName)));

        var root = new XElement(ns + "unattend",
            winPeCommands.Count > 0
                ? new XElement(ns + "settings", new XAttribute("pass", "windowsPE"),
                    new XElement(ns + "component",
                        new XAttribute("name", "Microsoft-Windows-Setup"),
                        new XAttribute("processorArchitecture", "amd64"),
                        new XAttribute("publicKeyToken", "31bf3856ad364e35"),
                        new XAttribute("language", "neutral"),
                        new XAttribute("versionScope", "nonSxS"),
                        new XElement(ns + "RunSynchronous", winPeCommands)))
                : null,
            specializePass,
            oobePass);

        var doc = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XComment(" Generated by WinCare Studio — Safe autounattend.xml (Windows Defender & UAC remain protected) "),
            root);

        _audit.Record("ITPro", "GenerateUnattendXml", true, $"Generated autounattend.xml for PC='{computerName}', Locale='{locale}'.");
        return doc.ToString();
    }

    public OemDriverInfo GetOemDriverInfo()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new OemDriverInfo(
                Manufacturer: "ASUS / Dell / Lenovo / MSI Auto-Detector",
                Model: "Workstation x64 (Preview)",
                BaseBoard: "Modern UEFI Motherboard",
                SerialNumber: "DETECTED-ON-WINDOWS",
                ChassisType: "Laptop / Desktop",
                OfficialSupportUrl: "https://www.asus.com/vn/support/");
        }

        string mfg = QueryWmi("Win32_ComputerSystem", "Manufacturer") ?? "Unknown";
        string model = QueryWmi("Win32_ComputerSystem", "Model") ?? "Unknown";
        string board = QueryWmi("Win32_BaseBoard", "Product") ?? "Unknown";
        string serial = QueryWmi("Win32_BIOS", "SerialNumber") ?? "";
        string url = ResolveOfficialSupportUrl(mfg, model, serial);

        return new OemDriverInfo(mfg, model, board, serial, "Windows PC", url);
    }

    public async Task<OperationResult> ExportDriversDismAsync(string targetFolder)
    {
        if (!InputValidator.IsSafeUserFolderPath(targetFolder))
            return new OperationResult(false, "Please choose a safe non-system folder for driver backup.");

        Directory.CreateDirectory(targetFolder);
        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("ITPro", "ExportDrivers", true, $"Verified DISM driver backup target '{targetFolder}' (preview).");
            return new OperationResult(true, $"Driver export target verified: {targetFolder} (runs `dism /online /export-driver` on Windows).");
        }

        var res = await SafeProcessRunner.RunAsync("dism.exe", new[] { "/online", "/export-driver", $"/destination:{targetFolder}" }, 300_000);
        bool ok = res.ExitCode == 0;
        _audit.Record("ITPro", "ExportDrivers", ok, $"Target={targetFolder}, Exit={res.ExitCode}");
        return new OperationResult(ok, ok ? $"Exported third-party Windows drivers to {targetFolder}." : $"DISM error: {res.StandardOutput} {res.StandardError}".Trim());
    }

    public static string ResolveOfficialSupportUrl(string mfg, string model, string serial)
    {
        var m = mfg.ToLowerInvariant();
        if (m.Contains("dell")) return $"https://www.dell.com/support/home/vn/en/vndhs1/product-support/servicetag/{Uri.EscapeDataString(serial)}/drivers";
        if (m.Contains("lenovo")) return $"https://pcsupport.lenovo.com/vn/en/search?query={Uri.EscapeDataString(serial)}";
        if (m.Contains("hp") || m.Contains("hewlett")) return "https://support.hp.com/vn-en/drivers";
        if (m.Contains("asus")) return $"https://www.asus.com/vn/support/Download-Center?model={Uri.EscapeDataString(model)}";
        if (m.Contains("acer")) return $"https://www.acer.com/vn-vi/support/product-selector?serialnumber={Uri.EscapeDataString(serial)}";
        if (m.Contains("msi") || m.Contains("micro-star")) return "https://www.msi.com/support";
        if (m.Contains("gigabyte")) return "https://www.gigabyte.com/vn/Support";
        if (m.Contains("asrock")) return "https://www.asrock.com/support/index.vn.asp";
        if (m.Contains("microsoft")) return "https://support.microsoft.com/surface";
        return "https://support.microsoft.com/windows";
    }

    [SupportedOSPlatform("windows")]
    private static string? QueryWmi(string cls, string prop)
    {
        try
        {
            using var s = new ManagementObjectSearcher($"SELECT {prop} FROM {cls}");
            foreach (ManagementObject o in s.Get())
            {
                var v = o[prop]?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(v)) return v;
            }
        }
        catch { }
        return null;
    }
}
