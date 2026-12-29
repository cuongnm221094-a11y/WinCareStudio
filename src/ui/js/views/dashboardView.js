import { rpc } from "../bridge.js";
import { drawHealthGauge, drawSparkline } from "../charts.js";
import { escapeHtml } from "../i18n.js";

export async function renderDashboardView(container, ctx) {
  const isVi = ctx.lang === "vi";
  const snap = ctx.snapshot || await rpc("telemetry.snapshot");
  const topRam = await rpc("telemetry.topRam", { limit: 5, minMb: 80 });

  const healthTitle = snap.healthScore >= 90
    ? (isVi ? "Hệ thống Tối ưu Tuyệt đối" : "System in Optimal Health")
    : snap.healthScore >= 75
    ? (isVi ? "Hệ thống Ổn định Tốt" : "System Healthy")
    : (isVi ? "Cần Tối Ưu & Giải Phóng Tài Nguyên" : "Optimization Recommended");

  const primaryDisk = snap.disks?.[0];
  const ramColor = snap.ramPercent >= 85 ? "danger" : snap.ramPercent >= 70 ? "warning" : "success";

  container.innerHTML = `
    <div class="view-container">
      <!-- Hero Health Banner -->
      <section class="card hero-health">
        <div class="gauge-wrap">
          <canvas id="healthGaugeCanvas" width="136" height="136" style="width:136px;height:136px;"></canvas>
          <div class="gauge-center">
            <div class="gauge-score num" id="healthScoreNum">${snap.healthScore}</div>
            <div class="gauge-sub">/ 100</div>
          </div>
        </div>

        <div style="min-width:0;">
          <div style="display:flex;align-items:center;gap:10px;flex-wrap:wrap;">
            <h2 style="font-size:19px;font-weight:800;letter-spacing:-0.02em;">${healthTitle}</h2>
            <span class="badge badge-success">✓ 100% Local-First</span>
            ${snap.isAdministrator ? `<span class="badge badge-accent">Administrator</span>` : `<span class="badge">Standard User</span>`}
          </div>
          <p class="card-desc" style="margin-top:5px;">
            ${isVi
              ? "Bảo vệ tuyệt đối ảnh, tài liệu Word/Excel, mật khẩu trình duyệt và tin nhắn Zalo. Không telemetry, không can thiệp tệp System32."
              : "100% local execution. Protects personal photos, documents, browser passwords, and Zalo messages. Zero telemetry, zero System32 tampering."}
          </p>
          <div class="hero-metrics-row">
            <div class="mini-stat">
              <span class="mini-stat-label">${isVi ? "Đồng hành bảo vệ" : "Days Protected"}</span>
              <span class="mini-stat-value num">${isVi ? `Ngày thứ ${snap.stats.daysProtected}` : `Day ${snap.stats.daysProtected}`}</span>
            </div>
            <div class="mini-stat">
              <span class="mini-stat-label">${isVi ? "RAM đã thu hồi" : "RAM Reclaimed"}</span>
              <span class="mini-stat-value num">${snap.stats.ramReclaimedGb.toFixed(2)} GB</span>
            </div>
            <div class="mini-stat">
              <span class="mini-stat-label">${isVi ? "Lần tự cứu RAM" : "Auto-Rescues"}</span>
              <span class="mini-stat-value num">${snap.stats.autoRescuesCount}</span>
            </div>
            <div class="mini-stat">
              <span class="mini-stat-label">${isVi ? "Rác đã dọn sạch" : "Junk Freed"}</span>
              <span class="mini-stat-value num">${snap.stats.junkCleanedMb.toFixed(1)} MB</span>
            </div>
          </div>
        </div>

        <div style="display:flex;flex-direction:column;gap:8px;min-width:190px;">
          <button type="button" class="btn btn-primary btn-lg" id="btnHeroOptimize">
            ⚡ ${isVi ? "Tối Ưu Toàn Diện" : "1-Click Optimize"}
          </button>
          <button type="button" class="btn btn-sm" id="btnHeroReclaimRam">
            ${isVi ? "Giải phóng RAM ngay" : "Reclaim RAM Now"}
          </button>
        </div>
      </section>

      <!-- Row 2: Live RAM & CPU Sparklines + Hardware Spec Card -->
      <div class="grid-2">
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="4" y="4" width="16" height="16" rx="2"/><rect x="9" y="9" width="6" height="6"/><path d="M9 1v3M15 1v3M9 20v3M15 20v3M20 9h3M20 14h3M1 9h3M1 14h3"/></svg>
                ${isVi ? "Bộ Nhớ RAM Thông Minh & Tự Cứu 24/7" : "Smart RAM & 24/7 Auto-Rescue"}
              </div>
              <div class="card-desc">${isVi ? "Dùng Win32 API gốc (không cần RAMMap64.exe) — không làm tắt app đang mở" : "Native Win32 working-set reclaim (zero external EXE) — safe for open apps"}</div>
            </div>
            <span class="badge badge-${ramColor === "danger" ? "danger" : ramColor === "warning" ? "warning" : "accent"} mono" id="dashRamPct">${snap.ramPercent}%</span>
          </div>

          <div style="display:flex;justify-content:space-between;font-size:13px;">
            <span>${isVi ? "Đang dùng" : "In Use"}: <strong class="mono" id="dashRamUsed">${snap.ramUsedGb} / ${snap.ramTotalGb} GB</strong></span>
            <span style="color:var(--text-muted);">Standby: <strong class="mono">${snap.standbyRamMb} MB</strong></span>
          </div>
          <div class="progress-track">
            <div class="progress-fill ${ramColor}" id="dashRamBar" style="width:${Math.min(100, snap.ramPercent)}%;"></div>
          </div>

          <canvas id="ramSparkCanvas" class="chart-canvas"></canvas>

          <div style="display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap;padding-top:4px;">
            <label style="display:flex;align-items:center;gap:8px;font-size:12.5px;color:var(--text-secondary);cursor:pointer;">
              <input type="checkbox" class="chk" id="chkAutoRam" ${ctx.prefs.autoRamRescue ? "checked" : ""} />
              ${isVi ? "Tự cứu RAM khi vượt ngưỡng" : "Auto-rescue RAM above"}
            </label>
            <div style="display:flex;align-items:center;gap:8px;">
              <select class="select" id="selRamThreshold" style="width:92px;padding:5px 8px;font-size:12.5px;">
                ${[75, 80, 85, 90].map((v) => `<option value="${v}" ${ctx.prefs.autoRamThresholdPercent === v ? "selected" : ""}>${v}%</option>`).join("")}
              </select>
              <button type="button" class="btn btn-primary btn-sm" id="btnCardReclaimRam">${isVi ? "Giải phóng" : "Reclaim"}</button>
            </div>
          </div>
        </section>

        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8M12 17v4"/></svg>
                ${isVi ? "Cấu Hình Phần Cứng & Đồ Họa" : "Hardware & GPU Telemetry"}
              </div>
              <div class="card-desc">${isVi ? "Tải CPU trực tiếp & thông số nền tảng máy tính" : "Live CPU utilization & hardware platform metrics"}</div>
            </div>
            <span class="badge mono" id="dashCpuPct">CPU ${snap.cpuUsagePercent}%</span>
          </div>

          <canvas id="cpuSparkCanvas" class="chart-canvas"></canvas>

          <div class="kv-grid">
            <div class="kv-k">${isVi ? "Tên máy" : "Hostname"}</div>
            <div class="kv-v mono">${escapeHtml(snap.hostName)}</div>
            <div class="kv-k">${isVi ? "Hệ điều hành" : "OS Build"}</div>
            <div class="kv-v">${escapeHtml(snap.osVersion)}</div>
            <div class="kv-k">${isVi ? "Vi xử lý" : "Processor"}</div>
            <div class="kv-v">${escapeHtml(snap.cpuName)} (${snap.cpuCores}T)</div>
            <div class="kv-k">${isVi ? "Bo mạch chủ" : "Motherboard"}</div>
            <div class="kv-v">${escapeHtml(snap.motherboard)}</div>
            <div class="kv-k">${isVi ? "Đồ họa (GPU)" : "Graphics"}</div>
            <div class="kv-v">${escapeHtml(snap.gpuName)} • <span class="mono" style="color:var(--success);">${snap.gpuTempC}°C</span> • VRAM ${snap.gpuVramUsedGb}/${snap.gpuVramTotalGb} GB</div>
          </div>
        </section>
      </div>

      <!-- Row 3: Battery & Power Modes + SSD Wear Protection -->
      <div class="grid-2">
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="1" y="6" width="18" height="12" rx="2"/><line x1="23" y1="13" x2="23" y2="11"/></svg>
                ${isVi ? "Pin Laptop & Chế Độ Nguồn" : "Battery Health & Power Profiles"}
              </div>
              <div class="card-desc">${isVi ? "Kiểm tra độ chai pin thực tế & chuyển chế độ hiệu năng tức thì" : "Real battery wear telemetry & instant Windows power profile switch"}</div>
            </div>
            <span class="badge badge-success">${snap.battery.present ? `${isVi ? "Pin" : "Charge"} ${snap.battery.chargePercent}%` : "AC Desktop"}</span>
          </div>

          ${snap.battery.present ? `
            <div>
              <div style="display:flex;justify-content:space-between;font-size:12.5px;margin-bottom:6px;">
                <span>${isVi ? "Độ bền pin còn lại" : "Battery Health"}: <strong>${snap.battery.healthPercent}%</strong> (${isVi ? "Chai" : "Wear"} ${snap.battery.wearPercent}%)</span>
                <span class="mono" style="color:var(--text-muted);">${snap.battery.fullChargeCapacityMwh.toLocaleString()} / ${snap.battery.designCapacityMwh.toLocaleString()} mWh</span>
              </div>
              <div class="progress-track">
                <div class="progress-fill success" style="width:${snap.battery.healthPercent}%;"></div>
              </div>
            </div>
          ` : ""}

          <div class="list-stack" id="powerModesList">
            ${[
              ["balanced-office", isVi ? "Văn Phòng Êm Mát & Bền Pin" : "Office Quiet & Cool", isVi ? "Giảm 8–15°C • Quạt êm khi làm việc, học tập, lướt web" : "Balanced thermals & quiet fans for daily productivity"],
              ["high-performance", isVi ? "Hiệu Năng Cao (Đa Nhiệm / Thiết Kế)" : "High Performance", isVi ? "Giữ xung nhịp ổn định cho Photoshop, CapCut, Excel nặng" : "Sustained clock speeds for heavy multitasking & editing"],
              ["ultimate-performance", isVi ? "Ultimate Performance (Chơi Game / Render)" : "Ultimate Performance (Gaming)", isVi ? "Loại bỏ độ trễ micro-latency cho game & biên dịch dự án" : "Eliminates micro-latency power throttling for gaming"]
            ].map(([mode, title, desc]) => `
              <div class="option-card ${snap.battery.activePowerMode === mode ? "selected" : ""}" data-power-mode="${mode}">
                <div>
                  <div style="font-weight:700;font-size:13px;">${title}</div>
                  <div style="font-size:12px;color:var(--text-secondary);">${desc}</div>
                </div>
                <span class="badge ${snap.battery.activePowerMode === mode ? "badge-accent" : ""}">${snap.battery.activePowerMode === mode ? (isVi ? "Đang chọn" : "Active") : (isVi ? "Chọn" : "Select")}</span>
              </div>
            `).join("")}
          </div>
        </section>

        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/></svg>
                ${isVi ? "Chống Mòn SSD & Sức Khỏe Ổ Đĩa" : "SSD Wear Protection & Disk Health"}
              </div>
              <div class="card-desc">${isVi ? "Giảm 25–30% lượt ghi chip nhớ SSD (tắt LastAccess + duy trì TRIM)" : "Reduces unnecessary SSD writes via LastAccess disable + active TRIM"}</div>
            </div>
            <label class="switch" title="SSD Wear Protection">
              <input type="checkbox" id="chkSsdGuard" ${ctx.prefs.ssdWearProtection ? "checked" : ""} />
              <span class="switch-track"></span>
            </label>
          </div>

          <div class="list-stack">
            ${(snap.disks || []).map((d) => {
              const usedPct = d.totalGb > 0 ? Math.round(((d.totalGb - d.freeGb) / d.totalGb) * 100) : 0;
              const barCls = usedPct > 88 ? "danger" : usedPct > 75 ? "warning" : "success";
              return `
                <div class="list-row" style="flex-direction:column;align-items:stretch;gap:7px;">
                  <div style="display:flex;justify-content:space-between;align-items:center;gap:10px;">
                    <div class="row-title">
                      <span class="mono">${escapeHtml(d.driveLetter)}</span>
                      <span>${escapeHtml(d.model)}</span>
                      <span class="badge badge-success">S.M.A.R.T · ${d.healthPercent}%</span>
                    </div>
                    <span class="mono" style="font-size:12px;color:var(--text-secondary);white-space:nowrap;flex-shrink:0;">${d.freeGb} GB ${isVi ? "trống" : "free"} / ${d.totalGb} GB</span>
                  </div>
                  <div class="progress-track"><div class="progress-fill ${barCls}" style="width:${usedPct}%;"></div></div>
                  <div style="display:flex;gap:12px;font-size:11.5px;color:var(--text-muted);">
                    <span>FS: <strong class="mono">${d.fileSystem}</strong></span>
                    <span>TRIM: <strong style="color:var(--success);">${d.trimEnabled ? "ON" : "OFF"}</strong></span>
                    <span>LastAccess: <strong style="color:var(--accent);">${d.lastAccessDisabled ? (isVi ? "Đã tối ưu" : "Optimized") : "Default"}</strong></span>
                    <span>Temp: <strong class="mono">${d.tempC}°C</strong></span>
                  </div>
                </div>
              `;
            }).join("")}
          </div>

          <div style="margin-top:auto;">
            <div style="font-size:12.5px;font-weight:700;color:var(--text-secondary);margin-bottom:8px;">
              ${isVi ? "Top Tiến Trình Đang Dùng Nhiều RAM" : "Top RAM-Consuming Processes"}
            </div>
            <div class="list-stack">
              ${topRam.slice(0, 3).map((p) => `
                <div class="list-row" style="padding:8px 11px;">
                  <div class="row-main">
                    <div class="row-title">${escapeHtml(p.displayName)} <span class="mono" style="font-size:11px;color:var(--text-muted);">(${p.processCount} proc)</span></div>
                  </div>
                  <span class="mono" style="font-weight:700;color:var(--warning);">${p.workingSetMb} MB</span>
                  <button type="button" class="btn btn-sm" data-trim-proc="${escapeHtml(p.name)}" ${p.isSystemCritical ? "disabled" : ""}>${isVi ? "Thu gọn" : "Trim"}</button>
                </div>
              `).join("")}
            </div>
          </div>
        </section>
      </div>
    </div>
  `;

  drawHealthGauge(document.getElementById("healthGaugeCanvas"), snap.healthScore);
  drawSparkline(document.getElementById("ramSparkCanvas"), ctx.ramHistory, "--accent", 100);
  drawSparkline(document.getElementById("cpuSparkCanvas"), ctx.cpuHistory, "--success", 100);

  document.getElementById("btnHeroOptimize").onclick = () => ctx.runGlobalOptimize();

  const doReclaim = async () => {
    const res = await rpc("telemetry.reclaimRam", { isAuto: false });
    ctx.toast(res.message, res.success ? "success" : "error");
    await ctx.refreshSnapshot(true);
    renderDashboardView(container, ctx);
  };
  document.getElementById("btnHeroReclaimRam").onclick = doReclaim;
  document.getElementById("btnCardReclaimRam").onclick = doReclaim;

  document.getElementById("chkAutoRam").onchange = async (e) => {
    await ctx.updatePrefs({ autoRamRescue: e.target.checked });
    ctx.toast(isVi ? "Đã cập nhật Tự cứu RAM 24/7." : "Updated 24/7 Auto-RAM rescue.", "info");
  };
  document.getElementById("selRamThreshold").onchange = async (e) => {
    await ctx.updatePrefs({ autoRamThresholdPercent: Number(e.target.value) });
    ctx.toast(isVi ? `Ngưỡng tự cứu RAM đặt ở ${e.target.value}%.` : `Auto-RAM threshold set to ${e.target.value}%.`, "info");
  };
  document.getElementById("chkSsdGuard").onchange = async (e) => {
    const res = await rpc("telemetry.setSsdProtection", { enabled: e.target.checked });
    await ctx.updatePrefs({ ssdWearProtection: e.target.checked });
    ctx.toast(res.message, res.success ? "success" : "error");
    await ctx.refreshSnapshot(true);
    renderDashboardView(container, ctx);
  };

  container.querySelectorAll("[data-power-mode]").forEach((el) => {
    el.onclick = async () => {
      const mode = el.getAttribute("data-power-mode");
      const res = await rpc("telemetry.setPowerMode", { mode });
      ctx.toast(res.message, res.success ? "success" : "error");
      await ctx.refreshSnapshot(true);
      renderDashboardView(container, ctx);
    };
  });

  container.querySelectorAll("[data-trim-proc]").forEach((btn) => {
    btn.onclick = async () => {
      const name = btn.getAttribute("data-trim-proc");
      const res = await rpc("telemetry.trimProcess", { name });
      ctx.toast(res.message, res.success ? "success" : "error");
    };
  });
}
