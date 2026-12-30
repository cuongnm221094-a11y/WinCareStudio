import { rpc, onHostEvent } from "./bridge.js";
import { THEMES, DICT, escapeHtml } from "./i18n.js";
import { drawSparkline } from "./charts.js";
import { renderAuthorDonateContent, bindAuthorDonateInteractions } from "./authorDonate.js";
import { renderDashboardView } from "./views/dashboardView.js";
import { renderStorageView, setStorageSubTab } from "./views/storageView.js";
import { renderVaultView, setVaultSubTab } from "./views/vaultView.js";
import { renderOptimizeView, setOptimizeSubTab } from "./views/optimizeView.js";
import { renderRescueView, setRescueSubTab, stopHardwareDiagnosticsTests } from "./views/rescueView.js";
import { renderNetworkView, setNetworkSubTab, stopNetworkPingLoop } from "./views/networkView.js";
import { renderItProView, setItProSubTab } from "./views/itproView.js";
import { renderAssistantView } from "./views/assistantView.js";

const DEFAULT_HUD = {
  enabled: false,
  position: "top-left",
  style: "afterburner",
  backgroundOpacity: 62,
  scale: 1.0,
  clickThrough: true,
  showCpu: true,
  showGpu: true,
  showRam: true,
  showFps: true,
  showFrametimeGraph: true,
  refreshIntervalMs: 500,
  customX: 16,
  customY: 16
};

const state = {
  route: "dashboard",
  lang: "vi",
  prefs: {
    theme: "obsidian-slate",
    language: "vi",
    minimizeToTray: true,
    startWithWindows: false,
    autoRamRescue: true,
    autoRamThresholdPercent: 85,
    ssdWearProtection: true,
    hud: { ...DEFAULT_HUD }
  },
  snapshot: null,
  ramHistory: [],
  cpuHistory: []
};

const COMMANDS = [
  { labelVi: "Bật / Tắt Bảng Theo Dõi HUD Overlay (CPU/GPU/RAM/FPS — Ctrl+Shift+O)", labelEn: "Toggle OSD HUD Overlay (CPU/GPU/RAM/FPS — Ctrl+Shift+O)", key: "action:toggle-hud" },
  { labelVi: "Tổng Quan & Tự Cứu RAM 24/7", labelEn: "Overview & 24/7 Smart RAM", key: "nav:dashboard" },
  { labelVi: "Tối Ưu Toàn Diện 1-Click Ngay", labelEn: "Run 1-Click Safe Optimize Now", key: "action:quick-optimize" },
  { labelVi: "Giải Phóng RAM Ngay (Native Win32)", labelEn: "Reclaim RAM Now (Native Win32)", key: "action:reclaim-ram" },
  { labelVi: "Dọn Rác Sâu 14 Nhóm (Chrome, Zalo, CapCut...)", labelEn: "14-Group Safe Deep Cleaner", key: "nav:storage:cleaner" },
  { labelVi: "Chuyển Trọn Bộ Zalo Sang Ổ D/E (NTFS Junction)", labelEn: "Migrate Zalo C: to D/E (NTFS Junction)", key: "nav:storage:zalo" },
  { labelVi: "Phân Tích Ổ Đĩa Squarified Treemap", labelEn: "Interactive Squarified Treemap", key: "nav:storage:treemap" },
  { labelVi: "Dò Tìm & Dọn Tệp Trùng Lặp (3-Stage Hash)", labelEn: "3-Stage Duplicate File Finder", key: "nav:storage:duplicates" },
  { labelVi: "Két Khóa Thư Mục Mật Khẩu AES-256-GCM", labelEn: "AES-256-GCM Private Folder Vault", key: "nav:vault:locker" },
  { labelVi: "Bản Quyền Windows Chính Hãng & BitLocker", labelEn: "Genuine Licensing & BitLocker Backup", key: "nav:vault:license" },
  { labelVi: "Tinh Chỉnh Windows & Gaming An Toàn", labelEn: "Safe Windows & Gaming Tweaks", key: "nav:optimize:tweaks" },
  { labelVi: "Quản Lý Khởi Động (Startup & Task Scheduler)", labelEn: "Startup & Task Scheduler Manager", key: "nav:optimize:startup" },
  { labelVi: "Gỡ Bỏ Phần Mềm Win32 (Tất Cả Phần Mềm Đã Cài)", labelEn: "Win32 Installed Programs Uninstaller", key: "nav:optimize:programs" },
  { labelVi: "Gỡ Bloatware UWP Theo Preset", labelEn: "Safe UWP Bloatware Remover", key: "nav:optimize:uwp" },
  { labelVi: "Cấp Cứu Đơ Taskbar, Icon Trắng & SFC/DISM", labelEn: "Office Rescue (Explorer, Icons, SFC/DISM)", key: "nav:rescue:office" },
  { labelVi: "Sửa Lỗi Máy In Mạng LAN 0x00000709 / 0x0000011b", labelEn: "Safe LAN Printer Fix (0x709 / 0x11b)", key: "nav:rescue:printer" },
  { labelVi: "Kiểm Soát Windows Update Thông Minh", labelEn: "Smart Windows Update Controller", key: "nav:rescue:update" },
  { labelVi: "Kiểm Tra Phần Cứng (RAM DIMM, Điểm Chết, Phím, Chuột, Loa/Mic)", labelEn: "Hardware Diagnostics (RAM, Dead-Pixel, Keyboard, Mouse Hz, Audio)", key: "nav:rescue:hardware" },
  { labelVi: "Đổi DNS Cloudflare/Google & Đo Ping Trực Tiếp", labelEn: "DNS Switcher & Live Ping Monitor", key: "nav:network:dns" },
  { labelVi: "Quản Lý Wi-Fi, Xem Mật Khẩu & Mã QR Chia Sẻ", labelEn: "Wi-Fi Profiles, Passwords & Offline Share QR", key: "nav:network:wifi" },
  { labelVi: "Kho Cài Nhanh WinGet (75 Ứng Dụng + Tìm Trực Tiếp)", labelEn: "WinGet App & Runtime Hub (75+ Apps)", key: "nav:itpro:apps" },
  { labelVi: "Quản Lý Driver Chuyên Nghiệp (Sao Lưu, Khôi Phục & Dọn Bản Cũ)", labelEn: "Driver Store Manager (Backup, Restore & Clean Old)", key: "nav:itpro:drivers" },
  { labelVi: "Trình Tạo Cấu Hình Office ODT (XML)", labelEn: "Microsoft Office ODT XML Builder", key: "nav:itpro:office" },
  { labelVi: "Unattend XML Studio (Cài Windows Tự Động)", labelEn: "Safe autounattend.xml Studio", key: "nav:itpro:unattend" },
  { labelVi: "Trợ Lý Chẩn Đoán Cục Bộ & 8 Giao Diện", labelEn: "Offline Diagnostic Assistant & 8 Themes", key: "nav:assistant" },
  { labelVi: "Thông Tin Tác Giả (CuongPBM) & Mã QR Donate Vietcombank", labelEn: "Author Info (CuongPBM) & VietQR Donate", key: "action:open-donate" }
];

function toast(message, type = "info") {
  const stack = document.getElementById("toastStack");
  if (!stack) return;
  const el = document.createElement("div");
  el.className = `toast ${type}`;
  el.textContent = message;
  stack.appendChild(el);
  setTimeout(() => {
    el.style.opacity = "0";
    el.style.transform = "translateY(6px)";
    el.style.transition = "all 180ms ease";
    setTimeout(() => el.remove(), 200);
  }, 3800);
}

function applyTranslations() {
  const dict = DICT[state.lang] || DICT.vi;
  document.documentElement.lang = state.lang;
  document.querySelectorAll("[data-i18n]").forEach((el) => {
    const key = el.getAttribute("data-i18n");
    if (dict[key]) el.textContent = dict[key];
  });
  const langLabel = document.getElementById("langLabel");
  if (langLabel) langLabel.textContent = state.lang.toUpperCase();

  const [title, sub] = dict.routes[state.route] || dict.routes.dashboard;
  document.getElementById("topbarTitle").textContent = title;
  document.getElementById("topbarSub").textContent = sub;
}

async function applyTheme(themeId, persist = false) {
  const found = THEMES.find((t) => t.id === themeId) || THEMES[0];
  document.documentElement.setAttribute("data-theme", found.id);
  state.prefs.theme = found.id;

  const dot = document.getElementById("currentThemeDot");
  if (dot) dot.style.background = found.accent;

  renderThemeDropdown();

  try {
    await rpc("ui.setThemeMode", { light: found.light });
  } catch { }

  if (persist) {
    await updatePrefs({ theme: found.id });
  }
}

function renderThemeDropdown() {
  const menu = document.getElementById("themeDropdown");
  if (!menu) return;
  const isVi = state.lang === "vi";
  menu.innerHTML = THEMES.map((t) => `
    <button type="button" class="dropdown-item ${state.prefs.theme === t.id ? "active" : ""}" data-theme-opt="${t.id}">
      <span class="dot-swatch" style="background:${t.accent};"></span>
      <span>${escapeHtml(isVi ? t.nameVi : t.nameEn)}</span>
    </button>
  `).join("");

  menu.querySelectorAll("[data-theme-opt]").forEach((btn) => {
    btn.onclick = async () => {
      menu.classList.remove("open");
      await applyTheme(btn.dataset.themeOpt, true);
      if (state.route === "dashboard" || state.route === "assistant") await renderCurrentRoute();
    };
  });
}

async function updatePrefs(patch) {
  state.prefs = { ...state.prefs, ...patch };
  try {
    state.prefs = await rpc("prefs.save", state.prefs);
  } catch (err) {
    console.warn("prefs.save failed:", err);
  }
}

async function refreshSnapshot(force = false) {
  try {
    const snap = await rpc("telemetry.snapshot", { force });
    state.snapshot = snap;
    state.ramHistory.push(snap.ramPercent);
    state.cpuHistory.push(snap.cpuUsagePercent);
    if (state.ramHistory.length > 24) state.ramHistory.shift();
    if (state.cpuHistory.length > 24) state.cpuHistory.shift();

    // Update sidebar & live dashboard widgets without re-rendering full DOM
    const ramText = document.getElementById("sidebarRamText");
    const ramDot = document.getElementById("sidebarRamDot");
    const hostBadge = document.getElementById("sidebarHostBadge");
    if (ramText) ramText.textContent = `${snap.ramPercent}%`;
    if (ramDot) ramDot.className = `status-dot ${snap.ramPercent >= 85 ? "danger" : snap.ramPercent >= 70 ? "warn" : ""}`;
    if (hostBadge) hostBadge.textContent = snap.isWindowsHost ? "Win Native" : "Live Preview";

    if (state.route === "dashboard") {
      const pctEl = document.getElementById("dashRamPct");
      const usedEl = document.getElementById("dashRamUsed");
      const barEl = document.getElementById("dashRamBar");
      const cpuEl = document.getElementById("dashCpuPct");
      if (pctEl) pctEl.textContent = `${snap.ramPercent}%`;
      if (usedEl) usedEl.textContent = `${snap.ramUsedGb} / ${snap.ramTotalGb} GB`;
      if (barEl) barEl.style.width = `${Math.min(100, snap.ramPercent)}%`;
      if (cpuEl) cpuEl.textContent = `CPU ${snap.cpuUsagePercent}%`;
      drawSparkline(document.getElementById("ramSparkCanvas"), state.ramHistory, "--accent", 100);
      drawSparkline(document.getElementById("cpuSparkCanvas"), state.cpuHistory, "--success", 100);
    }
  } catch (err) {
    console.warn("Telemetry refresh failed:", err);
  }
}

async function runGlobalOptimize() {
  const btn = document.getElementById("btnGlobalOptimize");
  if (btn) btn.disabled = true;
  try {
    const res = await rpc("dashboard.quickOptimize");
    toast(res.message, res.success ? "success" : "error");
    await refreshSnapshot(true);
    if (state.route === "dashboard") await renderCurrentRoute();
  } catch (err) {
    toast(err.message, "error");
  } finally {
    if (btn) btn.disabled = false;
  }
}

function syncHudTopbarButton() {
  const btn = document.getElementById("btnToggleHud");
  const label = document.getElementById("hudTopbarLabel");
  const enabled = !!(state.prefs.hud && state.prefs.hud.enabled);
  if (btn) {
    btn.classList.toggle("btn-success", enabled);
  }
  if (label) {
    label.textContent = enabled
      ? (state.lang === "vi" ? "HUD: BẬT" : "HUD: ON")
      : (state.lang === "vi" ? "HUD OSD" : "HUD OSD");
  }
}

async function saveHudSettings(patch) {
  const next = { ...DEFAULT_HUD, ...(state.prefs.hud || {}), ...patch };
  try {
    const saved = await rpc("hud.saveSettings", next);
    state.prefs.hud = { ...DEFAULT_HUD, ...(saved || next) };
  } catch (err) {
    state.prefs.hud = next;
    console.warn("hud.saveSettings failed:", err);
  }
  syncHudTopbarButton();
  return state.prefs.hud;
}

async function toggleHud() {
  try {
    const updated = await rpc("hud.toggle");
    state.prefs.hud = { ...DEFAULT_HUD, ...(updated || {}) };
    syncHudTopbarButton();
    const isVi = state.lang === "vi";
    toast(
      state.prefs.hud.enabled
        ? (isVi ? "Đã bật Bảng Theo Dõi HUD ở góc màn hình (phím tắt toàn cục: Ctrl+Shift+O)." : "OSD HUD Overlay enabled (global hotkey: Ctrl+Shift+O).")
        : (isVi ? "Đã tắt Bảng Theo Dõi HUD." : "OSD HUD Overlay disabled."),
      "info"
    );
    if (state.route === "dashboard") await renderCurrentRoute();
  } catch (err) {
    toast(err.message || String(err), "error");
  }
}

function handleQuickAction(actionId) {
  if (actionId === "action:toggle-hud") {
    toggleHud();
    return;
  }
  if (actionId === "action:open-donate") {
    openDonateModal();
    return;
  }
  if (actionId === "action:quick-optimize") {
    runGlobalOptimize();
    return;
  }
  if (actionId === "action:reclaim-ram") {
    rpc("telemetry.reclaimRam", { isAuto: false }).then((r) => {
      toast(r.message, r.success ? "success" : "error");
      refreshSnapshot(true);
    });
    return;
  }
  if (actionId.startsWith("nav:")) {
    const [, route, sub] = actionId.split(":");
    if (route === "storage" && sub) setStorageSubTab(sub);
    if (route === "vault" && sub) setVaultSubTab(sub);
    if (route === "optimize" && sub) setOptimizeSubTab(sub);
    if (route === "rescue" && sub) setRescueSubTab(sub);
    if (route === "network" && sub) setNetworkSubTab(sub);
    if (route === "itpro" && sub) setItProSubTab(sub);
    navigate(route);
  }
}

function getContext() {
  return {
    lang: state.lang,
    prefs: state.prefs,
    hud: { ...DEFAULT_HUD, ...(state.prefs.hud || {}) },
    snapshot: state.snapshot,
    ramHistory: state.ramHistory,
    cpuHistory: state.cpuHistory,
    toast,
    applyTheme,
    updatePrefs,
    saveHudSettings,
    toggleHud,
    openDonateModal,
    refreshSnapshot,
    runGlobalOptimize,
    handleQuickAction,
    rerender: renderCurrentRoute
  };
}

function openDonateModal() {
  const modal = document.getElementById("donateModal");
  const body = document.getElementById("donateModalBody");
  if (!modal || !body) return;
  const isVi = state.lang === "vi";
  body.innerHTML = renderAuthorDonateContent(isVi);
  bindAuthorDonateInteractions(body, { isVi, toast });
  modal.classList.add("open");
}

async function navigate(route) {
  if (state.route === "network" && route !== "network") stopNetworkPingLoop();
  if (state.route === "rescue" && route !== "rescue") stopHardwareDiagnosticsTests();
  state.route = route;

  document.querySelectorAll(".nav-btn").forEach((btn) => {
    btn.classList.toggle("active", btn.dataset.route === route);
  });

  applyTranslations();
  await renderCurrentRoute();
}

async function renderCurrentRoute() {
  const viewport = document.getElementById("viewport");
  const ctx = getContext();

  try {
    switch (state.route) {
      case "dashboard": await renderDashboardView(viewport, ctx); break;
      case "storage":   await renderStorageView(viewport, ctx); break;
      case "vault":     await renderVaultView(viewport, ctx); break;
      case "optimize":  await renderOptimizeView(viewport, ctx); break;
      case "rescue":    await renderRescueView(viewport, ctx); break;
      case "network":   await renderNetworkView(viewport, ctx); break;
      case "itpro":     await renderItProView(viewport, ctx); break;
      case "assistant": await renderAssistantView(viewport, ctx); break;
    }
  } catch (err) {
    viewport.innerHTML = `<div class="view-container"><div class="banner banner-danger">⚠️ ${escapeHtml(err.message)}</div></div>`;
  }
}

async function openAuditDrawer() {
  const drawer = document.getElementById("auditDrawer");
  const listEl = document.getElementById("auditList");
  drawer.classList.add("open");
  const entries = await rpc("audit.recent", { limit: 60 });
  if (!entries.length) {
    listEl.innerHTML = `<div class="card-desc">Chưa có bản ghi nào.</div>`;
    return;
  }
  listEl.innerHTML = entries.map((e) => `
    <div class="list-row" style="flex-direction:column;align-items:stretch;gap:4px;">
      <div style="display:flex;justify-content:space-between;align-items:center;">
        <span class="badge ${e.success ? "badge-success" : "badge-danger"}">${escapeHtml(e.category)} • ${escapeHtml(e.action)}</span>
        <span class="mono" style="font-size:11px;color:var(--text-muted);">${new Date(e.timestamp).toLocaleTimeString()}</span>
      </div>
      <div class="row-sub">${escapeHtml(e.details)}</div>
    </div>
  `).join("");
}

function setupCommandPalette() {
  const modal = document.getElementById("commandModal");
  const input = document.getElementById("cmdSearchInput");
  const results = document.getElementById("cmdResults");

  const renderList = (query = "") => {
    const q = query.trim().toLowerCase();
    const isVi = state.lang === "vi";
    const matched = COMMANDS.filter((c) =>
      c.labelVi.toLowerCase().includes(q) || c.labelEn.toLowerCase().includes(q) || c.key.includes(q)
    );
    results.innerHTML = matched.map((c) => `
      <button type="button" class="cmd-item" data-cmd-key="${c.key}">
        <span>${escapeHtml(isVi ? c.labelVi : c.labelEn)}</span>
        <span class="kbd">↵</span>
      </button>
    `).join("");

    results.querySelectorAll("[data-cmd-key]").forEach((btn) => {
      btn.onclick = () => {
        modal.classList.remove("open");
        handleQuickAction(btn.dataset.cmdKey);
      };
    });
  };

  const open = () => {
    modal.classList.add("open");
    input.value = "";
    renderList("");
    setTimeout(() => input.focus(), 20);
  };

  document.getElementById("btnOpenCommandPalette").onclick = open;
  input.oninput = () => renderList(input.value);
  modal.onclick = (e) => { if (e.target === modal) modal.classList.remove("open"); };

  window.addEventListener("keydown", (e) => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
      e.preventDefault();
      if (modal.classList.contains("open")) modal.classList.remove("open");
      else open();
    } else if (e.key === "Escape") {
      modal.classList.remove("open");
      document.getElementById("donateModal")?.classList.remove("open");
      document.getElementById("auditDrawer").classList.remove("open");
      document.getElementById("themeDropdown").classList.remove("open");
    }
  });
}

async function boot() {
  // Load saved preferences & warm telemetry
  try {
    const saved = await rpc("prefs.get");
    if (saved) {
      state.prefs = { ...state.prefs, ...saved, hud: { ...DEFAULT_HUD, ...(saved.hud || {}) } };
    }
    state.lang = state.prefs.language || "vi";
  } catch { }

  await applyTheme(state.prefs.theme, false);
  applyTranslations();
  syncHudTopbarButton();

  // Sync HUD state if user toggles via global hotkey Ctrl+Shift+O or System Tray
  onHostEvent("hud.changed", (msg) => {
    if (msg && msg.hud) {
      state.prefs.hud = { ...DEFAULT_HUD, ...msg.hud };
      syncHudTopbarButton();
      if (state.route === "dashboard") renderCurrentRoute();
    }
  });

  // Bind navigation
  document.querySelectorAll(".nav-btn").forEach((btn) => {
    btn.onclick = () => navigate(btn.dataset.route);
  });

  // Topbar controls
  const btnHud = document.getElementById("btnToggleHud");
  if (btnHud) btnHud.onclick = toggleHud;

  document.getElementById("btnGlobalOptimize").onclick = runGlobalOptimize;
  document.getElementById("btnSidebarRestorePoint").onclick = async () => {
    const res = await rpc("rescue.restorePoint");
    toast(res.message, res.success ? "success" : "error");
  };

  const btnDonate = document.getElementById("btnOpenDonateModal");
  if (btnDonate) btnDonate.onclick = openDonateModal;
  const btnCloseDonate = document.getElementById("btnCloseDonate");
  if (btnCloseDonate) btnCloseDonate.onclick = () => document.getElementById("donateModal")?.classList.remove("open");
  const donateModal = document.getElementById("donateModal");
  if (donateModal) {
    donateModal.onclick = (e) => {
      if (e.target.id === "donateModal") donateModal.classList.remove("open");
    };
  }

  document.getElementById("btnLangToggle").onclick = async () => {
    state.lang = state.lang === "vi" ? "en" : "vi";
    await updatePrefs({ language: state.lang });
    renderThemeDropdown();
    applyTranslations();
    syncHudTopbarButton();
    if (document.getElementById("donateModal")?.classList.contains("open")) {
      openDonateModal();
    }
    await renderCurrentRoute();
  };

  const themeBtn = document.getElementById("btnThemeMenu");
  const themeDrop = document.getElementById("themeDropdown");
  themeBtn.onclick = (e) => {
    e.stopPropagation();
    themeDrop.classList.toggle("open");
  };
  document.addEventListener("click", () => themeDrop.classList.remove("open"));

  document.getElementById("btnAuditLog").onclick = openAuditDrawer;
  document.getElementById("btnCloseAudit").onclick = () => document.getElementById("auditDrawer").classList.remove("open");
  document.getElementById("auditDrawer").onclick = (e) => {
    if (e.target.id === "auditDrawer") e.target.classList.remove("open");
  };

  setupCommandPalette();

  // Seed initial sparkline history + live poll every 3s
  await refreshSnapshot(true);
  if (state.snapshot) {
    for (let i = 0; i < 6; i++) {
      state.ramHistory.unshift(Math.max(5, state.snapshot.ramPercent + (Math.random() - 0.5) * 1.4));
      state.cpuHistory.unshift(Math.max(2, state.snapshot.cpuUsagePercent + (Math.random() - 0.5) * 3.5));
    }
  }

  await renderCurrentRoute();
  setInterval(() => refreshSnapshot(false), 3000);
}

boot();
