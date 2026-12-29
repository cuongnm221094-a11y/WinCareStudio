import { rpc } from "../bridge.js";
import { drawPingChart } from "../charts.js";
import { escapeHtml } from "../i18n.js";

let pingHistory = [];
let pingTimer = null;
let selectedAdapterName = null;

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
    <div class="view-container">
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
