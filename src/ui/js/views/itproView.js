import { rpc, isNativeDesktop } from "../bridge.js";
import { escapeHtml, formatBytes } from "../i18n.js";
import { openSafeExternalUrl } from "../authorDonate.js";

let activeSubTab = "apps";

export function setItProSubTab(tab) {
  if (["apps", "office", "drivers", "unattend"].includes(tab)) activeSubTab = tab;
}

export async function renderItProView(container, ctx) {
  const isVi = ctx.lang === "vi";

  container.innerHTML = `
    <div class="view-container">
      <div class="subtabs">
        <button type="button" class="subtab-btn ${activeSubTab === "apps" ? "active" : ""}" data-sub="apps">
          📥 ${isVi ? "Kho Phần Mềm & Runtime (WinGet)" : "WinGet App & Runtime Hub"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "drivers" ? "active" : ""}" data-sub="drivers">
          🔌 ${isVi ? "Quản Lý Driver & Sao Lưu" : "Driver Store Manager"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "office" ? "active" : ""}" data-sub="office">
          📄 ${isVi ? "Cấu Hình Office ODT" : "Office ODT XML Studio"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "unattend" ? "active" : ""}" data-sub="unattend">
          ⚙️ ${isVi ? "Unattend XML Studio" : "Safe Unattend XML Studio"}
        </button>
      </div>
      <div id="itProSubPanel"></div>
    </div>
  `;

  container.querySelectorAll("[data-sub]").forEach((b) => {
    b.onclick = () => { activeSubTab = b.getAttribute("data-sub"); renderItProView(container, ctx); };
  });

  const panel = document.getElementById("itProSubPanel");
  if (activeSubTab === "apps") await renderAppsTab(panel, ctx);
  else if (activeSubTab === "office") await renderOfficeTab(panel, ctx);
  else if (activeSubTab === "drivers") await renderDriversTab(panel, ctx);
  else await renderUnattendTab(panel, ctx);
}

const CATEGORY_META = [
  { id: "All",       vi: "Tất cả",           en: "All" },
  { id: "Runtime",   vi: "Runtime (Lõi)",    en: "Runtime" },
  { id: "Browser",   vi: "Trình duyệt",      en: "Browsers" },
  { id: "Office",    vi: "Văn phòng & VN",   en: "Office & VN" },
  { id: "Chat",      vi: "Chat & Họp",       en: "Chat & Meet" },
  { id: "Utilities", vi: "Tiện ích",         en: "Utilities" },
  { id: "Media",     vi: "Đa phương tiện",   en: "Media & Design" },
  { id: "Developer", vi: "Lập trình & IT",   en: "Dev & IT Pro" },
  { id: "Support",   vi: "Hỗ trợ & Bảo mật", en: "Remote & Security" },
  { id: "Gaming",    vi: "Game",             en: "Gaming" }
];

const QUICK_BUNDLES = [
  {
    id: "vn-office",
    labelVi: "🇻🇳 Bộ Văn Phòng VN",
    labelEn: "🇻🇳 VN Office Pack",
    ids: ["UniKey.UniKey", "VNGCorp.Zalo", "Google.Chrome", "7zip.7zip", "SumatraPDF.SumatraPDF", "DucFabulous.UltraViewer"]
  },
  {
    id: "runtime-aio",
    labelVi: "⚙️ Đủ Bộ Runtime",
    labelEn: "⚙️ Full Runtimes",
    ids: ["Microsoft.VCRedist.2015+.x64", "Microsoft.VCRedist.2015+.x86", "Microsoft.DotNet.DesktopRuntime.8", "Microsoft.DirectX", "Microsoft.EdgeWebView2Runtime"]
  },
  {
    id: "dev-it",
    labelVi: "💻 Bộ Dev / IT Pro",
    labelEn: "💻 Dev & IT Pro Pack",
    ids: ["Microsoft.VisualStudioCode", "Git.Git", "OpenJS.NodeJS.LTS", "Python.Python.3.12", "Microsoft.WindowsTerminal", "Notepad++.Notepad++", "Microsoft.PowerToys"]
  }
];

async function renderAppsTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const catalog = await rpc("itpro.software");

  let activeCat = "All";
  let searchText = "";
  const selectedIds = new Set();
  const installState = new Map(); // wingetId -> 'installing' | 'done' | 'error'
  let batchRunning = false;

  const counts = { All: catalog.length };
  for (const app of catalog) {
    counts[app.category] = (counts[app.category] || 0) + 1;
  }

  panel.innerHTML = `
    <div style="display:flex;flex-direction:column;gap:16px;">
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">📥 ${isVi ? `Kho Phần Mềm & Runtime Chính Hãng (${catalog.length} Ứng Dụng WinGet)` : `Curated Official WinGet Software Hub (${catalog.length} Apps)`}</div>
            <div class="card-desc">${isVi ? "100% nguồn Microsoft WinGet chính chủ — hỗ trợ lọc danh mục, tích chọn cài hàng loạt 1-Click và tìm trực tiếp 10.000+ ứng dụng trên WinGet" : "100% official Microsoft WinGet manifests — filter by category, multi-select batch install, or search the entire WinGet catalog"}</div>
          </div>
          <button type="button" class="btn btn-sm" id="btnUpgradeAllWinget">↻ ${isVi ? "Cập Nhật Tất Cả (WinGet)" : "Upgrade All Apps"}</button>
        </div>

        <!-- Search & Quick Bundles -->
        <div style="display:flex;flex-wrap:wrap;gap:8px;align-items:center;">
          <input type="text" class="input" id="inpAppFilter" style="flex:1;min-width:220px;" placeholder="${isVi ? "🔍 Lọc nhanh trong kho: Zalo, UniKey, Chrome, CapCut, VS Code, IDM, PDF..." : "🔍 Filter catalog: Chrome, VS Code, VLC, 7-Zip, PowerToys..."}" />
          ${QUICK_BUNDLES.map((b) => `<button type="button" class="btn btn-sm" data-bundle="${b.id}">${isVi ? b.labelVi : b.labelEn}</button>`).join("")}
        </div>

        <!-- Category Filter Pills -->
        <div style="display:flex;flex-wrap:wrap;gap:6px;" id="appCategoryBar">
          ${CATEGORY_META.map((c) => `
            <button type="button" class="btn btn-sm ${c.id === "All" ? "btn-primary" : ""}" data-app-cat="${c.id}">
              ${isVi ? c.vi : c.en} <span class="mono" style="opacity:0.8;">(${counts[c.id] || 0})</span>
            </button>
          `).join("")}
        </div>

        <!-- Batch Action Bar -->
        <div id="batchInstallBar" style="display:none;align-items:center;justify-content:space-between;gap:10px;padding:10px 14px;border-radius:var(--radius-sm);background:var(--accent-soft);border:1px solid var(--border-subtle);flex-wrap:wrap;">
          <div style="font-size:13px;font-weight:600;color:var(--text-primary);" id="batchSelectionSummary"></div>
          <div style="display:flex;gap:8px;align-items:center;">
            <button type="button" class="btn btn-sm" id="btnClearBatchSelection">${isVi ? "Bỏ chọn" : "Clear"}</button>
            <button type="button" class="btn btn-primary btn-sm" id="btnRunBatchInstall">⚡ ${isVi ? "Cài Hàng Loạt Đã Chọn" : "Install Selected"}</button>
          </div>
        </div>

        <!-- Curated App Grid -->
        <div class="grid-3" id="appCatalogGrid"></div>
      </section>

      <!-- Live Microsoft WinGet Search -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🔎 ${isVi ? "Tìm & Cài Trực Tiếp Từ Kho Microsoft WinGet (10.000+ Phần Mềm)" : "Live Microsoft WinGet Repository Search (10,000+ Packages)"}</div>
            <div class="card-desc">${isVi ? "Chưa thấy phần mềm bạn cần ở trên? Nhập tên ứng dụng (vd: blender, figma, wechat, kmplayer, f.lux...) để tìm trực tiếp từ kho chính thức của Microsoft." : "Need an app not listed above? Search the official Microsoft WinGet catalog directly and install with 1 click."}</div>
          </div>
        </div>
        <div class="input-row">
          <input type="text" class="input" id="inpLiveWingetQuery" placeholder="${isVi ? "Nhập tên phần mềm cần tìm trên Microsoft WinGet (vd: Figma, PotPlayer, Telegram...)" : "Enter software name (e.g. Figma, PotPlayer, Windirstat...)..."}" />
          <button type="button" class="btn btn-primary" id="btnSearchLiveWinget">🔍 ${isVi ? "Tìm trên WinGet" : "Search WinGet"}</button>
        </div>
        <div id="liveWingetResults" class="list-stack"></div>
      </section>
    </div>
  `;

  const gridEl = document.getElementById("appCatalogGrid");
  const batchBar = document.getElementById("batchInstallBar");
  const batchSummary = document.getElementById("batchSelectionSummary");
  const btnRunBatch = document.getElementById("btnRunBatchInstall");

  const updateBatchBar = () => {
    if (selectedIds.size > 0) {
      batchBar.style.display = "flex";
      batchSummary.textContent = isVi
        ? `Đã chọn ${selectedIds.size} phần mềm để cài tự động qua WinGet`
        : `${selectedIds.size} app(s) queued for silent WinGet installation`;
      btnRunBatch.textContent = batchRunning
        ? (isVi ? "⏳ Đang cài hàng loạt..." : "⏳ Installing batch...")
        : (isVi ? `⚡ Cài Hàng Loạt (${selectedIds.size} app)` : `⚡ Install Selected (${selectedIds.size})`);
      btnRunBatch.disabled = batchRunning;
    } else {
      batchBar.style.display = "none";
    }
  };

  const renderGrid = () => {
    const q = searchText.trim().toLowerCase();
    const filtered = catalog.filter((app) => {
      if (activeCat !== "All" && app.category !== activeCat) return false;
      if (!q) return true;
      return app.name.toLowerCase().includes(q)
        || app.wingetId.toLowerCase().includes(q)
        || app.category.toLowerCase().includes(q)
        || app.descriptionVi.toLowerCase().includes(q)
        || app.descriptionEn.toLowerCase().includes(q);
    });

    if (filtered.length === 0) {
      gridEl.innerHTML = `
        <div style="grid-column:1 / -1;padding:18px;text-align:center;color:var(--text-secondary);">
          ${isVi ? "Không tìm thấy ứng dụng khớp trong danh mục tuyển chọn. Hãy thử ô <strong>Tìm trực tiếp trên Microsoft WinGet</strong> bên dưới!" : "No curated match found. Try the <strong>Live WinGet Search</strong> box below!"}
        </div>
      `;
      return;
    }

    gridEl.innerHTML = filtered.map((app) => {
      const checked = selectedIds.has(app.wingetId);
      const st = installState.get(app.wingetId);
      let btnLabel = isVi ? "Cài đặt" : "Install";
      let btnClass = "btn-primary";
      if (st === "installing") { btnLabel = isVi ? "Đang cài..." : "Installing..."; btnClass = ""; }
      else if (st === "done") { btnLabel = isVi ? "✓ Đã cài" : "✓ Installed"; btnClass = "btn-success"; }
      else if (st === "error") { btnLabel = isVi ? "Thử lại" : "Retry"; btnClass = "btn-danger"; }

      return `
        <div class="list-row" style="flex-direction:column;align-items:stretch;gap:8px;${checked ? "border-color:var(--accent);" : ""}">
          <div style="display:flex;justify-content:space-between;align-items:flex-start;gap:6px;">
            <label style="display:flex;align-items:center;gap:8px;cursor:pointer;min-width:0;flex:1;">
              <input type="checkbox" class="chk" data-select-app="${escapeHtml(app.wingetId)}" ${checked ? "checked" : ""} ${batchRunning ? "disabled" : ""} />
              <strong style="font-size:13.5px;line-height:1.3;">${escapeHtml(app.name)}</strong>
            </label>
            <span class="badge ${app.isRuntime ? "badge-warning" : "badge-accent"}">${escapeHtml(app.category)}</span>
          </div>
          <div class="row-sub" style="flex:1;">${escapeHtml(isVi ? app.descriptionVi : app.descriptionEn)}</div>
          <div style="display:flex;justify-content:space-between;align-items:center;gap:6px;">
            <span class="mono" style="font-size:10.5px;color:var(--text-muted);overflow:hidden;text-overflow:ellipsis;white-space:nowrap;" title="${escapeHtml(app.wingetId)}">${escapeHtml(app.wingetId)}</span>
            <div style="display:flex;gap:5px;flex-shrink:0;">
              ${app.officialUrl ? `<button type="button" class="btn btn-ghost btn-sm" data-open-home="${escapeHtml(app.officialUrl)}" title="${isVi ? "Mở trang chủ chính thức" : "Open official website"}">↗</button>` : ""}
              <button type="button" class="btn ${btnClass} btn-sm" data-install-winget="${escapeHtml(app.wingetId)}" ${st === "installing" || batchRunning ? "disabled" : ""}>${btnLabel}</button>
            </div>
          </div>
        </div>
      `;
    }).join("");

    gridEl.querySelectorAll("[data-select-app]").forEach((chk) => {
      chk.onchange = () => {
        const id = chk.dataset.selectApp;
        if (chk.checked) selectedIds.add(id);
        else selectedIds.delete(id);
        updateBatchBar();
        renderGrid();
      };
    });

    gridEl.querySelectorAll("[data-open-home]").forEach((btn) => {
      btn.onclick = async () => {
        try {
          await rpc("ui.openExternal", { url: btn.dataset.openHome });
        } catch {
          window.open(btn.dataset.openHome, "_blank", "noopener");
        }
      };
    });

    gridEl.querySelectorAll("[data-install-winget]").forEach((btn) => {
      btn.onclick = async () => {
        const wingetId = btn.dataset.installWinget;
        installState.set(wingetId, "installing");
        renderGrid();
        try {
          const res = await rpc("itpro.installApp", { wingetId });
          installState.set(wingetId, res.success ? "done" : "error");
          ctx.toast(res.message, res.success ? "success" : "error");
        } catch (err) {
          installState.set(wingetId, "error");
          ctx.toast(err.message || String(err), "error");
        }
        renderGrid();
      };
    });
  };

  renderGrid();
  updateBatchBar();

  document.getElementById("inpAppFilter").oninput = (e) => {
    searchText = e.target.value || "";
    renderGrid();
  };

  panel.querySelectorAll("[data-app-cat]").forEach((btn) => {
    btn.onclick = () => {
      activeCat = btn.dataset.appCat;
      panel.querySelectorAll("[data-app-cat]").forEach((b) => {
        b.classList.toggle("btn-primary", b.dataset.appCat === activeCat);
      });
      renderGrid();
    };
  });

  panel.querySelectorAll("[data-bundle]").forEach((btn) => {
    btn.onclick = () => {
      const bundle = QUICK_BUNDLES.find((b) => b.id === btn.dataset.bundle);
      if (!bundle) return;
      bundle.ids.forEach((id) => selectedIds.add(id));
      updateBatchBar();
      renderGrid();
      ctx.toast(
        isVi ? `Đã chọn nhanh ${bundle.ids.length} ứng dụng trong ${bundle.labelVi}. Bấm "Cài Hàng Loạt" để tiến hành!` : `Selected ${bundle.ids.length} apps from ${bundle.labelEn}.`,
        "info"
      );
    };
  });

  document.getElementById("btnClearBatchSelection").onclick = () => {
    if (batchRunning) return;
    selectedIds.clear();
    updateBatchBar();
    renderGrid();
  };

  btnRunBatch.onclick = async () => {
    if (batchRunning || selectedIds.size === 0) return;
    batchRunning = true;
    const queue = [...selectedIds];
    let okCount = 0;
    let failCount = 0;
    updateBatchBar();
    renderGrid();

    for (let i = 0; i < queue.length; i++) {
      const id = queue[i];
      installState.set(id, "installing");
      batchSummary.textContent = isVi
        ? `⏳ [${i + 1}/${queue.length}] Đang cài đặt ${id}...`
        : `⏳ [${i + 1}/${queue.length}] Installing ${id}...`;
      renderGrid();
      try {
        const res = await rpc("itpro.installApp", { wingetId: id });
        if (res.success) {
          okCount++;
          installState.set(id, "done");
          selectedIds.delete(id);
        } else {
          failCount++;
          installState.set(id, "error");
        }
      } catch {
        failCount++;
        installState.set(id, "error");
      }
      renderGrid();
    }

    batchRunning = false;
    updateBatchBar();
    renderGrid();
    ctx.toast(
      isVi
        ? `Hoàn tất cài hàng loạt: ${okCount} thành công${failCount > 0 ? `, ${failCount} lỗi` : ""}.`
        : `Batch install finished: ${okCount} succeeded${failCount > 0 ? `, ${failCount} failed` : ""}.`,
      failCount === 0 ? "success" : "error"
    );
  };

  document.getElementById("btnUpgradeAllWinget").onclick = async () => {
    const btn = document.getElementById("btnUpgradeAllWinget");
    btn.disabled = true;
    try {
      const res = await rpc("itpro.upgradeAll");
      ctx.toast(res.message, res.success ? "success" : "error");
    } catch (err) {
      ctx.toast(err.message || String(err), "error");
    } finally {
      btn.disabled = false;
    }
  };

  const runLiveSearch = async () => {
    const query = document.getElementById("inpLiveWingetQuery").value.trim();
    const resBox = document.getElementById("liveWingetResults");
    if (query.length < 2) {
      ctx.toast(isVi ? "Nhập ít nhất 2 ký tự để tìm trên WinGet." : "Enter at least 2 characters to search WinGet.", "error");
      return;
    }
    const btn = document.getElementById("btnSearchLiveWinget");
    btn.disabled = true;
    resBox.innerHTML = `<div class="row-sub">${isVi ? "⏳ Đang truy vấn kho Microsoft WinGet..." : "⏳ Querying official Microsoft WinGet catalog..."}</div>`;
    try {
      const results = await rpc("itpro.searchWinget", { query });
      if (!results || results.length === 0) {
        resBox.innerHTML = `<div class="row-sub">${isVi ? "Không tìm thấy gói phần mềm phù hợp trên nguồn WinGet." : "No matching packages found on WinGet."}</div>`;
        return;
      }
      resBox.innerHTML = results.map((item) => `
        <div class="list-row">
          <div class="row-main">
            <div class="row-title">
              <span>${escapeHtml(item.name)}</span>
              ${item.version ? `<span class="badge badge-accent mono">${escapeHtml(item.version)}</span>` : ""}
            </div>
            <div class="row-sub mono">${escapeHtml(item.wingetId)} • source: ${escapeHtml(item.source || "winget")}</div>
          </div>
          <button type="button" class="btn btn-primary btn-sm" data-install-live="${escapeHtml(item.wingetId)}">${isVi ? "Cài đặt" : "Install"}</button>
        </div>
      `).join("");

      resBox.querySelectorAll("[data-install-live]").forEach((ib) => {
        ib.onclick = async () => {
          const wingetId = ib.dataset.installLive;
          const orig = ib.textContent;
          ib.disabled = true;
          ib.textContent = isVi ? "Đang cài..." : "Installing...";
          try {
            const r = await rpc("itpro.installApp", { wingetId, allowOfficialWinget: true });
            ctx.toast(r.message, r.success ? "success" : "error");
            ib.textContent = r.success ? (isVi ? "✓ Đã cài" : "✓ Installed") : orig;
            if (r.success) ib.className = "btn btn-success btn-sm";
          } catch (err) {
            ctx.toast(err.message || String(err), "error");
            ib.textContent = orig;
          } finally {
            ib.disabled = false;
          }
        };
      });
    } catch (err) {
      resBox.innerHTML = `<div class="row-sub">${escapeHtml(err.message || String(err))}</div>`;
    } finally {
      btn.disabled = false;
    }
  };

  document.getElementById("btnSearchLiveWinget").onclick = runLiveSearch;
  document.getElementById("inpLiveWingetQuery").onkeydown = (e) => {
    if (e.key === "Enter") runLiveSearch();
  };
}

async function renderOfficeTab(panel, ctx) {
  const isVi = ctx.lang === "vi";

  panel.innerHTML = `
    <div class="grid-2">
      <section class="card">
        <div class="card-title">📄 ${isVi ? "Tạo Tệp Cấu Hình Microsoft Office ODT" : "Microsoft Office Deployment Tool XML Builder"}</div>
        <div class="card-desc">${isVi ? "Chọn đúng ứng dụng cần thiết (chỉ cài Word, Excel, PowerPoint...) giúp giảm 60% dung lượng ổ C." : "Install only the Office apps you actually use via official Microsoft ODT XML."}</div>

        <div class="grid-2">
          <div>
            <label class="field-label">${isVi ? "Phiên bản Office" : "Edition"}</label>
            <select class="select" id="odtEdition">
              <option value="ProPlus2024Volume">Office LTSC 2024 ProPlus</option>
              <option value="O365ProPlusRetail">Microsoft 365 Apps</option>
              <option value="ProPlus2021Volume">Office LTSC 2021 ProPlus</option>
              <option value="HomeBusiness2024Retail">Office 2024 Home &amp; Business</option>
            </select>
          </div>
          <div>
            <label class="field-label">${isVi ? "Kiến trúc & Ngôn ngữ" : "Arch & Language"}</label>
            <div class="input-row">
              <select class="select" id="odtArch"><option value="64">64-bit</option><option value="32">32-bit</option></select>
              <select class="select" id="odtLang"><option value="en-US">en-US</option><option value="vi-VN">vi-VN</option></select>
            </div>
          </div>
        </div>

        <div style="display:grid;grid-template-columns:repeat(2,1fr);gap:8px;">
          ${[
            ["odtWord", "Word", true], ["odtExcel", "Excel", true],
            ["odtPpt", "PowerPoint", true], ["odtOutlook", "Outlook", false],
            ["odtOneNote", "OneNote", false], ["odtAccess", "Access", false],
            ["odtVisio", "Visio Pro 2024", false], ["odtProject", "Project Pro 2024", false]
          ].map(([id, label, checked]) => `
            <label class="list-row" style="padding:8px 11px;cursor:pointer;">
              <span>${label}</span>
              <input type="checkbox" class="chk" id="${id}" ${checked ? "checked" : ""} />
            </label>
          `).join("")}
        </div>

        <button type="button" class="btn btn-primary" id="btnGenOdt">${isVi ? "Tạo Cấu Hình XML" : "Generate ODT XML"}</button>
      </section>

      <section class="card">
        <div class="card-header">
          <div class="card-title">configuration.xml</div>
          <button type="button" class="btn btn-sm" id="btnCopyOdt">📋 Copy XML</button>
        </div>
        <textarea class="textarea" id="txtOdtXml" readonly></textarea>
      </section>
    </div>
  `;

  const generate = async () => {
    const edition = document.getElementById("odtEdition").value;
    const channel = edition.includes("2024") ? "PerpetualVL2024" : edition.includes("2021") ? "PerpetualVL2021" : "Current";
    const res = await rpc("itpro.officeXml", {
      edition,
      channel,
      architecture: document.getElementById("odtArch").value,
      language: document.getElementById("odtLang").value,
      includeWord: document.getElementById("odtWord").checked,
      includeExcel: document.getElementById("odtExcel").checked,
      includePowerPoint: document.getElementById("odtPpt").checked,
      includeOutlook: document.getElementById("odtOutlook").checked,
      includeOneNote: document.getElementById("odtOneNote").checked,
      includeAccess: document.getElementById("odtAccess").checked,
      includeVisio: document.getElementById("odtVisio").checked,
      includeProject: document.getElementById("odtProject").checked
    });
    document.getElementById("txtOdtXml").value = res.xml;
  };

  document.getElementById("btnGenOdt").onclick = async () => { await generate(); ctx.toast(isVi ? "Đã tạo configuration.xml chuẩn Microsoft ODT." : "Generated ODT XML.", "success"); };
  document.getElementById("btnCopyOdt").onclick = () => {
    navigator.clipboard?.writeText(document.getElementById("txtOdtXml").value);
    ctx.toast(isVi ? "Đã sao chép configuration.xml!" : "Copied XML!", "success");
  };

  await generate();
}

const DRIVER_CAT_ICONS = {
  network: "🌐",
  display: "🎮",
  audio: "🔊",
  usb: "🔌",
  chipset: "🧩",
  storage: "💾",
  bluetooth: "📶",
  printer: "🖨️",
  input: "⌨️",
  camera: "📷",
  other: "📦"
};

async function renderDriversTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  panel.innerHTML = `<section class="card"><div class="card-desc">${isVi ? "Đang quét kho DriverStore Windows (pnputil)..." : "Scanning Windows Driver Store (pnputil)..."}</div></section>`;

  let [drivers, info] = await Promise.all([
    rpc("drivers.list"),
    rpc("itpro.oemDriver")
  ]);

  let filterText = "";
  const selectedInf = new Set();
  const collapsedCats = new Set();
  let busy = false;

  const pickOrPromptFolder = async (defaultPath, promptVi, promptEn) => {
    if (isNativeDesktop()) {
      const picked = await rpc("ui.pickFolder");
      if (picked && !picked.cancelled && picked.path) return picked.path;
      return null;
    }
    const val = window.prompt(isVi ? promptVi : promptEn, defaultPath);
    return val ? val.trim() : null;
  };

  const renderDriverUi = () => {
    const q = filterText.trim().toLowerCase();
    const filtered = drivers.filter((d) => {
      if (!q) return true;
      return (d.originalName || "").toLowerCase().includes(q)
        || (d.publishedName || "").toLowerCase().includes(q)
        || (d.providerName || "").toLowerCase().includes(q)
        || (d.className || "").toLowerCase().includes(q)
        || (d.categoryNameVi || "").toLowerCase().includes(q)
        || (d.categoryNameEn || "").toLowerCase().includes(q);
    });

    const supersededList = drivers.filter((d) => d.isSuperseded);
    const totalBytes = drivers.reduce((acc, d) => acc + (d.sizeBytes || 0), 0);
    const oldBytes = supersededList.reduce((acc, d) => acc + (d.sizeBytes || 0), 0);

    // Group filtered drivers by categoryId
    const groupsMap = new Map();
    for (const d of filtered) {
      if (!groupsMap.has(d.categoryId)) {
        groupsMap.set(d.categoryId, {
          id: d.categoryId,
          name: isVi ? d.categoryNameVi : d.categoryNameEn,
          items: [],
          totalBytes: 0
        });
      }
      const g = groupsMap.get(d.categoryId);
      g.items.push(d);
      g.totalBytes += (d.sizeBytes || 0);
    }
    const groups = Array.from(groupsMap.values()).sort((a, b) => b.totalBytes - a.totalBytes || a.name.localeCompare(b.name));

    panel.innerHTML = `
      <div style="display:flex;flex-direction:column;gap:16px;">
        <!-- Driver Store Manager -->
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🔌 ${isVi ? "Quản Lý Driver Chuyên Nghiệp (Sao Lưu, Khôi Phục & Dọn Bản Cũ)" : "Professional Driver Store Manager"}</div>
              <div class="card-desc">
                ${isVi
                  ? `${drivers.length} gói driver bên thứ ba • Tổng dung lượng: ${formatBytes(totalBytes)}` + (supersededList.length > 0 ? ` • Phát hiện ${supersededList.length} bản cũ (${formatBytes(oldBytes)})` : "")
                  : `${drivers.length} third-party driver packages • Total size: ${formatBytes(totalBytes)}` + (supersededList.length > 0 ? ` • ${supersededList.length} superseded (${formatBytes(oldBytes)})` : "")}
              </div>
            </div>
            <div style="display:flex;gap:8px;flex-wrap:wrap;">
              <button type="button" class="btn btn-sm" id="btnDrvBackup" ${busy ? "disabled" : ""}>💾 ${isVi ? "Sao lưu tất cả" : "Backup All"}</button>
              <button type="button" class="btn btn-sm" id="btnDrvRestore" ${busy ? "disabled" : ""}>📥 ${isVi ? "Khôi phục" : "Restore"}</button>
              <button type="button" class="btn btn-sm ${supersededList.length > 0 ? "btn-primary" : ""}" id="btnDrvSelectOld" ${busy || supersededList.length === 0 ? "disabled" : ""}>
                🧹 ${isVi ? `Chọn driver cũ (${supersededList.length})` : `Select Old (${supersededList.length})`}
              </button>
              <button type="button" class="btn btn-sm" id="btnDrvRefresh" ${busy ? "disabled" : ""}>↻ ${isVi ? "Làm mới" : "Refresh"}</button>
            </div>
          </div>

          <div class="input-row">
            <input type="text" class="input" id="inpDrvSearch" value="${escapeHtml(filterText)}" placeholder="${isVi ? "🔍 Tìm INF, thiết bị, nhà cung cấp, nhóm driver (vd: NVIDIA, Intel, Realtek, net...)" : "🔍 Search INF, device, provider, category..."}" />
            <button type="button" class="btn btn-danger btn-sm" id="btnDrvDeleteSel" ${busy || selectedInf.size === 0 ? "disabled" : ""}>
              🗑️ ${isVi ? `Xóa đã chọn (${selectedInf.size})` : `Delete Selected (${selectedInf.size})`}
            </button>
          </div>

          ${groups.length === 0 ? `
            <div class="banner banner-info"><span>ℹ️</span><div>${isVi ? "Không tìm thấy gói driver nào khớp từ khóa." : "No matching driver packages found."}</div></div>
          ` : `
            <div class="driver-groups-list">
              ${groups.map((g) => {
                const isCollapsed = collapsedCats.has(g.id);
                const allSelected = g.items.length > 0 && g.items.every((item) => selectedInf.has(item.publishedName));
                return `
                  <div class="driver-group-card">
                    <div class="driver-group-header" data-toggle-cat="${escapeHtml(g.id)}">
                      <div style="display:flex;align-items:center;gap:10px;min-width:0;">
                        <input type="checkbox" class="chk" data-cat-chk="${escapeHtml(g.id)}" ${allSelected ? "checked" : ""} />
                        <span class="mono" style="color:var(--text-muted);width:12px;">${isCollapsed ? "▸" : "▾"}</span>
                        <span>${DRIVER_CAT_ICONS[g.id] || "📦"}</span>
                        <strong style="font-size:13.5px;">${escapeHtml(g.name)}</strong>
                        <span class="badge">${g.items.length} ${isVi ? "gói" : "pkgs"}</span>
                      </div>
                      <span class="mono" style="font-size:12px;color:var(--text-secondary);font-weight:700;">${g.totalBytes > 0 ? formatBytes(g.totalBytes) : "--"}</span>
                    </div>
                    ${isCollapsed ? "" : `
                      <div class="driver-group-rows">
                        ${g.items.map((d) => {
                          const checked = selectedInf.has(d.publishedName);
                          return `
                            <label class="driver-row ${checked ? "selected" : ""}">
                              <input type="checkbox" class="chk" data-inf-chk="${escapeHtml(d.publishedName)}" ${checked ? "checked" : ""} />
                              <div class="driver-col-inf">
                                <div class="mono" style="font-weight:700;font-size:12.5px;color:var(--text-primary);display:flex;align-items:center;gap:6px;flex-wrap:wrap;">
                                  <span>${escapeHtml(d.originalName)}</span>
                                  ${d.isSuperseded ? `<span class="badge badge-warning">${isVi ? "Bản cũ" : "Old"}</span>` : ""}
                                </div>
                                <div class="mono" style="font-size:11px;color:var(--text-muted);">${escapeHtml(d.publishedName)}</div>
                              </div>
                              <div class="driver-col-class">${escapeHtml(d.className)}</div>
                              <div class="driver-col-provider">${escapeHtml(d.providerName)}</div>
                              <div class="driver-col-ver mono">
                                <div>${escapeHtml(d.version || "--")}</div>
                                <div style="font-size:11px;color:var(--text-muted);">${escapeHtml(d.date || "")}</div>
                              </div>
                              <div class="driver-col-size mono">${d.sizeBytes > 0 ? formatBytes(d.sizeBytes) : "--"}</div>
                            </label>
                          `;
                        }).join("")}
                      </div>
                    `}
                  </div>
                `;
              }).join("")}
            </div>
          `}

          <div class="banner banner-info" style="font-size:12px;">
            <span>🛡️</span>
            <div>${isVi
              ? "An toàn hệ thống: WinCare Studio KHÔNG ép buộc (/force) khi xóa driver — Windows sẽ tự động bảo vệ các driver đang hoạt động và chỉ dọn các bản cũ/dư thừa khỏi DriverStore."
              : "System safety: WinCare Studio omits /force when removing drivers so Windows protects actively used hardware drivers and only removes unused/superseded packages."}</div>
          </div>
        </section>

        <!-- Compact OEM Official Driver Lookup -->
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🔍 ${isVi ? "Tra Cứu Driver Chính Hãng Theo Phần Cứng (OEM)" : "Official OEM Hardware Driver Lookup"}</div>
              <div class="card-desc">${escapeHtml(info.manufacturer)} • ${escapeHtml(info.model)} • ${escapeHtml(info.baseBoard)}${info.serialNumber ? ` • S/N: ${escapeHtml(info.serialNumber)}` : ""}</div>
            </div>
            <button type="button" class="btn btn-primary btn-sm" id="btnOpenOemPortal">🌐 ${isVi ? "Mở Trang Tải Driver Chính Hãng" : "Open OEM Portal"}</button>
          </div>
        </section>
      </div>
    `;

    // Re-focus search bar cleanly while typing
    const searchEl = document.getElementById("inpDrvSearch");
    if (searchEl) {
      searchEl.oninput = () => {
        filterText = searchEl.value;
        const pos = searchEl.selectionStart ?? filterText.length;
        renderDriverUi();
        const nextEl = document.getElementById("inpDrvSearch");
        if (nextEl) { nextEl.focus(); nextEl.setSelectionRange(pos, pos); }
      };
    }

    panel.querySelectorAll("[data-toggle-cat]").forEach((hdr) => {
      hdr.onclick = (e) => {
        if (e.target.matches("input[type='checkbox']")) return;
        const catId = hdr.dataset.toggleCat;
        if (collapsedCats.has(catId)) collapsedCats.delete(catId);
        else collapsedCats.add(catId);
        renderDriverUi();
      };
    });

    panel.querySelectorAll("[data-cat-chk]").forEach((chk) => {
      chk.onchange = () => {
        const g = groupsMap.get(chk.dataset.catChk);
        if (!g) return;
        for (const item of g.items) {
          if (chk.checked) selectedInf.add(item.publishedName);
          else selectedInf.delete(item.publishedName);
        }
        renderDriverUi();
      };
    });

    panel.querySelectorAll("[data-inf-chk]").forEach((chk) => {
      chk.onchange = () => {
        if (chk.checked) selectedInf.add(chk.dataset.infChk);
        else selectedInf.delete(chk.dataset.infChk);
        renderDriverUi();
      };
    });

    document.getElementById("btnDrvSelectOld").onclick = () => {
      selectedInf.clear();
      for (const d of drivers) {
        if (d.isSuperseded) selectedInf.add(d.publishedName);
      }
      renderDriverUi();
      ctx.toast(isVi
        ? `Đã chọn ${selectedInf.size} gói driver phiên bản cũ trùng lặp (${formatBytes(oldBytes)}).`
        : `Selected ${selectedInf.size} superseded driver packages (${formatBytes(oldBytes)}).`, "info");
    };

    document.getElementById("btnDrvRefresh").onclick = async () => {
      busy = true;
      renderDriverUi();
      try {
        drivers = await rpc("drivers.list");
        selectedInf.clear();
        ctx.toast(isVi ? `Đã làm mới ${drivers.length} gói driver bên thứ ba.` : `Refreshed ${drivers.length} driver packages.`, "info");
      } finally {
        busy = false;
        renderDriverUi();
      }
    };

    document.getElementById("btnDrvBackup").onclick = async () => {
      const folder = await pickOrPromptFolder("D:\\WinCare_Drivers_Backup", "Nhập thư mục lưu bản sao lưu Driver:", "Enter destination folder for driver backup:");
      if (!folder) return;
      busy = true;
      renderDriverUi();
      ctx.toast(isVi ? "Đang sao lưu toàn bộ driver (có thể mất 30–90 giây)..." : "Exporting third-party drivers...", "info");
      try {
        const res = await rpc("drivers.backup", { targetFolder: folder });
        ctx.toast(res.message, res.success ? "success" : "error");
      } finally {
        busy = false;
        renderDriverUi();
      }
    };

    document.getElementById("btnDrvRestore").onclick = async () => {
      const folder = await pickOrPromptFolder("D:\\WinCare_Drivers_Backup", "Nhập thư mục chứa bản sao lưu Driver (.inf) cần khôi phục:", "Enter driver backup folder (.inf) to restore:");
      if (!folder) return;
      busy = true;
      renderDriverUi();
      ctx.toast(isVi ? "Đang khôi phục các gói driver từ thư mục sao lưu..." : "Restoring driver packages...", "info");
      try {
        const res = await rpc("drivers.restore", { sourceFolder: folder });
        ctx.toast(res.message, res.success ? "success" : "error");
        drivers = await rpc("drivers.list");
      } finally {
        busy = false;
        renderDriverUi();
      }
    };

    document.getElementById("btnDrvDeleteSel").onclick = async () => {
      const targets = Array.from(selectedInf);
      if (targets.length === 0) return;
      const okConfirm = window.confirm(isVi
        ? `Xác nhận xóa ${targets.length} gói driver đã chọn khỏi DriverStore?\n(Các driver đang được phần cứng sử dụng sẽ được Windows tự động bảo vệ không bị xóa).`
        : `Delete ${targets.length} selected driver package(s) from DriverStore?\n(Actively used drivers remain protected by Windows).`);
      if (!okConfirm) return;
      busy = true;
      renderDriverUi();
      try {
        const res = await rpc("drivers.delete", { publishedNames: targets });
        ctx.toast(res.message, res.success ? "success" : "error");
        selectedInf.clear();
        drivers = await rpc("drivers.list");
      } finally {
        busy = false;
        renderDriverUi();
      }
    };

    document.getElementById("btnOpenOemPortal").onclick = () => openSafeExternalUrl(info.officialSupportUrl, ctx.toast);
  };

  renderDriverUi();
}

async function renderUnattendTab(panel, ctx) {
  const isVi = ctx.lang === "vi";

  panel.innerHTML = `
    <div class="grid-2">
      <section class="card">
        <div class="card-title">⚙️ ${isVi ? "Trình Tạo autounattend.xml An Toàn (Cài Windows Tự Động)" : "Safe autounattend.xml Studio"}</div>
        <div class="card-desc">${isVi ? "Mọi trường đều được thoát ký tự XML chuẩn XDocument (chống XML/command injection) và giữ nguyên bảo mật Windows Defender." : "Strictly XDocument-escaped autounattend.xml generator preserving core OS security."}</div>

        <div class="grid-2">
          <div>
            <label class="field-label">${isVi ? "Tên máy tính (NetBIOS ≤ 15 ký tự)" : "Computer Name (≤ 15 chars)"}</label>
            <input type="text" class="input mono" id="uaPcName" value="WINCARE-PC" maxlength="15" />
          </div>
          <div>
            <label class="field-label">${isVi ? "Tên tài khoản cục bộ" : "Local Admin Account"}</label>
            <input type="text" class="input" id="uaUser" value="AdminUser" maxlength="24" />
          </div>
          <div>
            <label class="field-label">${isVi ? "Ngôn ngữ hệ thống" : "Locale"}</label>
            <select class="select" id="uaLocale"><option value="en-US">en-US</option><option value="vi-VN">vi-VN</option></select>
          </div>
          <div>
            <label class="field-label">${isVi ? "Múi giờ" : "Time Zone"}</label>
            <input type="text" class="input" id="uaTz" value="SE Asia Standard Time" />
          </div>
        </div>

        <div class="list-stack">
          <label class="list-row" style="padding:8px 11px;cursor:pointer;"><span>${isVi ? "Bỏ qua kiểm tra phần cứng Windows 11 (TPM 2.0 / Secure Boot / RAM)" : "Bypass Win 11 Hardware Checks (TPM/SecureBoot/RAM)"}</span><input type="checkbox" class="chk" id="uaBypass11" checked /></label>
          <label class="list-row" style="padding:8px 11px;cursor:pointer;"><span>${isVi ? "Bỏ qua màn hình bắt đăng nhập Microsoft Account (Tạo tài khoản cục bộ)" : "Skip Online Microsoft Account Screen (Local Account)"}</span><input type="checkbox" class="chk" id="uaLocalAcc" checked /></label>
          <label class="list-row" style="padding:8px 11px;cursor:pointer;"><span>${isVi ? "Giảm Telemetry & bỏ qua câu hỏi quảng cáo khi thiết lập lần đầu" : "Minimize Telemetry & skip OOBE privacy prompts"}</span><input type="checkbox" class="chk" id="uaPrivacy" checked /></label>
          <label class="list-row" style="padding:8px 11px;cursor:pointer;"><span>${isVi ? "Bật CompactOS tiết kiệm dung lượng ổ SSD" : "Enable CompactOS for SSD space savings"}</span><input type="checkbox" class="chk" id="uaCompact" /></label>
        </div>

        <button type="button" class="btn btn-primary" id="btnGenUnattend">${isVi ? "Tạo autounattend.xml" : "Generate autounattend.xml"}</button>
      </section>

      <section class="card">
        <div class="card-header">
          <div class="card-title">autounattend.xml</div>
          <button type="button" class="btn btn-sm" id="btnCopyUnattend">📋 Copy XML</button>
        </div>
        <textarea class="textarea" id="txtUnattendXml" readonly></textarea>
      </section>
    </div>
  `;

  const build = async () => {
    const res = await rpc("itpro.unattendXml", {
      computerName: document.getElementById("uaPcName").value,
      userName: document.getElementById("uaUser").value,
      locale: document.getElementById("uaLocale").value,
      timeZone: document.getElementById("uaTz").value,
      bypassWindows11Requirements: document.getElementById("uaBypass11").checked,
      bypassNroLocalAccount: document.getElementById("uaLocalAcc").checked,
      disableTelemetryOobe: document.getElementById("uaPrivacy").checked,
      skipPrivacyQuestions: document.getElementById("uaPrivacy").checked,
      enableCompactOs: document.getElementById("uaCompact").checked
    });
    document.getElementById("txtUnattendXml").value = res.xml;
  };

  document.getElementById("btnGenUnattend").onclick = async () => { await build(); ctx.toast(isVi ? "Đã tạo autounattend.xml an toàn!" : "Generated safe autounattend.xml!", "success"); };
  document.getElementById("btnCopyUnattend").onclick = () => {
    navigator.clipboard?.writeText(document.getElementById("txtUnattendXml").value);
    ctx.toast(isVi ? "Đã sao chép autounattend.xml!" : "Copied XML!", "success");
  };

  await build();
}
