using System.Security.Cryptography;
using WinCare.Core.Security;
using WinCare.Core.Services;
using Xunit;

namespace WinCare.Tests;

public sealed class SecurityAndSanitizerTests
{
    [Theory]
    [InlineData("VK7JG-NPHTM-C97JM-9MPGT-3V66T", true)]
    [InlineData("VK7JG-NPHTM-C97JM-9MPGT-3V66T & calc.exe", false)]
    [InlineData("XXXXX-XXXXX-XXXXX-XXXXX-XXXXX;whoami", false)]
    [InlineData("12345-67890", false)]
    [InlineData("", false)]
    public void ProductKeyValidation_BlocksCommandInjection(string key, bool expected)
    {
        Assert.Equal(expected, InputValidator.IsValidWindowsProductKey(key));
    }

    [Theory]
    [InlineData("Ethernet", true)]
    [InlineData("Wi-Fi 2", true)]
    [InlineData("Ethernet\" & calc.exe & \"", false)]
    [InlineData("Wi-Fi | powershell -c evil", false)]
    public void AdapterNameValidation_BlocksShellInjection(string name, bool expected)
    {
        Assert.Equal(expected, InputValidator.IsValidAdapterName(name));
    }

    [Theory]
    [InlineData("1.1.1.1", true)]
    [InlineData("github.com", true)]
    [InlineData("1.1.1.1 & whoami", false)]
    [InlineData("8.8.8.8; rm -rf /", false)]
    public void PingHostValidation_BlocksMetacharacters(string host, bool expected)
    {
        Assert.Equal(expected, InputValidator.IsValidPingHost(host));
    }

    [Theory]
    [InlineData("https://github.com/cuongnm221094-a11y/WinCareStudio/releases/download/v1.0.0/app.zip", true)]
    [InlineData("https://objects.githubusercontent.com/pkg/app.zip", true)]
    [InlineData("http://github.com/cuongnm221094-a11y/WinCareStudio/app.zip", false)]
    [InlineData("https://evil-mirror.example.com/app.exe", false)]
    public void UpdateUrlAllowlist_EnforcesHttpsGitHubOnly(string url, bool expected)
    {
        Assert.Equal(expected, InputValidator.IsAllowedUpdateUrl(url));
    }

    [Fact]
    public void ProtectedCoreUwpApps_CannotBeRemoved()
    {
        Assert.True(InputValidator.IsProtectedUwpPackage("Microsoft.WindowsStore"));
        Assert.True(InputValidator.IsProtectedUwpPackage("Microsoft.SecHealthUI"));
        Assert.True(InputValidator.IsProtectedUwpPackage("Microsoft.DesktopAppInstaller"));
        Assert.False(InputValidator.IsProtectedUwpPackage("Microsoft.BingNews"));
    }

    [Fact]
    public void SafePathGuards_BlockSystemDirectoriesAndDocumentsForCleaner()
    {
        Assert.False(InputValidator.IsSafeUserFolderPath("/"));
        Assert.False(InputValidator.IsSafeUserFolderPath("/etc"));
        Assert.False(InputValidator.IsSafeUserFolderPath(@"C:\Windows"));
        Assert.False(InputValidator.IsSafeUserFolderPath(@"C:\Program Files"));
        Assert.False(CleanerService.IsSafeCleanDirectory("/home/user/Documents"));
        Assert.True(CleanerService.IsSafeCleanDirectory("/tmp/wincare_test_clean/cache"));
    }

    [Fact]
    public void ZaloMigrationPreFlight_EnforcesNtfsSpaceAndClosedProcess()
    {
        Assert.False(ZaloMigrationService.ValidateMigrationPreFlight("FAT32", 500_000_000_000, 1_000_000_000, false, out var r1));
        Assert.Contains("NTFS", r1);

        Assert.False(ZaloMigrationService.ValidateMigrationPreFlight("NTFS", 500_000_000_000, 1_000_000_000, true, out var r2));
        Assert.Contains("running", r2);

        Assert.False(ZaloMigrationService.ValidateMigrationPreFlight("NTFS", 500_000_000, 1_000_000_000, false, out var r3));
        Assert.Contains("space", r3);

        Assert.True(ZaloMigrationService.ValidateMigrationPreFlight("NTFS", 50_000_000_000, 2_000_000_000, false, out _));
    }

    [Fact]
    public void UpdateVerifier_ValidatesExactSha256AndRejectsTampering()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"wc_upd_{Guid.NewGuid():N}.bin");
        try
        {
            byte[] payload = "WinCareStudioReleaseBinaryV1"u8.ToArray();
            File.WriteAllBytes(tmp, payload);
            var goodHash = Convert.ToHexString(SHA256.HashData(payload));
            var validUrl = "https://github.com/cuongnm221094-a11y/WinCareStudio/releases/download/v1.0.0/WinCareStudio.zip";

            var ok = UpdateVerifierService.VerifyDownloadedPackage(tmp, validUrl, goodHash);
            Assert.True(ok.Success);

            var badHash = UpdateVerifierService.VerifyDownloadedPackage(tmp, validUrl, new string('A', 64));
            Assert.False(badHash.Success);

            var badUrl = UpdateVerifierService.VerifyDownloadedPackage(tmp, "https://attacker.invalid/pkg.zip", goodHash);
            Assert.False(badUrl.Success);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    [Theory]
    [InlineData("Microsoft.VCRedist.2015+.x64", true)]
    [InlineData("Notepad++.Notepad++", true)]
    [InlineData("UniKey.UniKey", true)]
    [InlineData("lamquangminh.EVKey", true)]
    [InlineData("7zip.7zip & calc.exe", false)]
    [InlineData("bad;whoami", false)]
    public void WingetIdValidation_AllowsPlusIdsAndBlocksInjection(string id, bool expected)
    {
        Assert.Equal(expected, InputValidator.IsValidWingetId(id));
    }

    [Fact]
    public void SoftwareCatalog_HasRichUniqueValidWingetEntries()
    {
        var catalog = ItProToolsService.Catalog;
        Assert.True(catalog.Count >= 70, $"Expected >= 70 apps in catalog, got {catalog.Count}");
        Assert.Equal(catalog.Count, catalog.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(catalog.Count, catalog.Select(p => p.WingetId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(catalog, pkg =>
        {
            Assert.True(InputValidator.IsValidWingetId(pkg.WingetId), $"Invalid WinGet ID: {pkg.WingetId}");
            Assert.StartsWith("https://", pkg.OfficialUrl, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task NetworkDnsScriptsAndCustomValidation_AreSafeAndWellFormed()
    {
        var staticScript = NetworkService.BuildStaticDnsScript("Wi-Fi 2", 14, "1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001", @"C:\Temp\dns.log");
        Assert.Contains("Set-DnsClientServerAddress", staticScript);
        Assert.Contains("$ifIndex = 14", staticScript);
        Assert.Contains("validate=no", staticScript);
        Assert.Contains("Clear-DnsClientCache", staticScript);

        var dhcpScript = NetworkService.BuildDhcpResetScript("Wi-Fi 2", 14, @"C:\Temp\dns.log");
        Assert.Contains("-ResetServerAddresses", dhcpScript);
        Assert.Contains("source=dhcp", dhcpScript);

        var svc = new NetworkService(new AuditLogger(Path.Combine(Path.GetTempPath(), $"wc_net_{Guid.NewGuid():N}")));
        var badIp = await svc.ApplyCustomDnsAsync("Ethernet", "1.1.1.1 & calc.exe", "1.0.0.1");
        Assert.False(badIp.Success);

        var badIp2 = await svc.ApplyCustomDnsAsync("Ethernet", "999.999.1.1", null);
        Assert.False(badIp2.Success);

        if (!OperatingSystem.IsWindows())
        {
            var goodCustom = await svc.ApplyCustomDnsAsync("Ethernet", "1.1.1.1", "1.0.0.1");
            Assert.True(goodCustom.Success);
        }
    }

    [Fact]
    public void WingetSearchParser_ParsesStandardTableOutput()
    {
        const string sample = """
Name                     Id                           Version    Match            Source
------------------------------------------------------------------------------------------
Figma                    Figma.Figma                  124.5.5    Tag: figma       winget
PotPlayer                Daum.PotPlayer               1.7.22398                   winget
Notepad++                Notepad++.Notepad++          8.7.5                       winget
""";
        var parsed = ItProToolsService.ParseWingetSearchOutput(sample);
        Assert.Equal(3, parsed.Count);
        Assert.Equal("Figma.Figma", parsed[0].WingetId);
        Assert.Equal("Daum.PotPlayer", parsed[1].WingetId);
        Assert.Equal("Notepad++.Notepad++", parsed[2].WingetId);
    }

    [Fact]
    public void HudTelemetry_HasExactWin32DwmStructSizeAndClampsSettings()
    {
        // Exact documented Windows SDK dwmapi.h DWM_TIMING_INFO size with Pack=1 is 292 bytes
        Assert.Equal(292, System.Runtime.InteropServices.Marshal.SizeOf<HudTelemetryService.DWM_TIMING_INFO>());

        var normalized = PreferencesStore.NormalizeHud(new WinCare.Core.Models.HudOverlaySettings(
            Enabled: true,
            Position: "invalid-corner",
            Style: "unknown-style",
            BackgroundOpacity: 250,
            Scale: 5.0,
            RefreshIntervalMs: 50));

        Assert.Equal("top-left", normalized.Position);
        Assert.Equal("afterburner", normalized.Style);
        Assert.Equal(95, normalized.BackgroundOpacity);
        Assert.Equal(1.35, normalized.Scale);
        Assert.Equal(250, normalized.RefreshIntervalMs);

        using var hudSvc = new HudTelemetryService();
        var sample = hudSvc.Sample();
        Assert.True(sample.RamTotalGb > 0);
        Assert.InRange(sample.CpuUsagePercent, 0, 100);
        Assert.InRange(sample.GpuUsagePercent, 0, 100);
        Assert.True(sample.DisplayRefreshHz >= 24);
    }
}
