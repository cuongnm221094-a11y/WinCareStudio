using System.Net;
using System.Text.RegularExpressions;

namespace WinCare.Core.Security;

/// <summary>
/// Strict input validation and allowlist checks to eliminate command injection,
/// path traversal, unsafe system directory operations, and untrusted update URLs.
/// </summary>
public static partial class InputValidator
{
    private static readonly HashSet<string> AllowedUpdateHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "raw.githubusercontent.com"
    };

    private static readonly string[] ProtectedSystemPathFragments =
    {
        @"\windows",
        @"\program files",
        @"\program files (x86)",
        @"\programdata\microsoft",
        @"\$recycle.bin",
        @"\system volume information",
        @"\recovery",
        @"\boot"
    };

    private static readonly HashSet<string> ProtectedUwpPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.WindowsStore",
        "Microsoft.DesktopAppInstaller",
        "Microsoft.StorePurchaseApp",
        "Microsoft.SecHealthUI",
        "Microsoft.Windows.SecHealthUI",
        "Microsoft.VCLibs",
        "Microsoft.UI.Xaml",
        "Microsoft.NET.Native",
        "Microsoft.WindowsTerminal",
        "Microsoft.WindowsCalculator",
        "Microsoft.WindowsNotepad",
        "Microsoft.Windows.Photos",
        "Microsoft.Windows.ShellExperienceHost",
        "Microsoft.Windows.StartMenuExperienceHost",
        "Microsoft.AAD.BrokerPlugin",
        "Microsoft.AccountsControl",
        "Windows.CBSPreview"
    };

    [GeneratedRegex(@"^[A-HJ-NP-TV-Z2-9]{5}(-[A-HJ-NP-TV-Z2-9]{5}){4}$", RegexOptions.Compiled)]
    private static partial Regex ProductKeyRegex();

    [GeneratedRegex(@"^[A-Za-z0-9._+\-]{1,128}$", RegexOptions.Compiled)]
    private static partial Regex WingetIdRegex();

    [GeneratedRegex(@"^[\p{L}\p{N}\s._+\-()\[\]#/]{1,128}$", RegexOptions.Compiled)]
    private static partial Regex SafeAdapterNameRegex();

    [GeneratedRegex(@"^[\p{L}\p{N}\s._+\-]{2,80}$", RegexOptions.Compiled)]
    private static partial Regex WingetSearchQueryRegex();

    [GeneratedRegex(@"^[A-Za-z0-9.\-]{1,253}$", RegexOptions.Compiled)]
    private static partial Regex HostnameRegex();

    [GeneratedRegex(@"^[a-fA-F0-9]{64}$", RegexOptions.Compiled)]
    private static partial Regex Sha256Regex();

    [GeneratedRegex(@"^[A-Za-z0-9\-_]{1,15}$", RegexOptions.Compiled)]
    private static partial Regex NetBiosNameRegex();

    [GeneratedRegex(@"^[A-Za-z0-9._\-\s]{1,32}$", RegexOptions.Compiled)]
    private static partial Regex SafeUserNameRegex();

    [GeneratedRegex(@"^[a-z]{2}-[A-Z]{2}$", RegexOptions.Compiled)]
    private static partial Regex LocaleRegex();

    [GeneratedRegex(@"^[A-Za-z0-9\s\+\-/_()]{1,64}$", RegexOptions.Compiled)]
    private static partial Regex TimeZoneRegex();

    public static bool IsValidWindowsProductKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && ProductKeyRegex().IsMatch(key.Trim().ToUpperInvariant());

    public static bool IsValidWingetId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && !ContainsShellMetacharacters(id) && WingetIdRegex().IsMatch(id.Trim());

    public static bool IsValidWingetSearchQuery(string? query) =>
        !string.IsNullOrWhiteSpace(query) && !ContainsShellMetacharacters(query) && WingetSearchQueryRegex().IsMatch(query.Trim());

    public static bool IsValidAdapterName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && !ContainsShellMetacharacters(name)
        && SafeAdapterNameRegex().IsMatch(name.Trim());

    public static bool IsValidIpAddress(string? ip) =>
        !string.IsNullOrWhiteSpace(ip) && IPAddress.TryParse(ip.Trim(), out _);

    public static bool IsValidPingHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return false;
        var trimmed = host.Trim();
        if (ContainsShellMetacharacters(trimmed)) return false;
        if (IPAddress.TryParse(trimmed, out _)) return true;
        return HostnameRegex().IsMatch(trimmed) && !trimmed.StartsWith('-') && !trimmed.EndsWith('-');
    }

    public static bool IsValidSha256(string? hash) =>
        !string.IsNullOrWhiteSpace(hash) && Sha256Regex().IsMatch(hash.Trim());

    public static bool IsAllowedUpdateUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        return AllowedUpdateHosts.Contains(uri.Host);
    }

    public static bool ContainsShellMetacharacters(string? input)
    {
        if (string.IsNullOrEmpty(input)) return false;
        ReadOnlySpan<char> forbidden = "&|;<>`$\r\n\0'\"%^!";
        foreach (var ch in input)
        {
            if (forbidden.Contains(ch)) return true;
        }
        return false;
    }

    public static bool IsSafeUserFolderPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (path.Contains('\0') || path.Contains('\r') || path.Contains('\n')) return false;

        try
        {
            var trimmed = path.Trim();
            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                              root?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                              StringComparison.OrdinalIgnoreCase))
            {
                // Never allow vaulting or mass-deleting a drive root like C:\ or /
                return false;
            }

            var normalized = full.Replace('/', '\\').ToLowerInvariant().TrimEnd('\\');
            var rawUnix = trimmed.Replace('\\', '/').TrimEnd('/');
            string[] unixSystemRoots = { "/bin", "/sbin", "/usr", "/etc", "/var", "/sys", "/proc", "/boot", "/dev" };
            foreach (var uroot in unixSystemRoots)
            {
                var urootBackslash = uroot.Replace('/', '\\');
                if (rawUnix.Equals(uroot, StringComparison.OrdinalIgnoreCase) ||
                    rawUnix.StartsWith(uroot + "/", StringComparison.OrdinalIgnoreCase) ||
                    normalized.Equals(urootBackslash, StringComparison.OrdinalIgnoreCase) ||
                    normalized.StartsWith(urootBackslash + "\\", StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            foreach (var fragment in ProtectedSystemPathFragments)
            {
                if (normalized.EndsWith(fragment, StringComparison.OrdinalIgnoreCase) ||
                    normalized.Contains(fragment + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsProtectedUwpPackage(string packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName)) return true;
        foreach (var protectedPrefix in ProtectedUwpPackages)
        {
            if (packageName.StartsWith(protectedPrefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    [GeneratedRegex(@"^oem[0-9]{1,5}\.inf$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex PublishedInfRegex();

    public static bool IsValidPublishedInfName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && PublishedInfRegex().IsMatch(name.Trim());

    public static bool IsValidWifiProfileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        if (trimmed.Length is < 1 or > 64) return false;
        foreach (var ch in trimmed)
        {
            if (char.IsControl(ch)) return false;
        }
        return true;
    }

    public static bool IsValidComputerName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && NetBiosNameRegex().IsMatch(name.Trim());

    public static bool IsValidUserName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && !ContainsShellMetacharacters(name) && SafeUserNameRegex().IsMatch(name.Trim());

    public static bool IsValidLocale(string? locale) =>
        !string.IsNullOrWhiteSpace(locale) && LocaleRegex().IsMatch(locale.Trim());

    public static bool IsValidTimeZone(string? tz) =>
        !string.IsNullOrWhiteSpace(tz) && !ContainsShellMetacharacters(tz) && TimeZoneRegex().IsMatch(tz.Trim());
}
