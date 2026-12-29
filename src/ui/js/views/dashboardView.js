import { rpc } from "../bridge.js";
import { drawHealthGauge, drawSparkline } from "../charts.js";
import { escapeHtml } from "../i18n.js";

export async function renderDashboardView(container, ctx) {
  const isVi = ctx.lang === "vi";
  const [snap, topRam, hudSample] = await Promise.all([
    ctx.snapshot ? Promise.resolve(ctx.snapshot) : rpc("telemetry.snapshot"),
    rpc("telemetry.topRam", { limit: 5, minMb: 80 }),
    rpc("hud.sample").catch(() => null)
  ]);

  let hud = { ...(ctx.hud || {}) };

  const healthTitle = snap.healthScore >= 90
    ? (isVi ? "Hệ thống Tối ưu Tuyệt đối" : "System in Optimal Health")
    : snap.healthScore >= 75
    ? (isVi ? "Hệ thống Ổn định Tốt" : "System Healthy")
    : (isVi ? "Cần Tối Ưu & Giải Phóng Tài Nguyên" : "Optimization Recommended");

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

      <!-- Row 1.5: MSI Afterburner-style OSD HUD Overlay Control & Live Preview -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="2" y="4" width="20" height="16" rx="2"/><path d="M6 9h4M6 13h7M15 13l2-3 2 3"/></svg>
              ${isVi ? "Bảng Theo Dõi Nổi Trên Màn Hình — Overlay HUD (Kiểu MSI Afterburner)" : "Always-On-Top OSD HUD Overlay (MSI Afterburner Style)"}
              <span class="badge ${hud.enabled ? "badge-success" : "badge-accent"} mono" id="hudStatusPill">${hud.enabled ? (isVi ? "ĐANG HIỂN THỊ" : "ACTIVE") : "Ctrl+Shift+O"}</span>
            </div>
            <div class="card-desc">
              ${isVi
                ? "Hiển thị trực tiếp CPU, GPU, RAM, FPS & biểu đồ Frametime ở góc trái trên mọi ứng dụng & game Borderless • Siêu nhẹ (~2 MB RAM) • 0% tiêm DLL (an toàn Anti-Cheat)"
                : "Floats live CPU, GPU, RAM, FPS & Frametime graph over all apps & borderless games • Ultra-light (~2 MB RAM) • Zero DLL injection (Anti-Cheat safe)"}
            </div>
          </div>
          <label class="switch" title="${isVi ? "Bật / Tắt Overlay HUD (Ctrl+Shift+O)" : "Toggle OSD HUD (Ctrl+Shift+O)"}">
            <input type="checkbox" id="chkHudEnabled" ${hud.enabled ? "checked" : ""} />
            <span class="switch-track"></span>
          </label>
        </div>

        <div class="grid-2" style="align-items:stretch;">
          <!-- Controls -->
          <div style="display:flex;flex-direction:column;gap:12px;">
            <div class="grid-2" style="gap:10px;">
              <div>
                <label class="field-label">${isVi ? "Phong cách OSD" : "OSD Style"}</label>
                <select class="select" id="selHudStyle">
                  <option value="afterburner" ${hud.style === "afterburner" ? "selected" : ""}>${isVi ? "Afterburner Classic (Chữ viền đen)" : "Afterburner Classic (Outlined)"}</option>
                  <option value="glass" ${hud.style === "glass" ? "selected" : ""}>${isVi ? "Glass Dark HUD (Thẻ kính tối)" : "Glass Dark HUD"}</option>
                  <option value="compact" ${hud.style === "compact" ? "selected" : ""}>${isVi ? "Compact Bar (1 dòng ngang)" : "Compact Bar (1-Line)"}</option>
                </select>
              </div>
              <div>
                <label class="field-label">${isVi ? "Vị trí góc màn hình" : "Screen Corner"}</label>
                <select class="select" id="selHudPos">
                  <option value="top-left" ${hud.position === "top-left" ? "selected" : ""}>${isVi ? "Góc trên trái (Mặc định)" : "Top-Left (Default)"}</option>
                  <option value="top-right" ${hud.position === "top-right" ? "selected" : ""}>${isVi ? "Góc trên phải" : "Top-Right"}</option>
                  <option value="bottom-left" ${hud.position === "bottom-left" ? "selected" : ""}>${isVi ? "Góc dưới trái" : "Bottom-Left"}</option>
                  <option value="bottom-right" ${hud.position === "bottom-right" ? "selected" : ""}>${isVi ? "Góc dưới phải" : "Bottom-Right"}</option>
                  <option value="custom" ${hud.position === "custom" ? "selected" : ""}>${isVi ? `Tùy chỉnh (${hud.customX}, ${hud.customY})` : `Custom (${hud.customX}, ${hud.customY})`}</option>
                </select>
              </div>
            </div>

            <div class="grid-3" style="gap:10px;">
              <div>
                <label class="field-label">${isVi ? "Độ mờ nền" : "Bg Opacity"}: <span class="mono" id="hudOpacityVal">${hud.backgroundOpacity}%</span></label>
                <input type="range" id="rngHudOpacity" min="0" max="95" step="5" value="${hud.backgroundOpacity}" style="width:100%;accent-color:var(--accent);" />
              </div>
              <div>
                <label class="field-label">${isVi ? "Cỡ chữ HUD" : "HUD Scale"}</label>
                <select class="select" id="selHudScale" style="padding:6px 9px;font-size:12.5px;">
                  <option value="0.9" ${hud.scale <= 0.92 ? "selected" : ""}>${isVi ? "Nhỏ (0.9x)" : "Small (0.9x)"}</option>
                  <option value="1" ${hud.scale > 0.92 && hud.scale <= 1.07 ? "selected" : ""}>${isVi ? "Chuẩn (1.0x)" : "Normal (1.0x)"}</option>
                  <option value="1.15" ${hud.scale > 1.07 && hud.scale <= 1.22 ? "selected" : ""}>${isVi ? "Lớn (1.15x)" : "Large (1.15x)"}</option>
                  <option value="1.3" ${hud.scale > 1.22 ? "selected" : ""}>${isVi ? "Rất lớn (1.3x)" : "XL (1.3x)"}</option>
                </select>
              </div>
              <div>
                <label class="field-label">${isVi ? "Nhịp cập nhật" : "Refresh"}</label>
                <select class="select" id="selHudRefresh" style="padding:6px 9px;font-size:12.5px;">
                  <option value="250" ${hud.refreshIntervalMs <= 300 ? "selected" : ""}>250 ms</option>
                  <option value="500" ${hud.refreshIntervalMs > 300 && hud.refreshIntervalMs <= 750 ? "selected" : ""}>500 ms</option>
                  <option value="1000" ${hud.refreshIntervalMs > 750 ? "selected" : ""}>1000 ms</option>
                </select>
              </div>
            </div>

            <div style="display:flex;flex-wrap:wrap;gap:10px 14px;font-size:12.5px;color:var(--text-secondary);">
              <label style="display:flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" class="chk" id="chkHudGpu" ${hud.showGpu ? "checked" : ""} /> GPU (% / °C / VRAM)</label>
              <label style="display:flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" class="chk" id="chkHudCpu" ${hud.showCpu ? "checked" : ""} /> CPU (% / °C)</label>
              <label style="display:flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" class="chk" id="chkHudRam" ${hud.showRam ? "checked" : ""} /> RAM (GB / %)</label>
              <label style="display:flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" class="chk" id="chkHudFps" ${hud.showFps ? "checked" : ""} /> FPS &amp; Frametime</label>
              <label style="display:flex;align-items:center;gap:6px;cursor:pointer;"><input type="checkbox" class="chk" id="chkHudGraph" ${hud.showFrametimeGraph ? "checked" : ""} /> ${isVi ? "Biểu đồ Frametime" : "Frametime Graph"}</label>
              <label style="display:flex;align-items:center;gap:6px;cursor:pointer;" title="${isVi ? "Tắt mục này nếu muốn dùng chuột kéo bảng HUD đến vị trí bất kỳ" : "Uncheck to drag HUD freely with mouse"}"><input type="checkbox" class="chk" id="chkHudClickThrough" ${hud.clickThrough ? "checked" : ""} /> ${isVi ? "Xuyên chuột (Click-Through)" : "Click-Through"}</label>
            </div>

            <div style="display:flex;align-items:center;justify-content:space-between;gap:8px;flex-wrap:wrap;margin-top:auto;">
              <span style="font-size:11.5px;color:var(--text-muted);">
                ${isVi ? "Phím tắt bật/tắt nhanh ở mọi ứng dụng: " : "Global toggle hotkey: "}<span class="kbd">Ctrl</span> + <span class="kbd">Shift</span> + <span class="kbd">O</span>
              </span>
              ${!snap.isAdministrator && snap.isWindowsHost ? `
                <button type="button" class="btn btn-sm" id="btnRelaunchAdminForFps" title="${isVi ? "Quyền Admin giúp đo FPS game DXGI chính xác kể cả vượt quá Hz màn hình" : "Admin enables native DXGI ETW uncapped game FPS monitoring"}">
                  🛡️ ${isVi ? "Mở quyền Admin (Đo FPS DXGI)" : "Run as Admin (DXGI FPS)"}
                </button>
              ` : ""}
            </div>
          </div>

          <!-- Live Miniature Preview Screen -->
          <div id="hudPreviewStage" style="position:relative;min-height:192px;border-radius:var(--radius-sm);border:1px solid var(--border-subtle);background:radial-gradient(circle at 75% 30%, #1d3557 0%, #0d1522 55%, #070b12 100%);overflow:hidden;padding:12px;">
            <div style="position:absolute;inset:0;opacity:0.16;background-image:linear-gradient(rgba(255,255,255,0.12) 1px, transparent 1px), linear-gradient(90deg, rgba(255,255,255,0.12) 1px, transparent 1px);background-size:24px 24px;pointer-events:none;"></div>
            <div style="position:absolute;bottom:8px;right:10px;font-size:10.5px;color:rgba(255,255,255,0.45);font-family:var(--font-mono);pointer-events:none;">
              ${isVi ? "Mô phỏng màn hình" : "Screen Preview"} • ${hudSample ? `${hudSample.gpuSource} / ${hudSample.fpsSource}` : "Live"}
            </div>
            <div id="hudPreviewBox" style="position:absolute;transition:all 150ms ease;"></div>
          </div>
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
            <div class="kv-v">${escapeHtml(snap.gpuName)} • <span class="mono" style="color:var(--success);">${snap.gpuTempC > 0 ? `${snap.gpuTempC}°C` : `${snap.gpuLoadPercent}%`}</span> • VRAM ${snap.gpuVramUsedGb}/${snap.gpuVramTotalGb} GB</div>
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

  // Render HUD live miniature preview box
  const renderHudPreview = () => {
    const box = document.getElementById("hudPreviewBox");
    if (!box) return;
    const s = hudSample || {
      cpuUsagePercent: snap.cpuUsagePercent,
      cpuTempC: null,
      gpuUsagePercent: snap.gpuLoadPercent,
      gpuTempC: snap.gpuTempC > 0 ? snap.gpuTempC : null,
      gpuVramUsedGb: snap.gpuVramUsedGb,
      gpuVramTotalGb: snap.gpuVramTotalGb,
      ramUsedGb: snap.ramUsedGb,
      ramTotalGb: snap.ramTotalGb,
      ramPercent: snap.ramPercent,
      fps: 144,
      frametimeMs: 6.9,
      displayRefreshHz: 144,
      fpsSource: "DWM"
    };

    const alpha = Math.max(0, Math.min(0.95, (hud.backgroundOpacity || 0) / 100));
    const isGlass = hud.style === "glass";
    const isCompact = hud.style === "compact";

    box.style.top = ""; box.style.bottom = ""; box.style.left = ""; box.style.right = "";
    if (hud.position === "top-right") { box.style.top = "10px"; box.style.right = "10px"; }
    else if (hud.position === "bottom-left") { box.style.bottom = "10px"; box.style.left = "10px"; }
    else if (hud.position === "bottom-right") { box.style.bottom = "24px"; box.style.right = "10px"; }
    else { box.style.top = "10px"; box.style.left = "10px"; }

    const bgRgba = alpha > 0
      ? (isGlass ? `rgba(11,16,24,${alpha})` : `rgba(8,10,14,${alpha})`)
      : "transparent";
    const borderCss = alpha > 0
      ? (isGlass ? "1px solid rgba(72,130,195,0.65)" : "1px solid rgba(255,255,255,0.18)")
      : "1px solid transparent";
    const textShadow = "0 1px 2px #000, 1px 0 1px #000, -1px 0 1px #000, 0 -1px 1px #000";

    if (isCompact) {
      const items = [];
      if (hud.showFps) items.push(`<span style="color:#FACC15;">FPS ${s.fps >= 1 ? `${Math.round(s.fps)} (${s.frametimeMs}ms)` : `-- (${s.displayRefreshHz}Hz)`}</span>`);
      if (hud.showGpu) items.push(`<span style="color:#FF9F1C;">GPU ${Math.round(s.gpuUsagePercent)}%${s.gpuTempC ? ` ${Math.round(s.gpuTempC)}°C` : ""}</span>`);
      if (hud.showCpu) items.push(`<span style="color:#38BDF8;">CPU ${Math.round(s.cpuUsagePercent)}%${s.cpuTempC ? ` ${Math.round(s.cpuTempC)}°C` : ""}</span>`);
      if (hud.showRam) items.push(`<span style="color:#34D399;">RAM ${Number(s.ramUsedGb).toFixed(1)}/${Math.round(s.ramTotalGb)}G</span>`);
      box.innerHTML = `
        <div style="background:${bgRgba};border:${borderCss};border-radius:7px;padding:6px 10px;font-family:var(--font-mono);font-size:11px;font-weight:700;text-shadow:${textShadow};display:flex;gap:8px;flex-wrap:wrap;white-space:nowrap;">
          ${items.length ? items.join(`<span style="color:rgba(255,255,255,0.35);">│</span>`) : `<span style="color:#fff;">WinCare OSD</span>`}
        </div>
      `;
      return;
    }

    const rowHtml = (label, color, val, valColor) => `
      <div style="display:flex;justify-content:space-between;align-items:center;gap:14px;line-height:1.5;">
        <span style="color:${color};display:flex;align-items:center;gap:5px;">
          ${isGlass ? `<span style="width:3px;height:11px;border-radius:2px;background:${color};display:inline-block;"></span>` : ""}
          ${label}
        </span>
        <span style="color:${valColor};">${val}</span>
      </div>
    `;

    let rows = "";
    if (hud.showGpu) rows += rowHtml("GPU", "#FF9F1C", `${s.gpuTempC ? `${Math.round(s.gpuTempC)}°C  ` : ""}${Math.round(s.gpuUsagePercent)}%  ${Number(s.gpuVramUsedGb).toFixed(1)}/${Number(s.gpuVramTotalGb).toFixed(0)}G`, "#FFF2E0");
    if (hud.showCpu) rows += rowHtml("CPU", "#38BDF8", `${s.cpuTempC ? `${Math.round(s.cpuTempC)}°C  ` : ""}${Math.round(s.cpuUsagePercent)}%`, "#E0F2FE");
    if (hud.showRam) rows += rowHtml("RAM", "#34D399", `${Number(s.ramUsedGb).toFixed(1)}/${Math.round(s.ramTotalGb)} GB (${Math.round(s.ramPercent)}%)`, "#D1FAE5");
    if (hud.showFps) rows += rowHtml("FPS", "#FACC15", s.fps >= 1 ? `${Math.round(s.fps)}  ${s.frametimeMs}ms (${s.fpsSource})` : `Idle (${s.displayRefreshHz}Hz)`, "#86EFAC");

    const graphHtml = hud.showFps && hud.showFrametimeGraph ? `
      <div style="margin-top:6px;height:26px;background:rgba(0,0,0,0.42);border:1px solid rgba(255,255,255,0.2);border-radius:3px;position:relative;overflow:hidden;">
        <svg viewBox="0 0 180 26" preserveAspectRatio="none" style="width:100%;height:100%;">
          <line x1="0" y1="15" x2="180" y2="15" stroke="rgba(134,239,172,0.35)" stroke-dasharray="3 3" stroke-width="1"/>
          <polyline fill="none" stroke="#FACC15" stroke-width="1.6" points="2,16 18,15 34,17 50,14 66,15 82,12 98,15 114,16 130,14 146,15 162,13 178,15"/>
        </svg>
        <span style="position:absolute;top:1px;left:4px;font-size:8.5px;color:rgba(255,255,255,0.75);">FT ${s.frametimeMs || 6.9}ms</span>
      </div>
    ` : "";

    box.innerHTML = `
      <div style="min-width:210px;background:${bgRgba};border:${borderCss};border-radius:${isGlass ? 9 : 6}px;padding:8px 11px;font-family:var(--font-mono);font-size:11.5px;font-weight:700;text-shadow:${textShadow};">
        ${isGlass ? `<div style="display:flex;justify-content:space-between;font-family:inherit;font-size:9.5px;color:#b8d0e8;margin-bottom:4px;"><span>WinCare OSD</span><span style="color:#6ec8ff;">${s.fpsSource} • ${s.displayRefreshHz}Hz</span></div>` : ""}
        ${rows || `<div style="color:#fff;">WinCare OSD</div>`}
        ${graphHtml}
      </div>
    `;
  };

  renderHudPreview();

  const pushHudUpdate = async (patch, showToast = false) => {
    hud = await ctx.saveHudSettings(patch);
    const pill = document.getElementById("hudStatusPill");
    if (pill) {
      pill.textContent = hud.enabled ? (isVi ? "ĐANG HIỂN THỊ" : "ACTIVE") : "Ctrl+Shift+O";
      pill.className = `badge mono ${hud.enabled ? "badge-success" : "badge-accent"}`;
    }
    renderHudPreview();
    if (showToast) {
      ctx.toast(
        hud.enabled
          ? (isVi ? "Đã bật Bảng Theo Dõi HUD trên mọi ứng dụng (Ctrl+Shift+O để ẩn/hiện nhanh)." : "OSD HUD enabled on top of all apps (Ctrl+Shift+O to toggle).")
          : (isVi ? "Đã tắt Bảng Theo Dõi HUD." : "OSD HUD disabled."),
        "info"
      );
    }
  };

  document.getElementById("chkHudEnabled").onchange = (e) => pushHudUpdate({ enabled: e.target.checked }, true);
  document.getElementById("selHudStyle").onchange = (e) => pushHudUpdate({ style: e.target.value });
  document.getElementById("selHudPos").onchange = (e) => pushHudUpdate({ position: e.target.value });
  document.getElementById("selHudScale").onchange = (e) => pushHudUpdate({ scale: Number(e.target.value) });
  document.getElementById("selHudRefresh").onchange = (e) => pushHudUpdate({ refreshIntervalMs: Number(e.target.value) });
  document.getElementById("rngHudOpacity").oninput = (e) => {
    const val = Number(e.target.value);
    document.getElementById("hudOpacityVal").textContent = `${val}%`;
    hud = { ...hud, backgroundOpacity: val };
    renderHudPreview();
  };
  document.getElementById("rngHudOpacity").onchange = (e) => pushHudUpdate({ backgroundOpacity: Number(e.target.value) });
  document.getElementById("chkHudGpu").onchange = (e) => pushHudUpdate({ showGpu: e.target.checked });
  document.getElementById("chkHudCpu").onchange = (e) => pushHudUpdate({ showCpu: e.target.checked });
  document.getElementById("chkHudRam").onchange = (e) => pushHudUpdate({ showRam: e.target.checked });
  document.getElementById("chkHudFps").onchange = (e) => pushHudUpdate({ showFps: e.target.checked });
  document.getElementById("chkHudGraph").onchange = (e) => pushHudUpdate({ showFrametimeGraph: e.target.checked });
  document.getElementById("chkHudClickThrough").onchange = (e) => {
    pushHudUpdate({ clickThrough: e.target.checked });
    if (!e.target.checked) {
      ctx.toast(isVi ? "Đã tắt xuyên chuột — bạn có thể dùng chuột kéo bảng HUD đến vị trí bất kỳ trên màn hình!" : "Click-through off — drag the HUD anywhere on screen!", "info");
    }
  };

  const btnAdmin = document.getElementById("btnRelaunchAdminForFps");
  if (btnAdmin) {
    btnAdmin.onclick = async () => {
      const res = await rpc("ui.relaunchAdmin");
      ctx.toast(res.message, res.success ? "success" : "error");
    };
  }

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
