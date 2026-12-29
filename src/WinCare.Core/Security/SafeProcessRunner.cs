using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace WinCare.Core.Security;

public sealed record ProcessExecutionResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut);

/// <summary>
/// Executes OS binaries strictly via ProcessStartInfo.ArgumentList (UseShellExecute = false).
/// Eliminates cmd.exe /c string-concatenation command injection completely.
/// Also provides a controlled UAC-elevated PowerShell file runner for privileged Windows tasks.
/// </summary>
public static class SafeProcessRunner
{
    public const int UacCancelledExitCode = 1223;

    public static bool IsCurrentProcessAdministrator()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static async Task<ProcessExecutionResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        int timeoutMs = 60_000,
        string? workingDirectory = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("Executable name is required.", nameof(fileName));

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            psi.WorkingDirectory = workingDirectory;

        foreach (var arg in arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };

        if (!process.Start())
        {
            return new ProcessExecutionResult(-1, string.Empty, $"Failed to start {fileName}", false);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);

        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return new ProcessExecutionResult(process.ExitCode, stdout.ToString().Trim(), stderr.ToString().Trim(), false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best effort process cleanup
            }
            return new ProcessExecutionResult(-2, stdout.ToString().Trim(), "Process timed out or was cancelled.", true);
        }
    }

    /// <summary>
    /// Runs a generated, self-contained PowerShell script with Administrator privileges on Windows.
    /// If already elevated, runs silently via ArgumentList without triggering UAC; otherwise triggers
    /// a single UAC elevation prompt (Verb = "runas") and reads structured status from a private temp log.
    /// </summary>
    public static async Task<ProcessExecutionResult> RunElevatedPowerShellWithLogAsync(
        Func<string, string> scriptBuilder,
        int timeoutMs = 30_000,
        CancellationToken ct = default)
    {
        var token = Guid.NewGuid().ToString("N");
        var scriptPath = Path.Combine(Path.GetTempPath(), $"wincare_elev_{token}.ps1");
        var logPath = Path.Combine(Path.GetTempPath(), $"wincare_elev_{token}.log");

        try
        {
            var script = scriptBuilder(logPath);
            // UTF-8 with BOM ensures Windows PowerShell 5.1 parses Unicode adapter names accurately.
            await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct).ConfigureAwait(false);

            if (!OperatingSystem.IsWindows() || IsCurrentProcessAdministrator())
            {
                var direct = await RunAsync(
                    "powershell.exe",
                    new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath },
                    timeoutMs,
                    ct: ct).ConfigureAwait(false);

                var logText = File.Exists(logPath) ? (await File.ReadAllTextAsync(logPath, ct).ConfigureAwait(false)).Trim() : string.Empty;
                var err = !string.IsNullOrWhiteSpace(logText) && direct.ExitCode != 0
                    ? logText
                    : (!string.IsNullOrWhiteSpace(direct.StandardError) ? direct.StandardError : direct.StandardOutput);
                return new ProcessExecutionResult(direct.ExitCode, !string.IsNullOrWhiteSpace(logText) ? logText : direct.StandardOutput, err, direct.TimedOut);
            }

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true
            };

            using var process = new Process { StartInfo = psi };
            try
            {
                if (!process.Start())
                    return new ProcessExecutionResult(-1, string.Empty, "Failed to start elevated PowerShell process.", false);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == UacCancelledExitCode)
            {
                return new ProcessExecutionResult(UacCancelledExitCode, string.Empty, "UAC_CANCELLED", false);
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);

            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                return new ProcessExecutionResult(-2, string.Empty, "Elevated operation timed out.", true);
            }

            var elevatedLog = File.Exists(logPath) ? (await File.ReadAllTextAsync(logPath, ct).ConfigureAwait(false)).Trim() : string.Empty;
            return new ProcessExecutionResult(
                process.ExitCode,
                process.ExitCode == 0 ? elevatedLog : string.Empty,
                process.ExitCode == 0 ? string.Empty : (string.IsNullOrWhiteSpace(elevatedLog) ? $"Elevated command failed (exit code {process.ExitCode})." : elevatedLog),
                false);
        }
        finally
        {
            try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
            try { if (File.Exists(logPath)) File.Delete(logPath); } catch { }
        }
    }

    public static void OpenExternalHttpsUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only HTTPS URLs are allowed to be opened externally.", nameof(url));
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = uri.ToString(),
            UseShellExecute = true
        });
    }
}
