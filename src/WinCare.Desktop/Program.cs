using System.Runtime.Versioning;
using System.Windows.Forms;

namespace WinCare.Desktop;

[SupportedOSPlatform("windows")]
internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\WinCareStudio_SingleInstance_v1";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "WinCare Studio đang chạy ở Khay hệ thống (System Tray).\nHãy nhấp vào biểu tượng WinCare ở góc dưới phải màn hình để mở lại.",
                "WinCare Studio",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.Run(new MainForm());
    }
}
