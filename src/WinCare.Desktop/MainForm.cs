using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using WinCare.Core.Models;
using WinCare.Core.Security;
using WinCare.Core.Services;

namespace WinCare.Desktop;

[SupportedOSPlatform("windows")]
public sealed class MainForm : Form
{
    private const string VirtualHostName = "app.wincare.local";
    private const int WmHotKey = 0x0312;
    private const int HudHotKeyId = 0x5743;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkO = 0x4F;
    private const uint MsgFltAllow = 1;

    internal const string ShowWindowMessageName = "WinCareStudio_ShowMainWindow_v1";
    internal const string ShowAckEventName = @"Local\WinCareStudio_ShowAck_v1";

    private readonly uint _wmShowExistingWindow;
    private readonly RpcDispatcher _dispatcher;
    private readonly WebView2 _webView;
    private readonly NotifyIcon _trayIcon;
    private readonly OsdOverlayForm _osdOverlay;
    private readonly System.Windows.Forms.Timer _autoRamTimer;
    private ToolStripMenuItem? _trayHudItem;
    private DateTimeOffset _lastAutoRescue = DateTimeOffset.MinValue;
    private bool _darkTitleBar = true;
    private bool _exiting;
    private bool _resourcesCleaned;

    public MainForm()
    {
        _wmShowExistingWindow = RegisterShowWindowMessageSafe();
        _dispatcher = new RpcDispatcher();

        Text = "WinCare Studio — System Care, Vault & IT Engineering";
        MinimumSize = new Size(1060, 680);
        Size = new Size(1340, 840);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(13, 17, 23);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(13, 17, 23)
        };
        Controls.Add(_webView);

        _osdOverlay = new OsdOverlayForm(
            _dispatcher.HudTelemetry,
            _dispatcher.Preferences.GetHudSettings(),
            OnHudCustomDragged);

        _trayIcon = BuildTrayIcon();

        // 24/7 Background Auto-RAM Rescue Watchdog (checks every 20s, 3-min cooldown)
        _autoRamTimer = new System.Windows.Forms.Timer { Interval = 20_000 };
        _autoRamTimer.Tick += (_, _) => RunAutoRamWatchdogTick();
        _autoRamTimer.Start();

        Load += async (_, _) =>
        {
            try
            {
                var initialHud = _dispatcher.Preferences.GetHudSettings();
                if (initialHud.Enabled)
                {
                    try { _osdOverlay.ApplySettings(initialHud); }
                    catch (Exception hudEx)
                    {
                        _dispatcher.Audit.Record("HUD", "InitWarning", false, hudEx.Message, "Warning");
                    }
                }
                UpdateTrayHudLabel(initialHud.Enabled);
                await InitializeWebViewAsync();
            }
            catch (Exception ex)
            {
                Program.ReportFatalError("MainForm.Load", ex);
            }
        };
        FormClosing += OnFormClosing;
    }

    internal static uint RegisterShowWindowMessageSafe()
    {
        try
        {
            return OperatingSystem.IsWindows() ? RegisterWindowMessage(ShowWindowMessageName) : 0;
        }
        catch
        {
            return 0;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyImmersiveDarkTitleBar(_darkTitleBar);
        try
        {
            // Global shortcut Ctrl + Shift + O toggles OSD HUD from any app or game
            RegisterHotKey(Handle, HudHotKeyId, ModControl | ModShift | ModNoRepeat, VkO);
        }
        catch { }

        if (_wmShowExistingWindow != 0)
        {
            try { ChangeWindowMessageFilterEx(Handle, _wmShowExistingWindow, MsgFltAllow, IntPtr.Zero); }
            catch { }
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotKey && m.WParam.ToInt32() == HudHotKeyId)
        {
            if (_dispatcher != null && _osdOverlay != null)
                ToggleHudOverlay();
            return;
        }

        if (_wmShowExistingWindow != 0 && unchecked((uint)m.Msg) == _wmShowExistingWindow)
        {
            RestoreFromTray();
            SignalShowWindowAck();
            return;
        }

        base.WndProc(ref m);
    }

    private static void SignalShowWindowAck()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(ShowAckEventName, out var ack))
            {
                using (ack) ack.Set();
            }
        }
        catch { }
    }

    private NotifyIcon BuildTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mở WinCare Studio", null, (_, _) => RestoreFromTray());

        _trayHudItem = new ToolStripMenuItem("Bật Bảng Theo Dõi HUD (Ctrl+Shift+O)", null, (_, _) => ToggleHudOverlay());
        menu.Items.Add(_trayHudItem);

        menu.Items.Add("Giải phóng RAM ngay", null, (_, _) =>
        {
            var res = _dispatcher.Telemetry.ReclaimRam(isAuto: false);
            _trayIcon?.ShowBalloonTip(2500, "WinCare Studio", res.Message, ToolTipIcon.Info);
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Thoát hoàn toàn", null, (_, _) =>
        {
            _exiting = true;
            Application.Exit();
        });

        var tray = new NotifyIcon
        {
            Icon = SystemIcons.Shield,
            Text = "WinCare Studio — Bảo vệ hệ thống 24/7",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => RestoreFromTray();
        return tray;
    }

    private void UpdateTrayHudLabel(bool enabled)
    {
        if (_trayHudItem == null) return;
        _trayHudItem.Text = enabled
            ? "✓ Tắt Bảng Theo Dõi HUD (Ctrl+Shift+O)"
            : "Bật Bảng Theo Dõi HUD (Ctrl+Shift+O)";
    }

    private HudOverlaySettings ToggleHudOverlay()
    {
        var current = _dispatcher.Preferences.GetHudSettings();
        var updated = _dispatcher.Preferences.SaveHudSettings(current with { Enabled = !current.Enabled });
        _osdOverlay.ApplySettings(updated);
        UpdateTrayHudLabel(updated.Enabled);
        NotifyWebViewHudChanged(updated);
        return updated;
    }

    private void OnHudCustomDragged(int x, int y)
    {
        var current = _dispatcher.Preferences.GetHudSettings();
        var updated = _dispatcher.Preferences.SaveHudSettings(current with { Position = "custom", CustomX = x, CustomY = y });
        NotifyWebViewHudChanged(updated);
    }

    private void NotifyWebViewHudChanged(HudOverlaySettings hud)
    {
        try
        {
            var payload = JsonSerializer.Serialize(new { @event = "hud.changed", hud }, RpcDispatcher.JsonOptions);
            _webView.CoreWebView2?.PostWebMessageAsJson(payload);
        }
        catch { }
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinCareStudio",
                "WebView2Cache");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            var core = _webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;

            var uiDir = Path.Combine(AppContext.BaseDirectory, "ui");
            if (!Directory.Exists(uiDir))
            {
                MessageBox.Show($"UI assets folder missing: {uiDir}", "WinCare Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Virtual host mapping: 100% local, zero open network ports!
            core.SetVirtualHostNameToFolderMapping(VirtualHostName, uiDir, CoreWebView2HostResourceAccessKind.Allow);
            core.WebMessageReceived += OnWebMessageReceived;

            // Block unexpected external top-level navigation; open HTTPS links safely in user's default browser
            core.NavigationStarting += (_, args) =>
            {
                if (!args.Uri.StartsWith($"https://{VirtualHostName}/", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                    if (args.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        try { SafeProcessRunner.OpenExternalHttpsUrl(args.Uri); } catch { }
                    }
                }
            };

            // Warm static hardware cache in background for instant <20ms feel
            _ = Task.Run(() => _dispatcher.Telemetry.GetSnapshot(forceRefreshHardware: true));

            core.Navigate($"https://{VirtualHostName}/index.html");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"WinCare Studio cần Microsoft Edge WebView2 Runtime (có sẵn trên Windows 10/11).\nChi tiết: {ex.Message}",
                "WinCare Studio",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        RpcRequest? req = null;
        try
        {
            var raw = e.WebMessageAsJson;
            req = JsonSerializer.Deserialize<RpcRequest>(raw, RpcDispatcher.JsonOptions);
            if (req == null) return;

            RpcResponse resp;
            if (req.Method == "ui.pickFolder")
            {
                resp = HandleNativeFolderPicker(req.Id);
            }
            else if (req.Method == "ui.openExternal")
            {
                var url = req.Params?.TryGetProperty("url", out var u) == true ? u.GetString() : null;
                if (!string.IsNullOrWhiteSpace(url))
                {
                    SafeProcessRunner.OpenExternalHttpsUrl(url);
                    resp = new RpcResponse(req.Id, true, new { opened = true });
                }
                else
                {
                    resp = new RpcResponse(req.Id, false, Error: "Missing HTTPS url.");
                }
            }
            else if (req.Method == "ui.setThemeMode")
            {
                var isLight = req.Params?.TryGetProperty("light", out var l) == true && l.GetBoolean();
                ApplyImmersiveDarkTitleBar(!isLight);
                resp = new RpcResponse(req.Id, true, new { applied = true });
            }
            else if (req.Method == "hud.saveSettings")
            {
                var incoming = req.Params.HasValue
                    ? req.Params.Value.Deserialize<HudOverlaySettings>(RpcDispatcher.JsonOptions)
                    : null;
                var saved = _dispatcher.Preferences.SaveHudSettings(incoming ?? _dispatcher.Preferences.GetHudSettings());
                _osdOverlay.ApplySettings(saved);
                UpdateTrayHudLabel(saved.Enabled);
                resp = new RpcResponse(req.Id, true, saved);
            }
            else if (req.Method == "hud.toggle")
            {
                var toggled = ToggleHudOverlay();
                resp = new RpcResponse(req.Id, true, toggled);
            }
            else if (req.Method == "ui.relaunchAdmin")
            {
                resp = HandleRelaunchAsAdmin(req.Id);
            }
            else
            {
                resp = await Task.Run(() => _dispatcher.DispatchAsync(req));
            }

            var json = JsonSerializer.Serialize(resp, RpcDispatcher.JsonOptions);
            _webView.CoreWebView2?.PostWebMessageAsJson(json);
        }
        catch (Exception ex)
        {
            if (req != null)
            {
                var err = JsonSerializer.Serialize(new RpcResponse(req.Id, false, Error: ex.Message), RpcDispatcher.JsonOptions);
                _webView.CoreWebView2?.PostWebMessageAsJson(err);
            }
        }
    }

    private RpcResponse HandleRelaunchAsAdmin(string id)
    {
        if (SafeProcessRunner.IsCurrentProcessAdministrator())
            return new RpcResponse(id, true, new OperationResult(true, "WinCare Studio đã đang chạy với quyền Administrator."));

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            return new RpcResponse(id, true, new OperationResult(false, "Không xác định được đường dẫn tệp thực thi."));

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--relaunch",
                UseShellExecute = true,
                Verb = "runas"
            });
            _exiting = true;
            BeginInvoke(() => Application.Exit());
            return new RpcResponse(id, true, new OperationResult(true, "Đang khởi chạy lại WinCare Studio với quyền Administrator..."));
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == SafeProcessRunner.UacCancelledExitCode)
        {
            return new RpcResponse(id, true, new OperationResult(false, "Bạn đã hủy xác nhận quyền Administrator (UAC)."));
        }
    }

    private RpcResponse HandleNativeFolderPicker(string id)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Chọn thư mục",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        var ok = dialog.ShowDialog(this) == DialogResult.OK;
        return new RpcResponse(id, true, new { cancelled = !ok, path = ok ? dialog.SelectedPath : "" });
    }

    private void RunAutoRamWatchdogTick()
    {
        try
        {
            var prefs = _dispatcher.Preferences.GetPreferences();
            if (!prefs.AutoRamRescue) return;
            if ((DateTimeOffset.UtcNow - _lastAutoRescue).TotalMinutes < 3) return;

            var snap = _dispatcher.Telemetry.GetSnapshot();
            if (snap.RamPercent >= prefs.AutoRamThresholdPercent)
            {
                _lastAutoRescue = DateTimeOffset.UtcNow;
                _ = Task.Run(() => _dispatcher.Telemetry.ReclaimRam(isAuto: true));
            }
        }
        catch { }
    }

    private void RestoreFromTray()
    {
        if (IsDisposed) return;
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        BringToFront();
        Activate();
        try { SetForegroundWindow(Handle); } catch { }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_exiting && e.CloseReason == CloseReason.UserClosing && _dispatcher.Preferences.GetPreferences().MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        CleanupResources();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CleanupResources();
        }
        base.Dispose(disposing);
    }

    private void CleanupResources()
    {
        if (_resourcesCleaned) return;
        _resourcesCleaned = true;

        try { if (IsHandleCreated) UnregisterHotKey(Handle, HudHotKeyId); } catch { }
        try { _autoRamTimer?.Stop(); _autoRamTimer?.Dispose(); } catch { }
        try { _osdOverlay?.Dispose(); } catch { }
        try { _dispatcher?.HudTelemetry?.Dispose(); } catch { }
        try
        {
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
        }
        catch { }
    }

    private void ApplyImmersiveDarkTitleBar(bool dark)
    {
        _darkTitleBar = dark;
        if (!IsHandleCreated) return;
        try
        {
            int enabled = dark ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
        }
        catch { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr pChangeFilterStruct);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
