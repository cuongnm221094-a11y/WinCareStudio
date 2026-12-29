using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Windows.Forms;

namespace WinCare.Desktop;

[SupportedOSPlatform("windows")]
internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\WinCareStudio_SingleInstance_v1";
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportFatalError("UI Thread", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ReportFatalError("Unhandled", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown error"));

        try
        {
            ApplicationConfiguration.Initialize();

            bool isRelaunch = args.Any(a => a.Equals("--relaunch", StringComparison.OrdinalIgnoreCase));
            using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);

            if (!createdNew && isRelaunch)
            {
                try { createdNew = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
                catch (AbandonedMutexException) { createdNew = true; }
            }

            if (!createdNew)
            {
                // First try to instantly restore & focus an already running instance (e.g. minimized in System Tray)
                if (TryActivateExistingInstance())
                {
                    return;
                }

                // If no ACK (e.g. older v1.0/v1.1 running hidden in tray), offer 1-click switch to this instance
                var choice = MessageBox.Show(
                    "WinCare Studio đang chạy ẩn ở Khay hệ thống (System Tray) hoặc một phiên bản cũ chưa thoát.\n\n" +
                    "• Chọn YES để đóng phiên bản đang chạy ẩn và mở WinCare Studio mới ngay lập tức.\n" +
                    "• Chọn NO để giữ nguyên phiên bản đang chạy.",
                    "WinCare Studio",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);

                if (choice != DialogResult.Yes)
                    return;

                StopOtherWinCareInstances();
                try { createdNew = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
                catch (AbandonedMutexException) { createdNew = true; }

                if (!createdNew)
                {
                    MessageBox.Show(
                        "Không thể đóng tiến trình WinCare Studio cũ tự động. Hãy mở Task Manager -> kết thúc WinCareStudio.exe rồi mở lại.",
                        "WinCare Studio",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }

            using var mainForm = new MainForm();
            Application.Run(mainForm);
        }
        catch (Exception ex)
        {
            ReportFatalError("Startup", ex);
        }
    }

    private static bool TryActivateExistingInstance()
    {
        try
        {
            uint showMsg = MainForm.RegisterShowWindowMessageSafe();
            if (showMsg == 0) return false;

            using var ack = new EventWaitHandle(false, EventResetMode.ManualReset, MainForm.ShowAckEventName);
            ack.Reset();
            PostMessage(HwndBroadcast, showMsg, IntPtr.Zero, IntPtr.Zero);
            return ack.WaitOne(850);
        }
        catch
        {
            return false;
        }
    }

    private static void StopOtherWinCareInstances()
    {
        int currentPid = Environment.ProcessId;
        try
        {
            foreach (var proc in Process.GetProcessesByName("WinCareStudio"))
            {
                using (proc)
                {
                    if (proc.Id == currentPid) continue;
                    try
                    {
                        proc.CloseMainWindow();
                        if (!proc.WaitForExit(1200) && !proc.HasExited)
                        {
                            proc.Kill(entireProcessTree: false);
                            proc.WaitForExit(2000);
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    internal static void ReportFatalError(string stage, Exception ex)
    {
        string logPath = WriteCrashLog(stage, ex);
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"WinCare Studio gặp sự cố khi khởi chạy ({stage}):");
            sb.AppendLine();
            sb.AppendLine($"{ex.GetType().Name}: {ex.Message}");
            if (ex.InnerException != null)
            {
                sb.AppendLine($"Chi tiết: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
            }
            if (!string.IsNullOrEmpty(logPath))
            {
                sb.AppendLine();
                sb.AppendLine($"File nhật ký lỗi đã được lưu tại:\n{logPath}");
            }

            MessageBox.Show(
                sb.ToString(),
                "WinCare Studio — Báo cáo lỗi",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch { }
    }

    internal static string WriteCrashLog(string stage, Exception ex, string? logDirOverride = null)
    {
        try
        {
            var logDir = logDirOverride ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinCareStudio",
                "logs");
            Directory.CreateDirectory(logDir);
            var logPath = Path.Combine(logDir, "crash.log");

            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
            var entry = new StringBuilder();
            entry.AppendLine("================================================================");
            entry.AppendLine($"Timestamp : {DateTimeOffset.Now:O}");
            entry.AppendLine($"Stage     : {stage}");
            entry.AppendLine($"Version   : {version}");
            entry.AppendLine($"OS        : {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
            entry.AppendLine($"Runtime   : {RuntimeInformation.FrameworkDescription}");
            entry.AppendLine($"Exception : {ex}");
            entry.AppendLine();

            File.AppendAllText(logPath, entry.ToString(), Encoding.UTF8);
            return logPath;
        }
        catch
        {
            return string.Empty;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}
