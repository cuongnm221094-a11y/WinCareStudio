import { rpc, isNativeDesktop } from "../bridge.js";
import { drawPingChart } from "../charts.js";
import { escapeHtml } from "../i18n.js";
import { copyToClipboard } from "../authorDonate.js";
import { buildWifiQrPayload, renderQrSvg } from "../qrCanvas.js";

let activeSubTab = "dns";
let pingHistory = [];
let pingTimer = null;
let selectedAdapterName = null;

export function setNetworkSubTab(tab) {
  if (["dns", "wifi"].includes(tab)) activeSubTab = tab;
}

export function stopNetworkPingLoop() {
  if (pingTimer) {
    clearInterval(pingTimer);
    pingTimer = null;
  }
}

function getSelectedAdapter(adapters) {
  if (!adapters || adapters.length === 0) return null;
  if (selectedAdapterName) {
    const match = adapters.find((a) => a.name === selectedAdapterName);
    if (match) return match;
  }
  selectedAdapterName = adapters[0].name;
  return adapters[0];
}

function isPresetActive(adapter, preset) {
  if (!adapter || !preset) return false;
  const current = adapter.dnsServers || [];
  if (preset.id === "dhcp") return current.length === 0;
  return current.length > 0 && current[0] === preset.primaryV4;
}

export async function renderNetworkView(container, ctx) {
  const isVi = ctx.lang === "vi";
  stopNetworkPingLoop();

  container.innerHTML = `
    <div class="view-container">
      <div class="subtabs">
        <button type="button" class="subtab-btn ${activeSubTab === "dns" ? "active" : ""}" data-net-sub="dns">
          🌐 ${isVi ? "Card Mạng, Đổi DNS & Ping" : "Adapters, DNS & Live Ping"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "wifi" ? "active" : ""}" data-net-sub="wifi">
          📶 ${isVi ? "Quản Lý Wi-Fi, Mật Khẩu & Mã QR" : "Wi-Fi Profiles, Passwords & QR"}
        </button>
      </div>
      <div id="networkSubPanel"></div>
    </div>
  `;

  container.querySelectorAll("[data-net-sub]").forEach((btn) => {
    btn.onclick = () => {
      activeSubTab = btn.dataset.netSub;
      renderNetworkView(container, ctx);
    };
  });

  const panel = document.getElementById("networkSubPanel");
  if (activeSubTab === "wifi") {
    await renderWifiTab(panel, ctx);
  } else {
    await renderDnsPingTab(panel, ctx);
  }
}

async function renderDnsPingTab(container, ctx) {
  const isVi = ctx.lang === "vi";

  let [adapters, presets] = await Promise.all([
    rpc("network.adapters"),
    rpc("network.presets")
  ]);

  const formatAdapterOption = (a) => {
    const speedPart = a.speedMbps > 0 ? `${a.speedMbps} Mbps` : a.status;
    const netTag = a.hasInternetGateway
      ? (isVi ? "Đang có mạng" : "Online")
      : (isVi ? "Không có Gateway" : "No Gateway");
    const virtTag = a.isVirtual ? " • Virtual" : "";
    return `${a.name} — ${a.ipV4} (${speedPart} • ${netTag}${virtTag})`;
  };

  container.innerHTML = `
      <div class="grid-2">
        <!-- DNS Switcher & Adapter Specs -->
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🌐 ${isVi ? "Card Mạng & Đổi DNS An Toàn 1-Click" : "Network Adapter & Safe 1-Click DNS"}</div>
              <div class="card-desc">${isVi ? "Tự động xin quyền Administrator (UAC) nếu cần • Dùng Set-DnsClientServerAddress + netsh chuẩn Windows" : "Auto-elevates via UAC when needed • Uses Set-DnsClientServerAddress + validated netsh fallback"}</div>
            </div>
            <button type="button" class="btn btn-sm" id="btnFlushNet">♻️ ${isVi ? "Reset DNS / Winsock" : "Flush Stack"}</button>
          </div>

          <div>
            <label class="field-label">${isVi ? "Chọn Card Mạng Đang Dùng (tự ưu tiên card có Internet)" : "Active Network Adapter (internet-connected first)"}</label>
            <div class="input-row">
              <select class="select" id="selNetAdapter"></select>
              <button type="button" class="btn btn-sm" id="btnRefreshAdapters" title="${isVi ? "Làm mới danh sách card mạng" : "Refresh adapters"}">↻ ${isVi ? "Làm mới" : "Refresh"}</button>
            </div>
          </div>

          <div id="adapterWarningBox" style="display:none;padding:10px 12px;border-radius:var(--radius-sm);background:var(--warning-soft);color:var(--warning);font-size:12.5px;line-height:1.45;"></div>

          <div class="kv-grid" id="adapterSpecsBox"></div>

          <div class="list-stack" id="dnsPresetsList"></div>

          <div style="border-top:1px solid var(--border-subtle);padding-top:12px;display:flex;flex-direction:column;gap:8px;">
            <label class="field-label" style="margin-bottom:0;">⚙️ ${isVi ? "DNS Tùy Chỉnh (Custom IPv4)" : "Custom IPv4 DNS"}</label>
            <div class="input-row">
              <input type="text" class="input mono" id="inpCustomDns1" placeholder="${isVi ? "DNS Chính (vd: 1.1.1.1)" : "Primary (e.g. 1.1.1.1)"}" />
              <input type="text" class="input mono" id="inpCustomDns2" placeholder="${isVi ? "DNS Phụ (vd: 1.0.0.1)" : "Secondary (optional)"}" />
              <button type="button" class="btn btn-primary btn-sm" id="btnApplyCustomDns">${isVi ? "Áp dụng" : "Apply"}</button>
            </div>
          </div>
        </section>

        <!-- Real-Time Ping Oscilloscope -->
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">📡 ${isVi ? "Đo Độ Trễ Mạng (Live Ping & Jitter)" : "Live Ping & Jitter Monitor"}</div>
              <div class="card-desc">${isVi ? "Kiểm tra ổn định đường truyền thực tế tới Cloudflare, Google hoặc máy chủ game" : "Real-time round-trip latency and packet loss monitor"}</div>
            </div>
            <span class="badge badge-success mono" id="pingLatestBadge">Ready</span>
          </div>

          <div class="input-row">
            <input type="text" class="input mono" id="inpPingHost" value="1.1.1.1" placeholder="1.1.1.1 / 8.8.8.8 / google.com" />
            <button type="button" class="btn btn-primary" id="btnStartPing">${isVi ? "Bắt đầu đo" : "Start Ping"}</button>
            <button type="button" class="btn" id="btnStopPing" disabled>${isVi ? "Dừng" : "Stop"}</button>
          </div>

          <div style="display:flex;gap:6px;flex-wrap:wrap;">
            ${["1.1.1.1", "8.8.8.8", "9.9.9.9", "github.com"].map((h) => `<button type="button" class="btn btn-sm" data-quick-host="${h}">${h}</button>`).join("")}
          </div>

          <canvas id="pingCanvas" class="ping-canvas"></canvas>

          <div class="grid-3">
            <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
              <span class="mini-stat-label">${isVi ? "Trung bình (Avg)" : "Average"}</span>
              <span class="mini-stat-value mono" id="pingAvg">-- ms</span>
            </div>
            <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
              <span class="mini-stat-label">${isVi ? "Thấp / Cao" : "Min / Max"}</span>
              <span class="mini-stat-value mono" id="pingMinMax">-- / --</span>
            </div>
            <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
              <span class="mini-stat-label">${isVi ? "Mất gói (Loss)" : "Packet Loss"}</span>
              <span class="mini-stat-value mono" id="pingLoss">0%</span>
            </div>
          </div>
        </section>
      </div>
    </div>
  `;

  const selEl = document.getElementById("selNetAdapter");
  const warnEl = document.getElementById("adapterWarningBox");
  const specsEl = document.getElementById("adapterSpecsBox");
  const presetsEl = document.getElementById("dnsPresetsList");

  const setBusy = (busy) => {
    container.querySelectorAll("[data-dns-preset], #btnApplyCustomDns, #btnFlushNet, #btnRefreshAdapters").forEach((el) => {
      el.disabled = busy;
    });
  };

  const renderAdapterSection = () => {
    const active = getSelectedAdapter(adapters);

    if (adapters.length > 0) {
      selEl.innerHTML = adapters
        .map((a) => `<option value="${escapeHtml(a.name)}" ${active && a.name === active.name ? "selected" : ""}>${escapeHtml(formatAdapterOption(a))}</option>`)
        .join("");
    } else {
      selEl.innerHTML = `<option value="Ethernet">Ethernet (Default)</option>`;
    }

    if (active) {
      const isApipa = (active.ipV4 || "").startsWith("169.254.");
      if (!active.hasInternetGateway || isApipa) {
        warnEl.style.display = "block";
        warnEl.innerHTML = isVi
          ? `⚠️ <strong>Lưu ý:</strong> Card <code>${escapeHtml(active.name)}</code> hiện chưa có Default Gateway${isApipa ? " (IP tự cấp 169.254.x.x)" : ""}. Nếu bạn đang dùng Wi-Fi hoặc card mạng khác, hãy chọn đúng card có nhãn <strong>Đang có mạng</strong> ở danh sách trên trước khi đổi DNS.`
          : `⚠️ <strong>Note:</strong> Adapter <code>${escapeHtml(active.name)}</code> currently has no Default Gateway${isApipa ? " (APIPA 169.254.x.x)" : ""}. Select your active internet adapter above before switching DNS.`;
      } else {
        warnEl.style.display = "none";
      }

      const dnsText = active.dnsServers && active.dnsServers.length > 0
        ? active.dnsServers.join(", ")
        : (isVi ? "DHCP Auto (Tự động)" : "DHCP Auto");

      specsEl.innerHTML = `
        <div class="kv-k">${isVi ? "Thiết bị mạng" : "Device"}</div>
        <div class="kv-v" style="font-size:12.5px;">${escapeHtml(active.description || active.name)}${active.interfaceIndex > 0 ? ` <span class="mono" style="color:var(--text-muted);">(IF #${active.interfaceIndex})</span>` : ""}</div>
        <div class="kv-k">IPv4 / Gateway</div>
        <div class="kv-v mono">${escapeHtml(active.ipV4)} / ${escapeHtml(active.gateway)}</div>
        <div class="kv-k">MAC Address</div>
        <div class="kv-v mono">${escapeHtml(active.macAddress)}</div>
        <div class="kv-k">${isVi ? "DNS hiện tại" : "Current DNS"}</div>
        <div class="kv-v mono" style="color:var(--accent);font-weight:700;">${escapeHtml(dnsText)}</div>
      `;
    } else {
      warnEl.style.display = "none";
      specsEl.innerHTML = "";
    }

    presetsEl.innerHTML = presets.map((p) => {
      const matched = isPresetActive(active, p);
      return `
        <div class="list-row">
          <div class="row-main">
            <div class="row-title">
              <span>${escapeHtml(p.name)}</span>
              <span class="badge ${matched ? "badge-success" : "badge-accent"}">${matched ? (isVi ? "✓ Đang dùng" : "✓ Active") : escapeHtml(p.tag)}</span>
            </div>
            <div class="row-sub mono">${p.primaryV4 ? `${p.primaryV4} • ${p.secondaryV4}` : "Automatic ISP DHCP"}</div>
          </div>
          <button type="button" class="btn ${matched ? "" : "btn-primary"} btn-sm" data-dns-preset="${escapeHtml(p.id)}">${isVi ? "Áp dụng" : "Apply"}</button>
        </div>
      `;
    }).join("");

    presetsEl.querySelectorAll("[data-dns-preset]").forEach((btn) => {
      btn.onclick = async () => {
        const current = getSelectedAdapter(adapters);
        const adapterName = selEl.value || current?.name || "Ethernet";
        const interfaceIndex = current?.interfaceIndex || 0;
        const origLabel = btn.textContent;
        setBusy(true);
        btn.textContent = isVi ? "Đang áp dụng..." : "Applying...";
        try {
          const res = await rpc("network.setDns", {
            adapter: adapterName,
            interfaceIndex,
            presetId: btn.dataset.dnsPreset
          });
          ctx.toast(res.message || (res.success ? "OK" : "Error"), res.success ? "success" : "error");
          if (res.data?.adapters && Array.isArray(res.data.adapters)) {
            adapters = res.data.adapters;
          } else {
            adapters = await rpc("network.adapters");
          }
          renderAdapterSection();
        } catch (err) {
          ctx.toast(err.message || String(err), "error");
        } finally {
          setBusy(false);
          if (btn.isConnected) btn.textContent = origLabel;
        }
      };
    });
  };

  renderAdapterSection();

  selEl.onchange = () => {
    selectedAdapterName = selEl.value;
    renderAdapterSection();
  };

  document.getElementById("btnRefreshAdapters").onclick = async () => {
    setBusy(true);
    try {
      adapters = await rpc("network.adapters");
      renderAdapterSection();
      ctx.toast(isVi ? "Đã làm mới thông tin card mạng & DNS." : "Refreshed network adapters.", "info");
    } catch (err) {
      ctx.toast(err.message || String(err), "error");
    } finally {
      setBusy(false);
    }
  };

  document.getElementById("btnApplyCustomDns").onclick = async () => {
    const primaryV4 = document.getElementById("inpCustomDns1").value.trim();
    const secondaryV4 = document.getElementById("inpCustomDns2").value.trim();
    if (!primaryV4) {
      ctx.toast(isVi ? "Vui lòng nhập ít nhất DNS chính (Primary IPv4)." : "Please enter Primary IPv4 DNS.", "error");
      return;
    }
    const current = getSelectedAdapter(adapters);
    const adapterName = selEl.value || current?.name || "Ethernet";
    const interfaceIndex = current?.interfaceIndex || 0;
    const btn = document.getElementById("btnApplyCustomDns");
    const orig = btn.textContent;
    setBusy(true);
    btn.textContent = isVi ? "Đang áp dụng..." : "Applying...";
    try {
      const res = await rpc("network.setCustomDns", {
        adapter: adapterName,
        interfaceIndex,
        primaryV4,
        secondaryV4
      });
      ctx.toast(res.message || (res.success ? "OK" : "Error"), res.success ? "success" : "error");
      if (res.data?.adapters && Array.isArray(res.data.adapters)) {
        adapters = res.data.adapters;
      } else {
        adapters = await rpc("network.adapters");
      }
      renderAdapterSection();
    } catch (err) {
      ctx.toast(err.message || String(err), "error");
    } finally {
      setBusy(false);
      if (btn.isConnected) btn.textContent = orig;
    }
  };

  drawPingChart(document.getElementById("pingCanvas"), pingHistory);

  const runSinglePing = async () => {
    const host = document.getElementById("inpPingHost")?.value?.trim();
    if (!host) return;
    const res = await rpc("network.ping", { host });
    pingHistory.push(res);
    if (pingHistory.length > 30) pingHistory.shift();

    const canvas = document.getElementById("pingCanvas");
    if (!canvas) { stopNetworkPingLoop(); return; }
    drawPingChart(canvas, pingHistory);

    const badge = document.getElementById("pingLatestBadge");
    if (badge) {
      badge.textContent = res.success ? `${res.roundtripMs} ms` : res.status;
      badge.className = `badge mono ${res.success ? "badge-success" : "badge-danger"}`;
    }

    const okSamples = pingHistory.filter((x) => x.success).map((x) => x.roundtripMs);
    const lossPct = Math.round(((pingHistory.length - okSamples.length) / pingHistory.length) * 100);
    if (okSamples.length > 0) {
      const avg = Math.round(okSamples.reduce((a, b) => a + b, 0) / okSamples.length);
      document.getElementById("pingAvg").textContent = `${avg} ms`;
      document.getElementById("pingMinMax").textContent = `${Math.min(...okSamples)} / ${Math.max(...okSamples)} ms`;
    }
    document.getElementById("pingLoss").textContent = `${lossPct}%`;
  };

  document.getElementById("btnStartPing").onclick = async () => {
    pingHistory = [];
    document.getElementById("btnStartPing").disabled = true;
    document.getElementById("btnStopPing").disabled = false;
    await runSinglePing();
    pingTimer = setInterval(runSinglePing, 1400);
  };

  document.getElementById("btnStopPing").onclick = () => {
    stopNetworkPingLoop();
    document.getElementById("btnStartPing").disabled = false;
    document.getElementById("btnStopPing").disabled = true;
  };

  container.querySelectorAll("[data-quick-host]").forEach((b) => {
    b.onclick = () => { document.getElementById("inpPingHost").value = b.dataset.quickHost; };
  });

  document.getElementById("btnFlushNet").onclick = async () => {
    setBusy(true);
    try {
      const res = await rpc("network.flush");
      ctx.toast(res.message || (res.success ? "OK" : "Error"), res.success ? "success" : "error");
    } catch (err) {
      ctx.toast(err.message || String(err), "error");
    } finally {
      setBusy(false);
    }
  };
}

async function renderWifiTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  panel.innerHTML = `<section class="card"><div class="card-desc">${isVi ? "Đang đọc thông tin Wi-Fi & hồ sơ đã lưu trên Windows..." : "Reading saved Wi-Fi interfaces & profiles..."}</div></section>`;

  let report = await rpc("wifi.overview");
  let filterText = "";
  const revealed = new Set();
  let qrProfileName = null;

  const renderWifiUi = () => {
    const iface = report.activeInterface || {};
    const profiles = report.profiles || [];
    const q = filterText.trim().toLowerCase();
    const filtered = profiles.filter((p) => !q || p.name.toLowerCase().includes(q) || (p.authentication || "").toLowerCase().includes(q));
    const qrTarget = qrProfileName ? profiles.find((p) => p.name === qrProfileName) : null;

    panel.innerHTML = `
      <div style="display:flex;flex-direction:column;gap:16px;">
        <!-- Live Wi-Fi Connection Banner -->
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">📶 ${isVi ? "Trạng Thái Kết Nối Wi-Fi Hiện Tại" : "Active Wi-Fi Connection"}</div>
              <div class="card-desc">${escapeHtml(iface.adapterName || (isVi ? "Bộ thu sóng Wi-Fi Windows" : "Windows WLAN Interface"))}</div>
            </div>
            <div style="display:flex;gap:8px;flex-wrap:wrap;">
              <button type="button" class="btn btn-sm" id="btnWifiExport">💾 ${isVi ? "Sao lưu tất cả hồ sơ" : "Export Profiles"}</button>
              <button type="button" class="btn btn-sm" id="btnWifiRefresh">↻ ${isVi ? "Làm mới" : "Refresh"}</button>
            </div>
          </div>

          ${iface.connected ? `
            <div class="grid-4">
              <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
                <span class="mini-stat-label">SSID</span>
                <span class="mini-stat-value" style="color:var(--success);">${escapeHtml(iface.ssid)}</span>
                <span style="font-size:11px;color:var(--text-muted);">${escapeHtml(iface.authentication || "")} ${iface.cipher ? `• ${escapeHtml(iface.cipher)}` : ""}</span>
              </div>
              <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
                <span class="mini-stat-label">${isVi ? "Cường độ sóng" : "Signal Strength"}</span>
                <span class="mini-stat-value mono">${iface.signalPercent}%</span>
                <span style="font-size:11px;color:var(--text-muted);">${escapeHtml(iface.radioType || "Wi-Fi")}</span>
              </div>
              <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
                <span class="mini-stat-label">${isVi ? "Tốc độ Rx / Tx" : "Link Speed Rx / Tx"}</span>
                <span class="mini-stat-value mono">${iface.receiveRateMbps || 0} / ${iface.transmitRateMbps || 0} Mbps</span>
                <span style="font-size:11px;color:var(--text-muted);">${isVi ? "Kênh" : "Channel"} #${iface.channel || "--"}</span>
              </div>
              <div class="list-row" style="flex-direction:column;align-items:flex-start;gap:2px;">
                <span class="mini-stat-label">BSSID (AP MAC)</span>
                <span class="mini-stat-value mono" style="font-size:13px;">${escapeHtml(iface.bssid || "--")}</span>
                <span style="font-size:11px;color:var(--text-muted);">${isVi ? "Đã kết nối" : "Connected"}</span>
              </div>
            </div>
          ` : `
            <div class="banner banner-info">
              <span>ℹ️</span>
              <div>${isVi ? "Máy tính hiện không kết nối mạng Wi-Fi (hoặc đang dùng cáp mạng LAN). Danh sách các mạng Wi-Fi đã lưu bên dưới vẫn xem được bình thường." : "No active Wi-Fi connection detected (you may be on Ethernet). Saved profiles remain accessible below."}</div>
            </div>
          `}
        </section>

        <!-- Saved Wi-Fi Profiles & Offline QR Share -->
        <div class="${qrTarget ? "grid-sidebar-split" : ""}" style="${qrTarget ? "" : "display:block;"}">
          <section class="card">
            <div class="card-header">
              <div>
                <div class="card-title">🔑 ${isVi ? `Danh Sách Wi-Fi Đã Lưu (${profiles.length} mạng)` : `Saved Wi-Fi Profiles (${profiles.length})`}</div>
                <div class="card-desc">${isVi ? "Đọc mật khẩu trực tiếp từ hệ thống cục bộ (100% offline), sao chép nhanh hoặc tạo mã QR cho điện thoại quét vào Wi-Fi ngay" : "View saved Windows Wi-Fi passwords locally (100% offline), copy in 1-click, or generate scannable Wi-Fi QR codes"}</div>
              </div>
            </div>

            <input type="text" class="input" id="inpWifiSearch" value="${escapeHtml(filterText)}" placeholder="${isVi ? "🔍 Tìm tên mạng Wi-Fi..." : "🔍 Search Wi-Fi SSID..."}" />

            ${filtered.length === 0 ? `
              <div class="banner banner-info"><span>ℹ️</span><div>${isVi ? "Chưa có hồ sơ Wi-Fi nào khớp." : "No matching Wi-Fi profiles."}</div></div>
            ` : `
              <div class="list-stack">
                ${filtered.map((p) => {
                  const isShown = revealed.has(p.name);
                  const pwdDisplay = !p.hasPassword
                    ? (isVi ? "(Mạng mở — không mật khẩu)" : "(Open network)")
                    : (isShown ? p.password : "••••••••••••");
                  return `
                    <div class="list-row" style="gap:12px;flex-wrap:wrap;">
                      <div class="row-main">
                        <div class="row-title">
                          <span>📶 ${escapeHtml(p.name)}</span>
                          ${p.isCurrentlyConnected ? `<span class="badge badge-success">${isVi ? "Đang kết nối" : "Connected"}</span>` : ""}
                          <span class="badge">${escapeHtml(p.authentication || "WPA2")}</span>
                        </div>
                        <div class="row-sub mono" style="margin-top:3px;user-select:${isShown ? "all" : "none"};">
                          ${isVi ? "Mật khẩu:" : "Password:"} <strong style="color:${isShown ? "var(--accent)" : "var(--text-secondary)"};">${escapeHtml(pwdDisplay)}</strong>
                        </div>
                      </div>
                      <div style="display:flex;gap:6px;flex-wrap:wrap;align-items:center;">
                        ${p.hasPassword ? `
                          <button type="button" class="btn btn-sm" data-wifi-reveal="${escapeHtml(p.name)}">${isShown ? (isVi ? "🙈 Ẩn" : "Hide") : (isVi ? "👁️ Hiện" : "Show")}</button>
                          <button type="button" class="btn btn-sm" data-wifi-copy="${escapeHtml(p.name)}">📋 ${isVi ? "Chép MK" : "Copy"}</button>
                        ` : ""}
                        <button type="button" class="btn btn-primary btn-sm" data-wifi-qr="${escapeHtml(p.name)}">📱 ${isVi ? "Mã QR" : "QR"}</button>
                        <button type="button" class="btn btn-sm" data-wifi-del="${escapeHtml(p.name)}" title="${isVi ? "Xóa hồ sơ Wi-Fi" : "Forget network"}">🗑️</button>
                      </div>
                    </div>
                  `;
                }).join("")}
              </div>
            `}
          </section>

          ${qrTarget ? `
            <section class="card" style="align-items:center;text-align:center;">
              <div class="card-header" style="width:100%;">
                <div class="card-title">📱 ${isVi ? "Mã QR Chia Sẻ Wi-Fi" : "Wi-Fi Share QR"}</div>
                <button type="button" class="btn btn-ghost btn-sm" id="btnCloseWifiQr">✕</button>
              </div>
              <div class="vietqr-frame">
                ${renderQrSvg(buildWifiQrPayload(qrTarget.name, qrTarget.password || "", qrTarget.authentication), 204)}
              </div>
              <div style="font-weight:700;font-size:14px;">${escapeHtml(qrTarget.name)}</div>
              <div class="mono" style="font-size:12px;color:var(--accent);">${escapeHtml(qrTarget.hasPassword ? (qrTarget.password || "") : (isVi ? "Mạng mở" : "Open"))}</div>
              <div class="card-desc" style="font-size:11.5px;">${isVi ? "Mở Camera trên iPhone hoặc Android quét mã này để tự động kết nối Wi-Fi (tạo 100% offline)." : "Point your phone camera at this QR code to join automatically (generated 100% offline)."}</div>
            </section>
          ` : ""}
        </div>
      </div>
    `;

    const searchEl = document.getElementById("inpWifiSearch");
    if (searchEl) {
      searchEl.oninput = () => {
        filterText = searchEl.value;
        const pos = searchEl.selectionStart ?? filterText.length;
        renderWifiUi();
        const nextEl = document.getElementById("inpWifiSearch");
        if (nextEl) { nextEl.focus(); nextEl.setSelectionRange(pos, pos); }
      };
    }

    document.getElementById("btnWifiRefresh").onclick = async () => {
      report = await rpc("wifi.overview");
      renderWifiUi();
      ctx.toast(isVi ? "Đã làm mới danh sách Wi-Fi." : "Refreshed Wi-Fi profiles.", "info");
    };

    document.getElementById("btnWifiExport").onclick = async () => {
      let folder = null;
      if (isNativeDesktop()) {
        const picked = await rpc("ui.pickFolder");
        if (picked && !picked.cancelled && picked.path) folder = picked.path;
      } else {
        folder = window.prompt(isVi ? "Nhập thư mục lưu sao lưu hồ sơ Wi-Fi (XML):" : "Enter folder to export Wi-Fi XML profiles:", "D:\\WinCare_WiFi_Backup");
      }
      if (!folder) return;
      const res = await rpc("wifi.export", { targetFolder: folder.trim() });
      ctx.toast(res.message, res.success ? "success" : "error");
    };

    panel.querySelectorAll("[data-wifi-reveal]").forEach((btn) => {
      btn.onclick = () => {
        const name = btn.dataset.wifiReveal;
        if (revealed.has(name)) revealed.delete(name);
        else revealed.add(name);
        renderWifiUi();
      };
    });

    panel.querySelectorAll("[data-wifi-copy]").forEach((btn) => {
      btn.onclick = async () => {
        const item = profiles.find((p) => p.name === btn.dataset.wifiCopy);
        if (!item?.password) return;
        await copyToClipboard(item.password);
        ctx.toast(isVi ? `Đã sao chép mật khẩu Wi-Fi "${item.name}".` : `Copied password for "${item.name}".`, "success");
      };
    });

    panel.querySelectorAll("[data-wifi-qr]").forEach((btn) => {
      btn.onclick = () => {
        qrProfileName = btn.dataset.wifiQr;
        renderWifiUi();
      };
    });

    const closeQr = document.getElementById("btnCloseWifiQr");
    if (closeQr) closeQr.onclick = () => { qrProfileName = null; renderWifiUi(); };

    panel.querySelectorAll("[data-wifi-del]").forEach((btn) => {
      btn.onclick = async () => {
        const name = btn.dataset.wifiDel;
        const ok = window.confirm(isVi
          ? `Xóa hồ sơ Wi-Fi "${name}" khỏi Windows? Lần sau kết nối bạn sẽ cần nhập lại mật khẩu.`
          : `Forget Wi-Fi profile "${name}" from Windows?`);
        if (!ok) return;
        const res = await rpc("wifi.delete", { name });
        ctx.toast(res.message, res.success ? "success" : "error");
        if (qrProfileName === name) qrProfileName = null;
        report = await rpc("wifi.overview");
        renderWifiUi();
      };
    });
  };

  renderWifiUi();
}
