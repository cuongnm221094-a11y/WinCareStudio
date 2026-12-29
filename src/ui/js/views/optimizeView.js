import { rpc } from "../bridge.js";
import { escapeHtml } from "../i18n.js";

let activeSubTab = "tweaks";
let hideSystemStartup = true;

export function setOptimizeSubTab(tab) {
  if (["tweaks", "startup", "uwp"].includes(tab)) activeSubTab = tab;
}

export async function renderOptimizeView(container, ctx) {
  const isVi = ctx.lang === "vi";

  container.innerHTML = `
    <div class="view-container">
      <div class="subtabs">
        <button type="button" class="subtab-btn ${activeSubTab === "tweaks" ? "active" : ""}" data-sub="tweaks">
          ⚡ ${isVi ? "Tinh Chỉnh Windows & Gaming" : "Safe Windows & Gaming Tweaks"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "startup" ? "active" : ""}" data-sub="startup">
          🚀 ${isVi ? "Quản Lý Khởi Động & Task" : "Startup & Task Scheduler"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "uwp" ? "active" : ""}" data-sub="uwp">
          📦 ${isVi ? "Gỡ Bloatware UWP An Toàn" : "Safe UWP Bloatware Remover"}
        </button>
      </div>
      <div id="optSubPanel"></div>
    </div>
  `;

  container.querySelectorAll("[data-sub]").forEach((b) => {
    b.onclick = () => { activeSubTab = b.getAttribute("data-sub"); renderOptimizeView(container, ctx); };
  });

  const panel = document.getElementById("optSubPanel");
  if (activeSubTab === "tweaks") await renderTweaksTab(panel, ctx);
  else if (activeSubTab === "startup") await renderStartupTab(panel, ctx);
  else await renderUwpTab(panel, ctx);
}

async function renderTweaksTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const tweaks = await rpc("tweaks.list");

  const catLabels = {
    gaming: isVi ? "Gaming & Hiệu Năng Độ Trễ Thấp" : "Gaming & Low-Latency Performance",
    privacy: isVi ? "Quyền Riêng Tư & Giảm Quảng Cáo" : "Privacy & Ad Reduction",
    system: isVi ? "Tối Ưu Hệ Thống" : "System Responsiveness",
    ui: isVi ? "Giao Diện & Tiện Ích Việt Nam" : "Desktop UX & Localization"
  };

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "12 Tinh Chỉnh Windows Đã Kiểm Duyệt Bảo Mật" : "12 Security-Audited Windows Optimizations"}</div>
          <div class="card-desc">${isVi ? "100% có thể hoàn tác. Tuyệt đối KHÔNG tắt Windows Defender, SmartScreen, UAC hay Core Isolation (VBS)." : "100% reversible. Explicitly excludes dangerous SmartScreen, Defender, UAC, and VBS disabling."}</div>
        </div>
        <button type="button" class="btn btn-primary btn-sm" id="btnApplyRecommended">✨ ${isVi ? "Bật Bộ Khuyên Dùng" : "Apply Recommended Preset"}</button>
      </div>

      ${["gaming", "privacy", "system", "ui"].map((cat) => {
        const list = tweaks.filter((t) => t.category === cat);
        if (list.length === 0) return "";
        return `
          <div style="margin-top:6px;">
            <div class="nav-section-label" style="padding-left:2px;margin-bottom:6px;">${catLabels[cat]}</div>
            <div class="list-stack">
              ${list.map((t) => `
                <div class="list-row">
                  <div class="row-main">
                    <div class="row-title">
                      <span>${escapeHtml(isVi ? t.nameVi : t.nameEn)}</span>
                      <span class="badge badge-success">${isVi ? "An toàn" : "Safe"}</span>
                      ${t.requiresRestart ? `<span class="badge">${isVi ? "Cần khởi động lại" : "Restart needed"}</span>` : ""}
                    </div>
                    <div class="row-sub">${escapeHtml(isVi ? t.descriptionVi : t.descriptionEn)}</div>
                  </div>
                  <label class="switch">
                    <input type="checkbox" class="tweak-toggle" data-tid="${t.id}" ${t.enabled ? "checked" : ""} />
                    <span class="switch-track"></span>
                  </label>
                </div>
              `).join("")}
            </div>
          </div>
        `;
      }).join("")}
    </div>
  `;

  document.getElementById("btnApplyRecommended").onclick = async () => {
    const res = await rpc("tweaks.applyRecommended");
    ctx.toast(res.message, res.success ? "success" : "error");
    renderTweaksTab(panel, ctx);
  };

  panel.querySelectorAll(".tweak-toggle").forEach((chk) => {
    chk.onchange = async () => {
      const id = chk.dataset.tid;
      const res = await rpc("tweaks.set", { id, enabled: chk.checked });
      ctx.toast(res.message, res.success ? "success" : "error");
      if (!res.success) chk.checked = !chk.checked;
    };
  });
}

async function renderStartupTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const items = await rpc("startup.list", { hideSystem: hideSystemStartup });

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "Quản Lý Ứng Dụng Khởi Động & Task Scheduler" : "Startup Applications & Scheduled Tasks"}</div>
          <div class="card-desc">${isVi ? "Sử dụng StartupApproved chuẩn Windows (không xóa vĩnh viễn registry) kèm sao lưu JSON" : "Uses native Windows StartupApproved toggles (non-destructive) with JSON backup"}</div>
        </div>
        <div style="display:flex;gap:8px;align-items:center;">
          <label style="display:flex;align-items:center;gap:6px;font-size:12.5px;color:var(--text-secondary);cursor:pointer;">
            <input type="checkbox" class="chk" id="chkHideSysStartup" ${hideSystemStartup ? "checked" : ""} />
            ${isVi ? "Ẩn mục lõi Windows" : "Hide core OS"}
          </label>
          <button type="button" class="btn btn-sm" id="btnBackupStartup">💾 ${isVi ? "Sao lưu JSON" : "Backup JSON"}</button>
        </div>
      </div>

      <div class="list-stack">
        ${items.map((it) => `
          <div class="list-row">
            <div class="row-main">
              <div class="row-title">
                <span>${escapeHtml(it.name)}</span>
                <span class="badge">${escapeHtml(it.source)}</span>
                <span class="badge ${it.impactEstimate === "High" ? "badge-warning" : "badge-accent"}">${it.impactEstimate}</span>
                ${it.isSystemCritical ? `<span class="badge badge-success">${isVi ? "Lõi bảo vệ" : "Protected"}</span>` : ""}
              </div>
              <div class="row-sub mono" style="font-size:11.5px;">${escapeHtml(it.command)}</div>
            </div>
            <label class="switch">
              <input type="checkbox" class="startup-toggle" data-sid="${escapeHtml(it.id)}" ${it.enabled ? "checked" : ""} ${it.isSystemCritical ? "disabled" : ""} />
              <span class="switch-track"></span>
            </label>
          </div>
        `).join("")}
      </div>
    </div>
  `;

  document.getElementById("chkHideSysStartup").onchange = (e) => {
    hideSystemStartup = e.target.checked;
    renderStartupTab(panel, ctx);
  };

  document.getElementById("btnBackupStartup").onclick = async () => {
    const res = await rpc("startup.backup");
    ctx.toast(res.message, res.success ? "success" : "error");
  };

  panel.querySelectorAll(".startup-toggle").forEach((chk) => {
    chk.onchange = async () => {
      const res = await rpc("startup.toggle", { id: chk.dataset.sid, enabled: chk.checked });
      ctx.toast(res.message, res.success ? "success" : "error");
      if (!res.success) chk.checked = !chk.checked;
    };
  });
}

async function renderUwpTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const apps = await rpc("uwp.list");

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "Gỡ Bỏ Ứng Dụng Microsoft Rác (UWP Bloatware)" : "Safe UWP Bloatware Manager"}</div>
          <div class="card-desc">${isVi ? "Tự động khóa bảo vệ Microsoft Store, WinGet & Windows Security để tránh hỏng hệ điều hành" : "Protected core guard prevents accidental removal of Microsoft Store, WinGet, or Windows Security"}</div>
        </div>
        <div style="display:flex;gap:8px;flex-wrap:wrap;">
          <button type="button" class="btn btn-sm" id="btnPresetSafe">${isVi ? "Preset Văn Phòng An Toàn" : "Safe Office Preset"}</button>
          <button type="button" class="btn btn-danger btn-sm" id="btnRemoveUwp">🗑️ ${isVi ? "Gỡ Mục Đã Chọn" : "Remove Selected"}</button>
        </div>
      </div>

      <div class="list-stack">
        ${apps.map((a) => `
          <label class="list-row" style="cursor:${a.isProtectedCore || !a.isInstalled ? "default" : "pointer"};opacity:${a.isInstalled ? 1 : 0.5};">
            <input type="checkbox" class="chk uwp-chk" data-pkg="${escapeHtml(a.packageName)}" data-preset="${a.presetTag}" ${a.isProtectedCore || !a.isInstalled ? "disabled" : ""} />
            <div class="row-main">
              <div class="row-title">
                <span>${escapeHtml(a.displayName)}</span>
                <span class="mono" style="font-size:11px;color:var(--text-muted);">${escapeHtml(a.packageName)}</span>
                ${a.isProtectedCore ? `<span class="badge badge-success">🛡️ ${isVi ? "Bảo vệ tuyệt đối" : "Core Protected"}</span>` : `<span class="badge">${escapeHtml(a.category)}</span>`}
                ${!a.isInstalled ? `<span class="badge badge-accent">${isVi ? "Đã gỡ" : "Removed"}</span>` : ""}
              </div>
              <div class="row-sub">${escapeHtml(isVi ? a.descriptionVi : a.descriptionEn)}</div>
            </div>
          </label>
        `).join("")}
      </div>
    </div>
  `;

  document.getElementById("btnPresetSafe").onclick = () => {
    panel.querySelectorAll(".uwp-chk:not(:disabled)").forEach((c) => {
      c.checked = c.dataset.preset === "safe";
    });
    ctx.toast(isVi ? "Đã chọn nhanh các app rác an toàn theo Preset Văn Phòng." : "Selected safe bloatware preset.", "info");
  };

  document.getElementById("btnRemoveUwp").onclick = async () => {
    const pkgs = [...panel.querySelectorAll(".uwp-chk:checked")].map((c) => c.dataset.pkg);
    if (pkgs.length === 0) return ctx.toast(isVi ? "Vui lòng chọn ít nhất 1 ứng dụng." : "Select at least one app.", "error");
    const res = await rpc("uwp.remove", { packages: pkgs });
    ctx.toast(res.message, res.success ? "success" : "error");
    renderUwpTab(panel, ctx);
  };
}
