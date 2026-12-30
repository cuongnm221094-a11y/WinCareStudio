using System.Globalization;
using System.Text.RegularExpressions;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Windows Wi-Fi Profile & Interface Manager powered by official netsh.exe wlan via strict ArgumentList.
/// Displays live Wi-Fi signal/channel/speed, reveals saved passwords locally (100% offline),
/// exports profile backups, and removes stale Wi-Fi profiles cleanly.
/// </summary>
public sealed class WifiManagerService
{
    private readonly AuditLogger _audit;
    private readonly List<WifiProfileInfo> _previewProfiles;

    public WifiManagerService(AuditLogger audit)
    {
        _audit = audit;
        _previewProfiles = BuildPreviewProfiles();
    }

    public async Task<WifiOverviewReport> GetWifiOverviewAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            var active = new WifiInterfaceInfo(
                Connected: true,
                Ssid: "CuongPBM_5G",
                Bssid: "a4:2b:b0:7c:11:90",
                RadioType: "802.11ax (Wi-Fi 6)",
                Authentication: "WPA2-Personal",
                Cipher: "CCMP",
                Channel: 149,
                SignalPercent: 92,
                ReceiveRateMbps: 866.7,
                TransmitRateMbps: 866.7,
                AdapterName: "Wi-Fi (Intel Wi-Fi 6 AX201)");
            return new WifiOverviewReport(active, _previewProfiles.ToList());
        }

        var iface = await ReadActiveInterfaceAsync(ct).ConfigureAwait(false);
        var names = await ReadSavedProfileNamesAsync(ct).ConfigureAwait(false);

        var profiles = new List<WifiProfileInfo>(names.Count);
        foreach (var name in names)
        {
            var detail = await ReadProfileDetailAsync(name, iface.Connected && string.Equals(name, iface.Ssid, StringComparison.OrdinalIgnoreCase), ct).ConfigureAwait(false);
            profiles.Add(detail);
        }

        // Currently connected network first, then alphabetical
        var sorted = profiles
            .OrderByDescending(p => p.IsCurrentlyConnected)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new WifiOverviewReport(iface, sorted);
    }

    public async Task<OperationResult> ExportProfilesAsync(string targetFolder, CancellationToken ct = default)
    {
        if (!InputValidator.IsSafeUserFolderPath(targetFolder))
            return new OperationResult(false, "Vui lòng chọn thư mục sao lưu hợp lệ (không thuộc thư mục hệ thống).");

        var fullTarget = Path.GetFullPath(targetFolder.Trim());
        Directory.CreateDirectory(fullTarget);

        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("WiFi", "ExportProfiles", true, $"Preview export target verified: {fullTarget}");
            return new OperationResult(true, $"Đã kiểm tra thư mục sao lưu Wi-Fi: {fullTarget} (trên Windows sẽ xuất toàn bộ file XML hồ sơ Wi-Fi).");
        }

        var res = await SafeProcessRunner.RunAsync(
            "netsh.exe",
            new[] { "wlan", "export", "profile", "key=clear", $"folder={fullTarget}" },
            30_000,
            ct: ct).ConfigureAwait(false);

        bool ok = res.ExitCode == 0;
        _audit.Record("WiFi", "ExportProfiles", ok, $"Target={fullTarget}, Exit={res.ExitCode}");
        return new OperationResult(ok, ok
            ? $"Đã xuất sao lưu tất cả hồ sơ Wi-Fi vào thư mục {fullTarget}."
            : $"Không thể xuất hồ sơ Wi-Fi: {(string.IsNullOrWhiteSpace(res.StandardError) ? res.StandardOutput : res.StandardError)}");
    }

    public async Task<OperationResult> DeleteProfileAsync(string profileName, CancellationToken ct = default)
    {
        if (!InputValidator.IsValidWifiProfileName(profileName))
            return new OperationResult(false, "Tên mạng Wi-Fi không hợp lệ.");

        var trimmed = profileName.Trim();
        if (!OperatingSystem.IsWindows())
        {
            int removed = _previewProfiles.RemoveAll(p => p.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
            _audit.Record("WiFi", $"Delete:{trimmed}", removed > 0, "Preview delete");
            return new OperationResult(removed > 0, removed > 0 ? $"Đã xóa hồ sơ Wi-Fi '{trimmed}'." : $"Không tìm thấy hồ sơ '{trimmed}'.");
        }

        var res = await SafeProcessRunner.RunAsync(
            "netsh.exe",
            new[] { "wlan", "delete", "profile", $"name={trimmed}" },
            15_000,
            ct: ct).ConfigureAwait(false);

        bool ok = res.ExitCode == 0;
        _audit.Record("WiFi", $"Delete:{trimmed}", ok, $"Exit={res.ExitCode}");
        return new OperationResult(ok, ok
            ? $"Đã xóa hồ sơ Wi-Fi '{trimmed}' khỏi Windows."
            : $"Không thể xóa hồ sơ Wi-Fi '{trimmed}': {(string.IsNullOrWhiteSpace(res.StandardError) ? res.StandardOutput : res.StandardError)}");
    }

    private static async Task<WifiInterfaceInfo> ReadActiveInterfaceAsync(CancellationToken ct)
    {
        try
        {
            var res = await SafeProcessRunner.RunAsync("netsh.exe", new[] { "wlan", "show", "interfaces" }, 10_000, ct: ct).ConfigureAwait(false);
            return ParseWifiInterfaceOutput(res.StandardOutput);
        }
        catch
        {
            return EmptyInterface();
        }
    }

    private static async Task<List<string>> ReadSavedProfileNamesAsync(CancellationToken ct)
    {
        try
        {
            var res = await SafeProcessRunner.RunAsync("netsh.exe", new[] { "wlan", "show", "profiles" }, 10_000, ct: ct).ConfigureAwait(false);
            return ParseWifiProfileListOutput(res.StandardOutput);
        }
        catch
        {
            return new List<string>();
        }
    }

    private static async Task<WifiProfileInfo> ReadProfileDetailAsync(string name, bool isConnected, CancellationToken ct)
    {
        try
        {
            var res = await SafeProcessRunner.RunAsync(
                "netsh.exe",
                new[] { "wlan", "show", "profile", $"name={name}", "key=clear" },
                10_000,
                ct: ct).ConfigureAwait(false);
            return ParseWifiProfileDetail(name, res.StandardOutput, isConnected);
        }
        catch
        {
            return new WifiProfileInfo(name, "Unknown", "", "Auto", false, null, isConnected);
        }
    }

    internal static WifiInterfaceInfo ParseWifiInterfaceOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return EmptyInterface();

        string adapter = "";
        string state = "";
        string ssid = "";
        string bssid = "";
        string radio = "";
        string auth = "";
        string cipher = "";
        int channel = 0;
        int signal = 0;
        double rx = 0, tx = 0;

        foreach (var rawLine in output.Replace("\r\n", "\n").Split('\n'))
        {
            int idx = rawLine.IndexOf(':');
            if (idx <= 0 || idx >= rawLine.Length - 1) continue;
            var key = rawLine[..idx].Trim().ToLowerInvariant();
            var val = rawLine[(idx + 1)..].Trim();
            if (string.IsNullOrEmpty(val)) continue;

            if (key == "name" && string.IsNullOrEmpty(adapter)) adapter = val;
            else if (key == "description" && !string.IsNullOrEmpty(val)) adapter = string.IsNullOrEmpty(adapter) ? val : $"{adapter} ({val})";
            else if (key == "state") state = val;
            else if (key == "ssid" && string.IsNullOrEmpty(ssid)) ssid = val;
            else if ((key == "bssid" || key == "ap bssid") && string.IsNullOrEmpty(bssid)) bssid = val;
            else if (key.Contains("radio")) radio = val;
            else if (key.Contains("authentication")) auth = val;
            else if (key.Contains("cipher")) cipher = val;
            else if (key == "channel" && int.TryParse(val, out var ch)) channel = ch;
            else if (key.Contains("signal"))
            {
                var m = Regex.Match(val, @"\d+");
                if (m.Success && int.TryParse(m.Value, out var sig)) signal = Math.Clamp(sig, 0, 100);
            }
            else if (key.Contains("receive rate"))
            {
                var m = Regex.Match(val, @"[\d.]+");
                if (m.Success && double.TryParse(m.Value, CultureInfo.InvariantCulture, out var r)) rx = r;
            }
            else if (key.Contains("transmit rate"))
            {
                var m = Regex.Match(val, @"[\d.]+");
                if (m.Success && double.TryParse(m.Value, CultureInfo.InvariantCulture, out var t)) tx = t;
            }
        }

        bool connected = !string.IsNullOrEmpty(ssid) &&
                         (state.Equals("connected", StringComparison.OrdinalIgnoreCase) || signal > 0);

        return new WifiInterfaceInfo(connected, ssid, bssid, radio, auth, cipher, channel, signal, rx, tx, adapter);
    }

    internal static List<string> ParseWifiProfileListOutput(string output)
    {
        var names = new List<string>();
        if (string.IsNullOrWhiteSpace(output)) return names;

        bool afterSeparator = false;
        foreach (var rawLine in output.Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith("---", StringComparison.Ordinal))
            {
                afterSeparator = true;
                continue;
            }
            if (!afterSeparator) continue;

            int colon = line.IndexOf(':');
            if (colon <= 0 || colon >= line.Length - 1) continue;
            var profile = line[(colon + 1)..].Trim();
            if (!string.IsNullOrWhiteSpace(profile) && !names.Contains(profile, StringComparer.OrdinalIgnoreCase))
            {
                names.Add(profile);
            }
        }
        return names;
    }

    internal static WifiProfileInfo ParseWifiProfileDetail(string name, string output, bool isConnected)
    {
        string auth = "Unknown";
        string cipher = "";
        string connMode = "Auto";
        string? password = null;

        if (!string.IsNullOrWhiteSpace(output))
        {
            foreach (var rawLine in output.Replace("\r\n", "\n").Split('\n'))
            {
                int colon = rawLine.IndexOf(':');
                if (colon <= 0 || colon >= rawLine.Length - 1) continue;
                var key = rawLine[..colon].Trim();
                var val = rawLine[(colon + 1)..].Trim();
                if (string.IsNullOrEmpty(val)) continue;

                if (key.Equals("Authentication", StringComparison.OrdinalIgnoreCase))
                    auth = val;
                else if (key.Equals("Cipher", StringComparison.OrdinalIgnoreCase))
                    cipher = val;
                else if (key.Contains("Connection mode", StringComparison.OrdinalIgnoreCase))
                    connMode = val.Contains("auto", StringComparison.OrdinalIgnoreCase) ? "Auto" : "Manual";
                else if (key.Equals("Key Content", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("Nội dung khóa", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("Schlüsselinhalt", StringComparison.OrdinalIgnoreCase) ||
                         key.Equals("Contenu de la clé", StringComparison.OrdinalIgnoreCase))
                {
                    password = val;
                }
            }
        }

        return new WifiProfileInfo(
            Name: name,
            Authentication: auth,
            Cipher: cipher,
            ConnectionMode: connMode,
            HasPassword: !string.IsNullOrEmpty(password),
            Password: password,
            IsCurrentlyConnected: isConnected);
    }

    private static WifiInterfaceInfo EmptyInterface() =>
        new(false, "", "", "", "", "", 0, 0, 0, 0, "");

    private static List<WifiProfileInfo> BuildPreviewProfiles() => new()
    {
        new("CuongPBM_5G", "WPA2-Personal", "CCMP", "Auto", true, "WinCare@2026", true),
        new("Office_Fiber_Pro", "WPA3-Personal", "GCMP", "Auto", true, "VanPhong#8899", false),
        new("Coffee_Highlands_Guest", "Open", "None", "Manual", false, null, false),
        new("Home_Mesh_WiFi6", "WPA2-Personal", "CCMP", "Auto", true, "MatKhauNha123", false)
    };
}
