using System.Runtime.Versioning;
using WinCare.Core.Models;
using WinCare.Core.Services;
using WinCare.Desktop;
using Xunit;

namespace WinCare.Desktop.Tests;

[SupportedOSPlatform("windows")]
public sealed class DesktopStartupSmokeTests
{
    private static void RunOnStaThread(Action action)
    {
        if (!OperatingSystem.IsWindows())
            return;

        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(25)), "STA UI test timed out.");
        if (captured != null)
            throw new Exception($"STA UI thread threw {captured.GetType().Name}: {captured.Message}", captured);
    }

    [Fact]
    public void OsdOverlayForm_ConstructsAndRendersAllStyles_WithoutCrashing()
    {
        RunOnStaThread(() =>
        {
            using var hudTelemetry = new HudTelemetryService();
            var initial = new HudOverlaySettings(Enabled: false, Position: "top-left", Style: "afterburner", ClickThrough: true);

            using var overlay = new OsdOverlayForm(hudTelemetry, initial);
            Assert.NotNull(overlay);

            foreach (var style in new[] { "afterburner", "glass", "compact" })
            {
                overlay.ApplySettings(initial with
                {
                    Enabled = true,
                    Style = style,
                    Position = "top-left",
                    ClickThrough = style != "glass",
                    ShowFrametimeGraph = true
                });
                Assert.True(overlay.IsHandleCreated, $"Handle was not created for style={style}");
                Assert.True(overlay.Visible, $"Overlay was not visible for style={style}");

                using var bmp = overlay.CreateOverlayBitmap(hudTelemetry.Sample());
                Assert.True(bmp.Width >= 140, $"Unexpected bitmap width {bmp.Width} for style={style}");
                Assert.True(bmp.Height >= 28, $"Unexpected bitmap height {bmp.Height} for style={style}");
            }

            overlay.ApplySettings(initial with { Enabled = false });
            Assert.False(overlay.Visible);
        });
    }

    [Fact]
    public void MainForm_ConstructsCreatesHandleAndDisposes_Cleanly()
    {
        RunOnStaThread(() =>
        {
            using var form = new MainForm();
            var handle = form.Handle;
            Assert.NotEqual(IntPtr.Zero, handle);
            Assert.True(form.IsHandleCreated);
            Assert.NotEqual(0u, MainForm.RegisterShowWindowMessageSafe());
        });
    }

    [Fact]
    public void Program_WriteCrashLog_CreatesDiagnosticEntry()
    {
        if (!OperatingSystem.IsWindows()) return;

        var tempDir = Path.Combine(Path.GetTempPath(), "WinCareCrashLogTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Program.WriteCrashLog("SmokeTest", new InvalidOperationException("Synthetic crash test"), tempDir);
            Assert.False(string.IsNullOrWhiteSpace(path));
            Assert.True(File.Exists(path));
            var content = File.ReadAllText(path);
            Assert.Contains("Synthetic crash test", content);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
