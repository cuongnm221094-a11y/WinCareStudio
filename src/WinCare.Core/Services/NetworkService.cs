using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using WinCare.Core.Models;
using WinCare.Core.Security;

namespace WinCare.Core.Services;

/// <summary>
/// Network diagnostics, smart internet-first adapter detection, live Ping telemetry,
/// UAC-elevated safe DNS switching (Set-DnsClientServerAddress + netsh validate=no fallback),
/// custom DNS support, and elevated network stack flush.
/// </summary>
public sealed class NetworkService
{
    private readonly AuditLogger _audit;

    private static readonly string[] VirtualAdapterKeywords =
    {
        "virtual", "vmware", "virtualbox", "vbox", "hyper-v", "vethernet", "wsl",
        "tap-", "tun", "wintun", "wireguard", "tailscale", "zerotier", "radmin",
        "hamachi", "npcap", "bluetooth", "pseudo", "loopback", "teredo", "isatap"
    };

    public static readonly IReadOnlyList<DnsPreset> Presets = new List<DnsPreset>
    {
        new("cloudflare", "Cloudflare 1.1.1.1 (Siêu tốc & Riêng tư)", "1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001", "Recommended"),
        new("cloudflare-sec", "Cloudflare Malware Block (1.1.1.2)", "1.1.1.2", "1.0.0.2", "2606:4700:4700::1112", "2606:4700:4700::1002", "Malware Block"),
        new("google", "Google Public DNS (Ổn định toàn cầu)", "8.8.8.8", "8.8.4.4", "2001:4860:4860::8888", "2001:4860:4860::8844", "Popular"),
        new("quad9", "Quad9 9.9.9.9 (Chặn mã độc & Phishing)", "9.9.9.9", "149.112.112.112", "2620:fe::fe", "2620:fe::9", "Security"),
        new("adguard", "AdGuard DNS (Chặn quảng cáo & Tracker)", "94.140.14.14", "94.140.15.15", "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff", "AdBlock"),
        new("opendns", "Cisco OpenDNS (Ổn định & An toàn)", "208.67.222.222", "208.67.220.220", "2620:119:35::35", "2620:119:53::53", "Stable"),
        new("dhcp", "Mặc định nhà mạng (DHCP Tự động)", "", "", "", "", "Default")
    };

    public NetworkService(AuditLogger audit)
    {
        _audit = audit;
    }

    public IReadOnlyList<NetworkAdapterInfo> GetAdapters()
    {
        var all = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                var props = nic.GetIPProperties();
                var ipv4 = props.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "N/A";
                var gw = props.GatewayAddresses
                    .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(g.Address))?.Address.ToString() ?? "N/A";
                var dns = props.DnsAddresses
                    .Where(d => d.AddressFamily == AddressFamily.InterNetwork)
                    .Select(d => d.ToString())
                    .Distinct()
                    .ToList();

                int ifIndex = 0;
                try
                {
                    ifIndex = props.GetIPv4Properties()?.Index ?? 0;
                }
                catch { }

                var mac = string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));
                long speedMbps = nic.Speed > 0 && nic.Speed <= 100_000_000_000L
                    ? nic.Speed / 1_000_000
                    : 0;

                bool isApipa = ipv4.StartsWith("169.254.", StringComparison.Ordinal);
                bool hasGateway = gw != "N/A" && ipv4 != "N/A" && !isApipa;
                bool isVirtual = IsLikelyVirtualAdapter(nic.Name, nic.Description);

                all.Add(new NetworkAdapterInfo(
                    Name: nic.Name,
                    Description: nic.Description,
                    Status: nic.OperationalStatus.ToString(),
                    IpV4: ipv4,
                    Gateway: gw,
                    MacAddress: string.IsNullOrEmpty(mac) ? "N/A" : mac,
                    SpeedMbps: speedMbps,
                    DnsServers: dns,
                    InterfaceIndex: ifIndex,
                    HasInternetGateway: hasGateway,
                    IsVirtual: isVirtual));
            }
        }
        catch { }

        // Prefer OperationalStatus.Up adapters; fall back to all if none are Up.
        var upAdapters = all.Where(a => a.Status.Equals("Up", StringComparison.OrdinalIgnoreCase)).ToList();
        var filtered = upAdapters.Count > 0 ? upAdapters : all;

        return filtered
            .OrderByDescending(a => a.Status.Equals("Up", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(a => a.HasInternetGateway)
            .ThenBy(a => a.IsVirtual)
            .ThenByDescending(a => a.IpV4 != "N/A" && !a.IpV4.StartsWith("169.254.", StringComparison.Ordinal))
            .ThenByDescending(a => a.SpeedMbps)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<OperationResult> ApplyDnsPresetAsync(string adapterName, string presetId, int interfaceIndex = 0)
    {
        var preset = Presets.FirstOrDefault(p => p.Id.Equals(presetId, StringComparison.OrdinalIgnoreCase));
        if (preset == null)
            return new OperationResult(false, "Unknown DNS preset.");

        if (!InputValidator.IsValidAdapterName(adapterName))
            return new OperationResult(false, "Invalid network adapter name (blocked potentially unsafe characters).");

        var resolvedAdapter = ResolveAdapter(adapterName, interfaceIndex);
        int targetIndex = interfaceIndex > 0 ? interfaceIndex : (resolvedAdapter?.InterfaceIndex ?? 0);
        string targetName = resolvedAdapter?.Name ?? adapterName.Trim();

        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Network", $"SetDns:{preset.Id}", true, $"Applied {preset.Name} on '{targetName}' (preview).");
            return new OperationResult(true, $"Applied DNS '{preset.Name}' on {targetName}.", new { adapters = GetAdapters() });
        }

        if (preset.Id == "dhcp")
        {
            var res = await SafeProcessRunner.RunElevatedPowerShellWithLogAsync(
                logPath => BuildDhcpResetScript(targetName, targetIndex, logPath),
                30_000).ConfigureAwait(false);

            return await FinalizeDnsResultAsync(res, targetName, "DHCP", $"Đã khôi phục DNS tự động (DHCP) cho {targetName} và xóa bộ nhớ đệm DNS.").ConfigureAwait(false);
        }

        return await ApplyStaticDnsInternalAsync(
            targetName,
            targetIndex,
            preset.Id,
            preset.Name,
            preset.PrimaryV4,
            preset.SecondaryV4,
            preset.PrimaryV6,
            preset.SecondaryV6).ConfigureAwait(false);
    }

    public async Task<OperationResult> ApplyCustomDnsAsync(string adapterName, string primaryV4, string? secondaryV4, int interfaceIndex = 0)
    {
        if (!InputValidator.IsValidAdapterName(adapterName))
            return new OperationResult(false, "Tên card mạng không hợp lệ.");

        if (!TryNormalizeIpv4(primaryV4, out var cleanPrimary))
            return new OperationResult(false, "Địa chỉ DNS chính (Primary IPv4) không hợp lệ. Ví dụ: 1.1.1.1 hoặc 8.8.8.8");

        string cleanSecondary = "";
        if (!string.IsNullOrWhiteSpace(secondaryV4))
        {
            if (!TryNormalizeIpv4(secondaryV4, out cleanSecondary))
                return new OperationResult(false, "Địa chỉ DNS phụ (Secondary IPv4) không hợp lệ. Ví dụ: 1.0.0.1 hoặc 8.8.4.4");
        }

        var resolvedAdapter = ResolveAdapter(adapterName, interfaceIndex);
        int targetIndex = interfaceIndex > 0 ? interfaceIndex : (resolvedAdapter?.InterfaceIndex ?? 0);
        string targetName = resolvedAdapter?.Name ?? adapterName.Trim();

        if (!OperatingSystem.IsWindows())
        {
            var label = string.IsNullOrEmpty(cleanSecondary) ? cleanPrimary : $"{cleanPrimary} / {cleanSecondary}";
            _audit.Record("Network", "SetDns:custom", true, $"Applied Custom DNS {label} on '{targetName}' (preview).");
            return new OperationResult(true, $"Applied Custom DNS ({label}) on {targetName}.", new { adapters = GetAdapters() });
        }

        var display = string.IsNullOrEmpty(cleanSecondary) ? cleanPrimary : $"{cleanPrimary} / {cleanSecondary}";
        return await ApplyStaticDnsInternalAsync(targetName, targetIndex, "custom", $"Custom DNS ({display})", cleanPrimary, cleanSecondary, "", "").ConfigureAwait(false);
    }

    public async Task<OperationResult> FlushNetworkStackAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            _audit.Record("Network", "FlushStack", true, "Flushed DNS cache & verified network stack (preview).");
            return new OperationResult(true, "Flushed DNS cache and refreshed network stack.");
        }

        var res = await SafeProcessRunner.RunElevatedPowerShellWithLogAsync(logPath =>
        {
            var safeLog = EscapePsSingleQuoted(logPath);
            return $@"
$ErrorActionPreference = 'Stop'
try {{
    Clear-DnsClientCache -ErrorAction SilentlyContinue
    & ipconfig.exe /flushdns | Out-Null
    $ws = & netsh.exe winsock reset 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {{ throw ""netsh winsock reset failed ($LASTEXITCODE): $ws"" }}
    Set-Content -Path '{safeLog}' -Value 'OK' -Encoding UTF8
    exit 0
}} catch {{
    Set-Content -Path '{safeLog}' -Value $_.Exception.Message -Encoding UTF8
    exit 1
}}
";
        }, 30_000).ConfigureAwait(false);

        if (res.ExitCode == SafeProcessRunner.UacCancelledExitCode)
        {
            _audit.Record("Network", "FlushStack", false, "UAC elevation cancelled by user.");
            return new OperationResult(false, "Bạn đã hủy xác nhận quyền Quản trị (UAC). Cần quyền Administrator để Reset DNS / Winsock.");
        }

        bool ok = res.ExitCode == 0;
        _audit.Record("Network", "FlushStack", ok, ok ? "DNS cache flushed & Winsock reset." : res.StandardError);
        return new OperationResult(ok, ok
            ? "Đã xóa bộ nhớ đệm DNS & làm mới Winsock thành công (có thể khởi động lại máy nếu mạng còn lỗi)."
            : $"Không thể reset Winsock: {res.StandardError}");
    }

    public async Task<PingResult> PingOnceAsync(string host)
    {
        if (!InputValidator.IsValidPingHost(host))
        {
            return new PingResult(host, false, 0, 0, "InvalidHost", DateTimeOffset.UtcNow);
        }

        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host.Trim(), 2500);
            return new PingResult(
                Host: host.Trim(),
                Success: reply.Status == IPStatus.Success,
                RoundtripMs: reply.Status == IPStatus.Success ? reply.RoundtripTime : 0,
                Ttl: reply.Options?.Ttl ?? 0,
                Status: reply.Status.ToString(),
                Timestamp: DateTimeOffset.UtcNow);
        }
        catch
        {
            // Fallback TCP RTT probe when ICMP raw socket is restricted in container/sandbox environments
            return await TcpLatencyFallbackAsync(host.Trim());
        }
    }

    private async Task<OperationResult> ApplyStaticDnsInternalAsync(
        string adapterName,
        int interfaceIndex,
        string presetId,
        string presetLabel,
        string primaryV4,
        string secondaryV4,
        string primaryV6,
        string secondaryV6)
    {
        if (!TryNormalizeIpv4(primaryV4, out var cleanP4))
            return new OperationResult(false, "Invalid Primary IPv4 DNS address.");

        string cleanS4 = "";
        if (!string.IsNullOrWhiteSpace(secondaryV4) && !TryNormalizeIpv4(secondaryV4, out cleanS4))
            return new OperationResult(false, "Invalid Secondary IPv4 DNS address.");

        string cleanP6 = TryNormalizeIpv6(primaryV6, out var p6) ? p6 : "";
        string cleanS6 = TryNormalizeIpv6(secondaryV6, out var s6) ? s6 : "";

        var res = await SafeProcessRunner.RunElevatedPowerShellWithLogAsync(
            logPath => BuildStaticDnsScript(adapterName, interfaceIndex, cleanP4, cleanS4, cleanP6, cleanS6, logPath),
            30_000).ConfigureAwait(false);

        var dnsLabel = string.IsNullOrEmpty(cleanS4) ? cleanP4 : $"{cleanP4} / {cleanS4}";
        return await FinalizeDnsResultAsync(
            res,
            adapterName,
            $"{presetId} ({dnsLabel})",
            $"Đã đổi DNS của {adapterName} sang {presetLabel} ({dnsLabel}) và xóa bộ nhớ đệm DNS.").ConfigureAwait(false);
    }

    private async Task<OperationResult> FinalizeDnsResultAsync(
        ProcessExecutionResult res,
        string adapterName,
        string auditTag,
        string successMessage)
    {
        if (res.ExitCode == SafeProcessRunner.UacCancelledExitCode)
        {
            _audit.Record("Network", $"SetDns:{auditTag}", false, $"Adapter={adapterName} — UAC cancelled.");
            return new OperationResult(false, "Bạn đã hủy hộp thoại xác nhận quyền Quản trị (UAC). Vui lòng bấm 'Yes' để Windows cho phép đổi DNS.");
        }

        if (res.ExitCode == 0)
        {
            // Give Windows NLA/DNS client stack a brief moment to reflect the new DNS servers.
            await Task.Delay(350).ConfigureAwait(false);
            var refreshed = GetAdapters();
            _audit.Record("Network", $"SetDns:{auditTag}", true, $"Adapter={adapterName}");
            return new OperationResult(true, successMessage, new { adapters = refreshed });
        }

        var detail = string.IsNullOrWhiteSpace(res.StandardError)
            ? $"Lỗi hệ thống (mã {res.ExitCode}). Hãy thử chọn đúng card mạng đang kết nối hoặc chạy WinCare Studio bằng quyền Administrator."
            : res.StandardError;

        _audit.Record("Network", $"SetDns:{auditTag}", false, $"Adapter={adapterName} — {detail}");
        return new OperationResult(false, $"Đổi DNS thất bại: {detail}");
    }

    private NetworkAdapterInfo? ResolveAdapter(string adapterName, int interfaceIndex)
    {
        var adapters = GetAdapters();
        if (interfaceIndex > 0)
        {
            var byIndex = adapters.FirstOrDefault(a => a.InterfaceIndex == interfaceIndex);
            if (byIndex != null) return byIndex;
        }
        return adapters.FirstOrDefault(a => a.Name.Equals(adapterName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    internal static string BuildStaticDnsScript(
        string adapterName,
        int interfaceIndex,
        string primaryV4,
        string secondaryV4,
        string primaryV6,
        string secondaryV6,
        string logPath)
    {
        var safeAlias = EscapePsSingleQuoted(adapterName);
        var safeLog = EscapePsSingleQuoted(logPath);
        var v4Array = string.IsNullOrEmpty(secondaryV4)
            ? $"@('{primaryV4}')"
            : $"@('{primaryV4}', '{secondaryV4}')";

        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine($"$alias = '{safeAlias}'");
        sb.AppendLine($"$ifIndex = {interfaceIndex}");
        sb.AppendLine($"$logPath = '{safeLog}'");
        sb.AppendLine("try {");
        sb.AppendLine("  $applied = $false");
        sb.AppendLine("  if (Get-Command Set-DnsClientServerAddress -ErrorAction SilentlyContinue) {");
        sb.AppendLine("    try {");
        sb.AppendLine($"      if ($ifIndex -gt 0) {{ Set-DnsClientServerAddress -InterfaceIndex $ifIndex -ServerAddresses {v4Array} -ErrorAction Stop }}");
        sb.AppendLine($"      else {{ Set-DnsClientServerAddress -InterfaceAlias $alias -ServerAddresses {v4Array} -ErrorAction Stop }}");
        sb.AppendLine("      $applied = $true");
        sb.AppendLine("    } catch { $psErr = $_.Exception.Message }");
        sb.AppendLine("  }");
        sb.AppendLine("  if (-not $applied) {");
        sb.AppendLine("    $targetArg = if ($ifIndex -gt 0) { \"name=$ifIndex\" } else { \"name=$alias\" }");
        sb.AppendLine($"    $out1 = & netsh.exe interface ipv4 set dnsservers $targetArg source=static address={primaryV4} register=primary validate=no 2>&1 | Out-String");
        sb.AppendLine("    if ($LASTEXITCODE -ne 0) { throw \"Set-DnsClientServerAddress: $psErr | netsh: $($out1.Trim())\" }");
        if (!string.IsNullOrEmpty(secondaryV4))
        {
            sb.AppendLine($"    $out2 = & netsh.exe interface ipv4 add dnsservers $targetArg address={secondaryV4} index=2 validate=no 2>&1 | Out-String");
            sb.AppendLine("    if ($LASTEXITCODE -ne 0) { throw \"netsh add secondary DNS: $($out2.Trim())\" }");
        }
        sb.AppendLine("  }");
        if (!string.IsNullOrEmpty(primaryV6))
        {
            sb.AppendLine("  try {");
            sb.AppendLine("    $v6Target = if ($ifIndex -gt 0) { \"name=$ifIndex\" } else { \"name=$alias\" }");
            sb.AppendLine($"    & netsh.exe interface ipv6 set dnsservers $v6Target source=static address={primaryV6} register=primary validate=no 2>&1 | Out-Null");
            if (!string.IsNullOrEmpty(secondaryV6))
            {
                sb.AppendLine($"    & netsh.exe interface ipv6 add dnsservers $v6Target address={secondaryV6} index=2 validate=no 2>&1 | Out-Null");
            }
            sb.AppendLine("  } catch {}");
        }
        sb.AppendLine("  Clear-DnsClientCache -ErrorAction SilentlyContinue");
        sb.AppendLine("  & ipconfig.exe /flushdns | Out-Null");
        sb.AppendLine("  Set-Content -Path $logPath -Value 'OK' -Encoding UTF8");
        sb.AppendLine("  exit 0");
        sb.AppendLine("} catch {");
        sb.AppendLine("  Set-Content -Path $logPath -Value $_.Exception.Message -Encoding UTF8");
        sb.AppendLine("  exit 1");
        sb.AppendLine("}");
        return sb.ToString();
    }

    internal static string BuildDhcpResetScript(string adapterName, int interfaceIndex, string logPath)
    {
        var safeAlias = EscapePsSingleQuoted(adapterName);
        var safeLog = EscapePsSingleQuoted(logPath);
        return $@"
$ErrorActionPreference = 'Stop'
$alias = '{safeAlias}'
$ifIndex = {interfaceIndex}
$logPath = '{safeLog}'
try {{
  $resetOk = $false
  if (Get-Command Set-DnsClientServerAddress -ErrorAction SilentlyContinue) {{
    try {{
      if ($ifIndex -gt 0) {{ Set-DnsClientServerAddress -InterfaceIndex $ifIndex -ResetServerAddresses -ErrorAction Stop }}
      else {{ Set-DnsClientServerAddress -InterfaceAlias $alias -ResetServerAddresses -ErrorAction Stop }}
      $resetOk = $true
    }} catch {{ $psErr = $_.Exception.Message }}
  }}
  if (-not $resetOk) {{
    $targetArg = if ($ifIndex -gt 0) {{ ""name=$ifIndex"" }} else {{ ""name=$alias"" }}
    $out = & netsh.exe interface ipv4 set dnsservers $targetArg source=dhcp 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {{ throw ""Reset DNS: $psErr | netsh: $($out.Trim())"" }}
    & netsh.exe interface ipv6 set dnsservers $targetArg source=dhcp 2>&1 | Out-Null
  }}
  Clear-DnsClientCache -ErrorAction SilentlyContinue
  & ipconfig.exe /flushdns | Out-Null
  Set-Content -Path $logPath -Value 'OK' -Encoding UTF8
  exit 0
}} catch {{
  Set-Content -Path $logPath -Value $_.Exception.Message -Encoding UTF8
  exit 1
}}
";
    }

    private static bool IsLikelyVirtualAdapter(string name, string description)
    {
        var combined = $"{name} {description}";
        return VirtualAdapterKeywords.Any(k => combined.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryNormalizeIpv4(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!IPAddress.TryParse(value.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
            return false;
        normalized = ip.ToString();
        return true;
    }

    private static bool TryNormalizeIpv6(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!IPAddress.TryParse(value.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6)
            return false;
        normalized = ip.ToString();
        return true;
    }

    private static string EscapePsSingleQuoted(string input) => input.Replace("'", "''");

    private static async Task<PingResult> TcpLatencyFallbackAsync(string host)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var tcp = new TcpClient();
            using var cts = new CancellationTokenSource(2000);
            await tcp.ConnectAsync(host, 443, cts.Token);
            sw.Stop();
            return new PingResult(host, true, Math.Max(1, sw.ElapsedMilliseconds), 56, "Success (TCP:443)", DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new PingResult(host, false, 0, 0, $"Unreachable ({ex.GetType().Name})", DateTimeOffset.UtcNow);
        }
    }
}
