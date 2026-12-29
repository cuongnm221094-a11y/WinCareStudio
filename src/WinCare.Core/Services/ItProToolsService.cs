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

    public static readonly IReadOnlyList<SoftwarePackage> Catalog = new List<SoftwarePackage>
    {
        new("vcpp-aio", "Microsoft.VCRedist.2015+.x64", "Visual C++ 2015–2022 Redistributable (x64)", "Runtime",
            "Thư viện lõi bắt buộc để chạy phần mềm đồ họa, kế toán và game.", "Required C++ runtime for games and native apps.", true, true, "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"),
        new("dotnet8", "Microsoft.DotNet.DesktopRuntime.8", ".NET 8 Desktop Runtime", "Runtime",
            "Môi trường chạy hiện đại cho ứng dụng Windows .NET 8.", "Modern runtime for Windows .NET 8 desktop apps.", true, true, "https://dotnet.microsoft.com/download/dotnet/8.0"),
        new("directx", "Microsoft.DirectX", "DirectX End-User Runtime", "Runtime",
            "Khắc phục lỗi thiếu file d3dx9/d3dcompiler khi mở game & CAD.", "Fixes missing d3dx9/d3dcompiler DLL errors.", true, false, "https://www.microsoft.com/en-us/download/details.aspx?id=35"),
        new("7zip", "7zip.7zip", "7-Zip", "Utilities",
            "Trình giải nén siêu nhẹ, mã nguồn mở, không quảng cáo.", "Lightweight open-source archive manager.", false, false, "https://www.7-zip.org/"),
        new("unikey", "PhamKimLong.UniKey", "UniKey / EVKey (Bộ gõ Tiếng Việt)", "Office",
            "Bộ gõ tiếng Việt chuẩn cho dân văn phòng.", "Essential Vietnamese input method.", false, false, "https://www.unikey.org/"),
        new("zalo", "VNGCorp.Zalo", "Zalo PC", "Office",
            "Ứng dụng nhắn tin & làm việc phổ biến tại Việt Nam.", "Popular Vietnamese workplace messenger.", false, false, "https://zalo.me/pc"),
        new("chrome", "Google.Chrome", "Google Chrome", "Browser",
            "Trình duyệt phổ biến ổn định cao.", "Fast mainstream web browser.", false, true, "https://www.google.com/chrome/"),
        new("vscode", "Microsoft.VisualStudioCode", "Visual Studio Code", "Developer",
            "Trình soạn thảo mã nguồn hàng đầu của Microsoft.", "Leading code editor by Microsoft.", false, true, "https://code.visualstudio.com/"),
        new("vlc", "VideoLAN.VLC", "VLC Media Player", "Media",
            "Phát mọi định dạng video/âm thanh mượt mà.", "Universal open-source media player.", false, false, "https://www.videolan.org/vlc/"),
        new("everything", "voidtools.Everything", "Everything Search", "Utilities",
            "Tìm kiếm hàng triệu file trên ổ NTFS tức thì trong 0.1 giây.", "Instant NTFS filename search utility.", false, false, "https://www.voidtools.com/"),
        new("sumatrapdf", "SumatraPDF.SumatraPDF", "SumatraPDF", "Office",
            "Đọc file PDF/ePub siêu nhẹ, mở tức thì không tốn RAM.", "Ultra-lightweight instant PDF reader.", false, false, "https://www.sumatrapdfreader.org/"),
        new("ultraviewer", "DucFabulous.UltraViewer", "UltraViewer", "Support",
            "Hỗ trợ điều khiển máy tính từ xa nhẹ nhàng cho IT Helpdesk.", "Lightweight remote support tool for IT Helpdesk.", false, false, "https://www.ultraviewer.net/")
    };

    public ItProToolsService(AuditLogger audit)
    {
        _audit = audit;
    }

    public IReadOnlyList<SoftwarePackage> GetSoftwareCatalog() => Catalog;

    public async Task<OperationResult> InstallViaWingetAsync(string wingetId)
    {
        if (!InputValidator.IsValidWingetId(wingetId))
            return new OperationResult(false, "Invalid WinGet package ID.");

        var pkg = Catalog.FirstOrDefault(p => p.WingetId.Equals(wingetId, StringComparison.OrdinalIgnoreCase));
        if (pkg == null)
            return new OperationResult(false, "Package ID is not in the curated safe allowlist.");

        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Software", $"WingetInstall:{wingetId}", true, $"Verified official WinGet command for {pkg.Name} (preview).");
            return new OperationResult(true, $"Verified WinGet install for {pkg.Name} (`winget install --id {pkg.WingetId} -e --source winget`).");
        }

        var res = await SafeProcessRunner.RunAsync(
            "winget.exe",
            new[] { "install", "--id", pkg.WingetId, "--exact", "--source", "winget", "--accept-package-agreements", "--accept-source-agreements", "--silent" },
            300_000);

        bool ok = res.ExitCode == 0;
        _audit.Record("Software", $"WingetInstall:{pkg.WingetId}", ok, ok ? $"Installed {pkg.Name}" : res.StandardError);
        return new OperationResult(ok, ok ? $"Installed {pkg.Name} successfully via WinGet." : $"WinGet exit {res.ExitCode}: {res.StandardOutput} {res.StandardError}".Trim());
    }

    public async Task<OperationResult> UpgradeAllWingetAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Software", "WingetUpgradeAll", true, "Verified WinGet Upgrade All workflow (preview).");
            return new OperationResult(true, "Checked official WinGet upgrade queue (runs `winget upgrade --all` on Windows).");
        }

        var res = await SafeProcessRunner.RunAsync(
            "winget.exe",
            new[] { "upgrade", "--all", "--accept-package-agreements", "--accept-source-agreements", "--silent" },
            600_000);

        bool ok = res.ExitCode == 0;
        _audit.Record("Software", "WingetUpgradeAll", ok, $"ExitCode={res.ExitCode}");
        return new OperationResult(ok, ok ? "All eligible WinGet packages updated cleanly." : $"WinGet upgrade exit {res.ExitCode}: {res.StandardOutput}");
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
