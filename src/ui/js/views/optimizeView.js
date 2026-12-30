import { rpc } from "../bridge.js";
import { escapeHtml, formatBytes } from "../i18n.js";

let activeSubTab = "tweaks";
let hideSystemStartup = true;

export function setOptimizeSubTab(tab) {
  if (["tweaks", "startup", "programs", "uwp"].includes(tab)) activeSubTab = tab;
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
        <button type="button" class="subtab-btn ${activeSubTab === "programs" ? "active" : ""}" data-sub="programs">
          🗑️ ${isVi ? "Gỡ Phần Mềm (Win32)" : "Win32 Programs Uninstaller"}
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
  else if (activeSubTab === "programs") await renderProgramsTab(panel, ctx);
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

async function renderProgramsTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  panel.innerHTML = `<section class="card"><div class="card-desc">${isVi ? "Đang đọc danh sách phần mềm Win32 đã cài đặt từ Windows Registry..." : "Reading installed Win32 programs from Windows Registry..."}</div></section>`;

  let programs = await rpc("programs.list");
  let filterText = "";
  let sortBy = "name";
  let sourceFilter = "all";

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">🗑️ ${isVi ? "Gỡ Bỏ Phần Mềm Win32 (Tất Cả Phần Mềm Đã Cài)" : "Installed Win32 Programs Uninstaller"}</div>
          <div class="card-desc" id="programsSummary"></div>
        </div>
        <button type="button" class="btn btn-sm" id="btnRefreshPrograms">↻ ${isVi ? "Làm mới" : "Refresh"}</button>
      </div>

      <div class="input-row" style="flex-wrap:wrap;">
        <input type="text" class="input" id="inpProgramsSearch" style="flex:1;min-width:210px;" placeholder="${isVi ? "🔍 Tìm tên phần mềm, nhà phát hành, phiên bản..." : "🔍 Search program name, publisher, version..."}" />
        <select class="select" id="selProgramsSource" style="width:auto;min-width:130px;">
          <option value="all">${isVi ? "Tất cả nguồn" : "All sources"}</option>
          <option value="HKLM64">HKLM 64-bit</option>
          <option value="HKLM32">HKLM 32-bit</option>
          <option value="HKCU">HKCU (User)</option>
        </select>
        <select class="select" id="selProgramsSort" style="width:auto;min-width:165px;">
          <option value="name">${isVi ? "Sắp xếp: Tên (A → Z)" : "Sort: Name (A → Z)"}</option>
          <option value="size">${isVi ? "Sắp xếp: Dung lượng lớn nhất" : "Sort: Largest Size"}</option>
          <option value="date">${isVi ? "Sắp xếp: Cài gần đây nhất" : "Sort: Most Recent"}</option>
        </select>
      </div>

      <div class="list-stack" id="programsList"></div>

      <div class="banner banner-info" style="font-size:12px;">
        <span>🛡️</span>
        <div>${isVi
          ? "An toàn gỡ cài đặt: WinCare Studio kích hoạt trực tiếp trình gỡ cài đặt gốc đã đăng ký trong Windows Registry (HKLM64 / HKLM32 / HKCU & msiexec) theo ID đã xác thực, không xóa cưỡng bức tệp hệ thống."
          : "Safe uninstallation: WinCare Studio invokes each application's official Registry uninstaller (HKLM64 / HKLM32 / HKCU & msiexec) looked up server-side by verified ID."}</div>
      </div>
    </div>
  `;

  const summaryEl = document.getElementById("programsSummary");
  const listEl = document.getElementById("programsList");
  const searchEl = document.getElementById("inpProgramsSearch");
  const sourceEl = document.getElementById("selProgramsSource");
  const sortEl = document.getElementById("selProgramsSort");
  const refreshBtn = document.getElementById("btnRefreshPrograms");

  const renderRows = () => {
    const q = filterText.trim().toLowerCase();
    const totalKb = programs.reduce((acc, p) => acc + (p.estimatedSizeKb || 0), 0);

    let items = programs.filter((p) => {
      if (sourceFilter !== "all" && p.registrySource !== sourceFilter) return false;
      if (!q) return true;
      return (p.name || "").toLowerCase().includes(q)
        || (p.publisher || "").toLowerCase().includes(q)
        || (p.version || "").toLowerCase().includes(q);
    });

    items = [...items].sort((a, b) => {
      if (sortBy === "size") {
        return (b.estimatedSizeKb || 0) - (a.estimatedSizeKb || 0) || (a.name || "").localeCompare(b.name || "");
      }
      if (sortBy === "date") {
        return (b.installDate || "").localeCompare(a.installDate || "") || (a.name || "").localeCompare(b.name || "");
      }
      return (a.name || "").localeCompare(b.name || "");
    });

    const filteredKb = items.reduce((acc, p) => acc + (p.estimatedSizeKb || 0), 0);
    summaryEl.textContent = isVi
      ? `Hiển thị ${items.length}/${programs.length} phần mềm Win32 • Ước tính chiếm ${formatBytes((q || sourceFilter !== "all" ? filteredKb : totalKb) * 1024)}`
      : `Showing ${items.length}/${programs.length} Win32 programs • Estimated size ${formatBytes((q || sourceFilter !== "all" ? filteredKb : totalKb) * 1024)}`;

    if (items.length === 0) {
      listEl.innerHTML = `<div class="banner banner-info"><span>ℹ️</span><div>${isVi ? "Không tìm thấy phần mềm nào khớp bộ lọc hiện tại." : "No installed programs match the current filter."}</div></div>`;
      return;
    }

    listEl.innerHTML = items.map((p) => {
      const sizeStr = p.estimatedSizeKb > 0 ? formatBytes(p.estimatedSizeKb * 1024) : (isVi ? "Không rõ" : "N/A");
      const metaParts = [
        p.publisher || (isVi ? "Chưa rõ nhà phát hành" : "Unknown publisher"),
        p.installDate ? `${isVi ? "Cài ngày" : "Installed"}: ${p.installDate}` : null,
        `${isVi ? "Dung lượng" : "Size"}: ${sizeStr}`
      ].filter(Boolean);

      return `
        <div class="list-row" style="gap:12px;flex-wrap:wrap;">
          <div class="row-main">
            <div class="row-title">
              <span>${escapeHtml(p.name)}</span>
              ${p.version ? `<span class="badge mono">${escapeHtml(p.version)}</span>` : ""}
              <span class="badge badge-accent mono">${escapeHtml(p.registrySource)}</span>
              ${p.isMsi ? `<span class="badge badge-success mono">MSI</span>` : ""}
            </div>
            <div class="row-sub">${escapeHtml(metaParts.join(" • "))}</div>
          </div>
          <div style="display:flex;gap:6px;flex-wrap:wrap;align-items:center;">
            ${p.installLocation ? `<button type="button" class="btn btn-sm" data-prog-folder="${escapeHtml(p.id)}" title="${escapeHtml(p.installLocation)}">📁 ${isVi ? "Thư mục" : "Folder"}</button>` : ""}
            <button type="button" class="btn btn-danger btn-sm" data-prog-uninstall="${escapeHtml(p.id)}" data-prog-name="${escapeHtml(p.name)}">🗑️ ${isVi ? "Gỡ cài đặt" : "Uninstall"}</button>
          </div>
        </div>
      `;
    }).join("");

    listEl.querySelectorAll("[data-prog-folder]").forEach((btn) => {
      btn.onclick = async () => {
        const res = await rpc("programs.openFolder", { id: btn.dataset.progFolder });
        ctx.toast(res.message, res.success ? "success" : "error");
      };
    });

    listEl.querySelectorAll("[data-prog-uninstall]").forEach((btn) => {
      btn.onclick = async () => {
        const id = btn.dataset.progUninstall;
        const name = btn.dataset.progName || id;
        const ok = window.confirm(isVi
          ? `Khởi chạy trình gỡ cài đặt chính thức cho "${name}"?\n(Sau khi hoàn tất trong cửa sổ gỡ cài đặt của phần mềm, hãy bấm "Làm mới" để cập nhật danh sách).`
          : `Launch the official uninstaller for "${name}"?`);
        if (!ok) return;
        btn.disabled = true;
        try {
          const res = await rpc("programs.uninstall", { id });
          ctx.toast(res.message, res.success ? "success" : "error");
        } finally {
          btn.disabled = false;
        }
      };
    });
  };

  searchEl.oninput = () => {
    filterText = searchEl.value;
    renderRows();
  };
  sourceEl.onchange = () => {
    sourceFilter = sourceEl.value;
    renderRows();
  };
  sortEl.onchange = () => {
    sortBy = sortEl.value;
    renderRows();
  };
  refreshBtn.onclick = async () => {
    refreshBtn.disabled = true;
    try {
      programs = await rpc("programs.list");
      renderRows();
      ctx.toast(isVi ? `Đã làm mới ${programs.length} phần mềm Win32.` : `Refreshed ${programs.length} installed programs.`, "info");
    } finally {
      refreshBtn.disabled = false;
    }
  };

  renderRows();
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
