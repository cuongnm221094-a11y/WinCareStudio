using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;
using WinCare.Core.Models;
using WinCare.Core.Services;

namespace WinCare.Desktop;

/// <summary>
/// MSI Afterburner / RTSS-style hardware monitoring HUD overlay.
/// Uses Win32 UpdateLayeredWindow (32-bit premultiplied ARGB) for true per-pixel transparency,
/// WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT so it floats cleanly
/// over all applications & borderless games without stealing focus or appearing in Alt+Tab.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OsdOverlayForm : Form
{
    private const int WsExTopMost = 0x00000008;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExLayered = 0x00080000;
    private const int WsExNoActivate = 0x08000000;
    private const int GwlExStyle = -20;

    private static readonly IntPtr HwndTopMost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpShowWindow = 0x0040;
    private const byte AcSrcOver = 0x00;
    private const byte AcSrcAlpha = 0x01;
    private const int UlwAlpha = 0x02;

    private readonly HudTelemetryService _telemetry;
    private readonly Action<int, int>? _onCustomPositionDragged;
    private readonly System.Windows.Forms.Timer _refreshTimer;

    private HudOverlaySettings _settings = new();
    private HudTelemetrySample? _lastSample;
    private int _tickCounter;
    private bool _dragging;
    private Point _dragStartMouse;
    private Point _dragStartForm;

    public OsdOverlayForm(
        HudTelemetryService telemetry,
        HudOverlaySettings initialSettings,
        Action<int, int>? onCustomPositionDragged = null)
    {
        _telemetry = telemetry;
        _settings = PreferencesStore.NormalizeHud(initialSettings);
        _onCustomPositionDragged = onCustomPositionDragged;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(260, 140);

        _refreshTimer = new System.Windows.Forms.Timer
        {
            Interval = Math.Clamp(_settings.RefreshIntervalMs, 250, 2000)
        };
        _refreshTimer.Tick += (_, _) => TickAndRender();

        MouseDown += OnOverlayMouseDown;
        MouseMove += OnOverlayMouseMove;
        MouseUp += OnOverlayMouseUp;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExTopMost | WsExToolWindow | WsExLayered | WsExNoActivate;
            if (_settings?.ClickThrough ?? true)
                cp.ExStyle |= WsExTransparent;
            return cp;
        }
    }

    public void ApplySettings(HudOverlaySettings settings)
    {
        _settings = PreferencesStore.NormalizeHud(settings);
        _refreshTimer.Interval = Math.Clamp(_settings.RefreshIntervalMs, 250, 2000);

        if (IsHandleCreated)
        {
            ApplyClickThroughStyle(_settings.ClickThrough);
        }

        if (_settings.Enabled)
        {
            _telemetry.StartHighFrequencyMonitoring();
            if (!Visible) Show();
            EnsureTopMost();
            if (!_refreshTimer.Enabled) _refreshTimer.Start();
            TickAndRender();
        }
        else
        {
            _refreshTimer.Stop();
            _telemetry.StopHighFrequencyMonitoring();
            if (Visible) Hide();
        }
    }

    private void ApplyClickThroughStyle(bool clickThrough)
    {
        try
        {
            var exStyle = GetWindowLongPtr(Handle, GwlExStyle).ToInt64();
            if (clickThrough)
                exStyle |= WsExTransparent;
            else
                exStyle &= ~WsExTransparent;
            exStyle |= WsExTopMost | WsExToolWindow | WsExLayered | WsExNoActivate;
            SetWindowLongPtr(Handle, GwlExStyle, new IntPtr(exStyle));
        }
        catch { }
    }

    private void TickAndRender()
    {
        if (IsDisposed || !Visible) return;
        try
        {
            _lastSample = _telemetry.Sample();
            RenderLayeredBitmap(_lastSample);
            if (++_tickCounter % 4 == 0)
            {
                EnsureTopMost();
            }
        }
        catch { }
    }

    private void EnsureTopMost()
    {
        if (!IsHandleCreated || IsDisposed) return;
        try
        {
            SetWindowPos(Handle, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
        }
        catch { }
    }

    internal Bitmap CreateOverlayBitmap(HudTelemetrySample sample)
    {
        float dpiScale = Math.Max(1f, DeviceDpi / 96f);
        float scale = (float)_settings.Scale * dpiScale;

        return _settings.Style == "compact"
            ? DrawCompactBarBitmap(sample, scale)
            : DrawPanelBitmap(sample, scale, isGlass: _settings.Style == "glass");
    }

    private void RenderLayeredBitmap(HudTelemetrySample sample)
    {
        if (!IsHandleCreated || IsDisposed) return;

        using var bmp = CreateOverlayBitmap(sample);
        PositionFormForSize(bmp.Width, bmp.Height);
        PushBitmapToLayeredWindow(bmp);
    }

    private Bitmap DrawPanelBitmap(HudTelemetrySample s, float scale, bool isGlass)
    {
        var rows = BuildMetricRows(s);
        bool showGraph = _settings.ShowFps && _settings.ShowFrametimeGraph;

        int padX = (int)Math.Round(12 * scale);
        int padY = (int)Math.Round(9 * scale);
        int headerH = isGlass ? (int)Math.Round(20 * scale) : 0;
        int rowH = (int)Math.Round(21 * scale);
        int graphH = showGraph ? (int)Math.Round(34 * scale) : 0;
        int graphGap = showGraph ? (int)Math.Round(7 * scale) : 0;
        int width = (int)Math.Round((isGlass ? 268 : 254) * scale);
        int height = padY * 2 + headerH + Math.Max(1, rows.Count) * rowH + graphGap + graphH;

        var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.CompositingQuality = CompositingQuality.HighQuality;
        g.Clear(Color.Transparent);

        int bgAlpha = (int)Math.Round(Math.Clamp(_settings.BackgroundOpacity, 0, 95) * 2.55);
        float radius = (isGlass ? 10f : 7f) * scale;

        if (bgAlpha > 0)
        {
            var bgRect = new RectangleF(0.5f, 0.5f, width - 1f, height - 1f);
            using var bgPath = CreateRoundedRect(bgRect, radius);
            var baseBg = isGlass ? Color.FromArgb(bgAlpha, 11, 16, 24) : Color.FromArgb(bgAlpha, 8, 10, 14);
            using var bgBrush = new SolidBrush(baseBg);
            g.FillPath(bgBrush, bgPath);

            int borderAlpha = Math.Min(190, bgAlpha + 35);
            var borderColor = isGlass ? Color.FromArgb(borderAlpha, 72, 130, 195) : Color.FromArgb(Math.Min(120, borderAlpha), 255, 255, 255);
            using var borderPen = new Pen(borderColor, 1f);
            g.DrawPath(borderPen, bgPath);
        }

        using var labelFont = new Font("Consolas", 10.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        using var valueFont = new Font("Consolas", 11.2f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        using var smallFont = new Font("Segoe UI", 9.0f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

        float y = padY;
        if (isGlass)
        {
            using var titleBrush = new SolidBrush(Color.FromArgb(205, 190, 210, 232));
            g.DrawString("WinCare OSD", smallFont, titleBrush, padX, y);

            string badgeText = $"{s.FpsSource} • {s.DisplayRefreshHz}Hz";
            var badgeSize = g.MeasureString(badgeText, smallFont);
            using var badgeBrush = new SolidBrush(Color.FromArgb(195, 110, 200, 255));
            g.DrawString(badgeText, smallFont, badgeBrush, width - padX - badgeSize.Width, y);
            y += headerH;
        }

        foreach (var row in rows)
        {
            if (isGlass)
            {
                using var barBrush = new SolidBrush(row.Accent);
                g.FillRectangle(barBrush, padX, y + 3f * scale, 3f * scale, 13f * scale);
            }

            float labelX = isGlass ? padX + 8f * scale : padX;
            DrawOutlinedText(g, row.Label, labelFont, row.Accent, labelX, y + 2f * scale);

            var valSize = g.MeasureString(row.Value, valueFont);
            float valX = Math.Max(labelX + 42f * scale, width - padX - valSize.Width);
            DrawOutlinedText(g, row.Value, valueFont, row.ValueColor, valX, y + 1.5f * scale);

            y += rowH;
        }

        if (showGraph)
        {
            y += graphGap;
            var graphRect = new RectangleF(padX, y, width - padX * 2, graphH);
            DrawFrametimeGraph(g, graphRect, s, scale);
        }

        return bmp;
    }

    private Bitmap DrawCompactBarBitmap(HudTelemetrySample s, float scale)
    {
        var parts = new List<(string Text, Color Color)>();

        if (_settings.ShowFps)
        {
            string fpsTxt = s.Fps >= 1
                ? $"FPS {s.Fps:0} ({s.FrametimeMs:0.0}ms)"
                : $"FPS -- ({s.DisplayRefreshHz}Hz)";
            parts.Add((fpsTxt, Color.FromArgb(255, 250, 204, 21)));
        }
        if (_settings.ShowGpu)
        {
            string gpuTxt = s.GpuTempC.HasValue
                ? $"GPU {s.GpuUsagePercent:0}% {s.GpuTempC.Value:0}°C"
                : $"GPU {s.GpuUsagePercent:0}%";
            parts.Add((gpuTxt, Color.FromArgb(255, 255, 159, 67)));
        }
        if (_settings.ShowCpu)
        {
            string cpuTxt = s.CpuTempC.HasValue
                ? $"CPU {s.CpuUsagePercent:0}% {s.CpuTempC.Value:0}°C"
                : $"CPU {s.CpuUsagePercent:0}%";
            parts.Add((cpuTxt, Color.FromArgb(255, 56, 189, 248)));
        }
        if (_settings.ShowRam)
        {
            parts.Add(($"RAM {s.RamUsedGb:0.1}/{s.RamTotalGb:0}G", Color.FromArgb(255, 52, 211, 153)));
        }

        if (parts.Count == 0)
            parts.Add(("WinCare OSD", Color.White));

        using var font = new Font("Consolas", 11.2f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        float padX = 11f * scale;
        float padY = 7f * scale;
        float sepW = 14f * scale;

        float totalTextW = 0;
        float maxH = 16f * scale;
        using (var tmpBmp = new Bitmap(1, 1))
        using (var tg = Graphics.FromImage(tmpBmp))
        {
            for (int i = 0; i < parts.Count; i++)
            {
                var sz = tg.MeasureString(parts[i].Text, font);
                totalTextW += sz.Width;
                if (sz.Height > maxH) maxH = sz.Height;
                if (i < parts.Count - 1) totalTextW += sepW;
            }
        }

        int width = Math.Max(140, (int)Math.Ceiling(totalTextW + padX * 2 + 4));
        int height = Math.Max(28, (int)Math.Ceiling(maxH + padY * 2));

        var bmp = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        int bgAlpha = (int)Math.Round(Math.Clamp(_settings.BackgroundOpacity, 0, 95) * 2.55);
        if (bgAlpha > 0)
        {
            using var path = CreateRoundedRect(new RectangleF(0.5f, 0.5f, width - 1f, height - 1f), 7f * scale);
            using var brush = new SolidBrush(Color.FromArgb(bgAlpha, 10, 14, 20));
            g.FillPath(brush, path);
            using var pen = new Pen(Color.FromArgb(Math.Min(160, bgAlpha + 25), 255, 255, 255), 1f);
            g.DrawPath(pen, path);
        }

        float x = padX;
        float textY = (height - maxH) / 2f;
        for (int i = 0; i < parts.Count; i++)
        {
            DrawOutlinedText(g, parts[i].Text, font, parts[i].Color, x, textY);
            x += g.MeasureString(parts[i].Text, font).Width;
            if (i < parts.Count - 1)
            {
                using var sepBrush = new SolidBrush(Color.FromArgb(140, 180, 195, 210));
                g.DrawString("│", font, sepBrush, x + 2f * scale, textY);
                x += sepW;
            }
        }

        return bmp;
    }

    private List<(string Label, string Value, Color Accent, Color ValueColor)> BuildMetricRows(HudTelemetrySample s)
    {
        var rows = new List<(string, string, Color, Color)>();

        if (_settings.ShowGpu)
        {
            var tempPart = s.GpuTempC.HasValue ? $"{s.GpuTempC.Value:0}°C  " : "";
            var vramPart = s.GpuVramTotalGb > 0.1 ? $"{s.GpuVramUsedGb:0.1}/{s.GpuVramTotalGb:0}G" : "";
            var val = $"{tempPart}{s.GpuUsagePercent,3:0}%  {vramPart}".Trim();
            var valColor = s.GpuTempC >= 85 ? Color.FromArgb(255, 248, 113, 113) : Color.FromArgb(255, 255, 242, 224);
            rows.Add(("GPU", val, Color.FromArgb(255, 255, 159, 28), valColor));
        }

        if (_settings.ShowCpu)
        {
            var tempPart = s.CpuTempC.HasValue ? $"{s.CpuTempC.Value:0}°C  " : "";
            var val = $"{tempPart}{s.CpuUsagePercent,3:0}%";
            var valColor = s.CpuUsagePercent >= 90 ? Color.FromArgb(255, 248, 113, 113) : Color.FromArgb(255, 224, 242, 254);
            rows.Add(("CPU", val, Color.FromArgb(255, 56, 189, 248), valColor));
        }

        if (_settings.ShowRam)
        {
            var val = $"{s.RamUsedGb:0.1}/{s.RamTotalGb:0} GB ({s.RamPercent:0}%)";
            var valColor = s.RamPercent >= 88 ? Color.FromArgb(255, 248, 113, 113) : Color.FromArgb(255, 209, 250, 229);
            rows.Add(("RAM", val, Color.FromArgb(255, 52, 211, 153), valColor));
        }

        if (_settings.ShowFps)
        {
            string val;
            if (s.Fps >= 1)
            {
                val = s.FpsSource == "DXGI" && s.OnePercentLowFps >= 1
                    ? $"{s.Fps,3:0}  {s.FrametimeMs:0.0}ms  1%:{s.OnePercentLowFps:0}"
                    : $"{s.Fps,3:0}  {s.FrametimeMs:0.0}ms ({s.FpsSource})";
            }
            else
            {
                val = $"Idle ({s.DisplayRefreshHz}Hz)";
            }

            var fpsColor = s.Fps >= 60 ? Color.FromArgb(255, 134, 239, 172)
                : s.Fps >= 30 ? Color.FromArgb(255, 253, 224, 71)
                : Color.FromArgb(255, 254, 240, 138);
            rows.Add(("FPS", val, Color.FromArgb(255, 250, 204, 21), fpsColor));
        }

        if (rows.Count == 0)
            rows.Add(("OSD", "Active", Color.FromArgb(255, 47, 155, 255), Color.White));

        return rows;
    }

    private static void DrawFrametimeGraph(Graphics g, RectangleF rect, HudTelemetrySample s, float scale)
    {
        using var bgBrush = new SolidBrush(Color.FromArgb(95, 0, 0, 0));
        using var borderPen = new Pen(Color.FromArgb(75, 255, 255, 255), 1f);
        g.FillRectangle(bgBrush, rect);
        g.DrawRectangle(borderPen, rect.X, rect.Y, rect.Width, rect.Height);

        // 16.6ms (60 FPS) guide line
        float maxMs = 40f;
        float guide16Y = rect.Bottom - (16.6f / maxMs) * rect.Height;
        using var guidePen = new Pen(Color.FromArgb(65, 134, 239, 172), 1f) { DashStyle = DashStyle.Dot };
        g.DrawLine(guidePen, rect.Left + 1, guide16Y, rect.Right - 1, guide16Y);

        var hist = s.FrametimeHistoryMs;
        if (hist != null && hist.Count >= 2)
        {
            var pts = new PointF[hist.Count];
            float stepX = (rect.Width - 4f) / Math.Max(1, hist.Count - 1);
            for (int i = 0; i < hist.Count; i++)
            {
                float ms = (float)Math.Clamp(hist[i], 1.0, maxMs);
                float px = rect.Left + 2f + i * stepX;
                float py = rect.Bottom - 2f - (ms / maxMs) * (rect.Height - 4f);
                pts[i] = new PointF(px, py);
            }
            using var linePen = new Pen(Color.FromArgb(245, 250, 204, 21), Math.Max(1.3f, 1.5f * scale));
            g.DrawLines(linePen, pts);
        }

        using var miniFont = new Font("Consolas", 8.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        var label = s.FrametimeMs > 0 ? $"FT {s.FrametimeMs:0.0}ms" : "FRAMETIME";
        DrawOutlinedText(g, label, miniFont, Color.FromArgb(225, 220, 230, 240), rect.Left + 3f, rect.Top + 2f);
    }

    private static void DrawOutlinedText(Graphics g, string text, Font font, Color color, float x, float y)
    {
        // Crisp 4-direction dark outline guarantees readability over bright white or dark game scenes
        using var shadowBrush = new SolidBrush(Color.FromArgb(220, 0, 0, 0));
        g.DrawString(text, font, shadowBrush, x - 1f, y);
        g.DrawString(text, font, shadowBrush, x + 1f, y);
        g.DrawString(text, font, shadowBrush, x, y - 1f);
        g.DrawString(text, font, shadowBrush, x, y + 1f);
        g.DrawString(text, font, shadowBrush, x + 1f, y + 1f);

        using var fgBrush = new SolidBrush(color);
        g.DrawString(text, font, fgBrush, x, y);
    }

    private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        float d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height)));
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void PositionFormForSize(int width, int height)
    {
        if (_dragging) return;
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        const int margin = 14;

        Point target = _settings.Position switch
        {
            "top-right" => new Point(area.Right - width - margin, area.Top + margin),
            "bottom-left" => new Point(area.Left + margin, area.Bottom - height - margin),
            "bottom-right" => new Point(area.Right - width - margin, area.Bottom - height - margin),
            "custom" => new Point(
                Math.Clamp(_settings.CustomX, area.Left, Math.Max(area.Left, area.Right - width)),
                Math.Clamp(_settings.CustomY, area.Top, Math.Max(area.Top, area.Bottom - height))),
            _ => new Point(area.Left + margin, area.Top + margin) // default: top-left
        };

        if (Location != target || Size.Width != width || Size.Height != height)
        {
            Location = target;
            Size = new Size(width, height);
        }
    }

    private void PushBitmapToLayeredWindow(Bitmap bitmap)
    {
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            screenDc = GetDC(IntPtr.Zero);
            memDc = CreateCompatibleDC(screenDc);
            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            oldBitmap = SelectObject(memDc, hBitmap);

            var size = new NativeSize { cx = bitmap.Width, cy = bitmap.Height };
            var topPos = new NativePoint { x = Left, y = Top };
            var srcPos = new NativePoint { x = 0, y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = AcSrcOver,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AcSrcAlpha
            };

            UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref srcPos, 0, ref blend, UlwAlpha);
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBitmap);
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private void OnOverlayMouseDown(object? sender, MouseEventArgs e)
    {
        if (_settings.ClickThrough || e.Button != MouseButtons.Left) return;
        _dragging = true;
        _dragStartMouse = Cursor.Position;
        _dragStartForm = Location;
    }

    private void OnOverlayMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var cur = Cursor.Position;
        Location = new Point(_dragStartForm.X + (cur.X - _dragStartMouse.X), _dragStartForm.Y + (cur.Y - _dragStartMouse.Y));
    }

    private void OnOverlayMouseUp(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _settings = _settings with { Position = "custom", CustomX = Left, CustomY = Top };
        _onCustomPositionDragged?.Invoke(Left, Top);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refreshTimer?.Stop();
            _refreshTimer?.Dispose();
            _telemetry?.StopHighFrequencyMonitoring();
        }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int cx; public int cy; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, ref NativePoint pptDst, ref NativeSize psize,
        IntPtr hdcSrc, ref NativePoint pptSrc, uint crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern IntPtr GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong32(hWnd, nIndex);

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong32(hWnd, nIndex, dwNewLong);
}
