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
}
