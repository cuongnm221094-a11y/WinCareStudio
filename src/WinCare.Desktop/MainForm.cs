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
    private readonly RpcDispatcher _dispatcher;
    private readonly WebView2 _webView;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _autoRamTimer;
    private DateTimeOffset _lastAutoRescue = DateTimeOffset.MinValue;
    private bool _exiting;

    public MainForm()
    {
        _dispatcher = new RpcDispatcher();

        Text = "WinCare Studio — System Care, Vault & IT Engineering";
        MinimumSize = new Size(1060, 680);
        Size = new Size(1340, 840);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(13, 17, 23);

        ApplyImmersiveDarkTitleBar(true);

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(13, 17, 23)
        };
        Controls.Add(_webView);

        _trayIcon = BuildTrayIcon();

        // 24/7 Background Auto-RAM Rescue Watchdog (checks every 20s, 3-min cooldown)
        _autoRamTimer = new System.Windows.Forms.Timer { Interval = 20_000 };
        _autoRamTimer.Tick += (_, _) => RunAutoRamWatchdogTick();
        _autoRamTimer.Start();

        Load += async (_, _) => await InitializeWebViewAsync();
        FormClosing += OnFormClosing;
    }

    private NotifyIcon BuildTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Mở WinCare Studio", null, (_, _) => RestoreFromTray());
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
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_exiting && e.CloseReason == CloseReason.UserClosing && _dispatcher.Preferences.GetPreferences().MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _autoRamTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }

    private void ApplyImmersiveDarkTitleBar(bool dark)
    {
        try
        {
            int enabled = dark ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref enabled, sizeof(int));
        }
        catch { }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
