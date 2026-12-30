import { rpc } from "../bridge.js";
import { escapeHtml } from "../i18n.js";

let activeSubTab = "office";
let hwCleanupFns = [];

export function stopHardwareDiagnosticsTests() {
  for (const fn of hwCleanupFns) {
    try { fn(); } catch { }
  }
  hwCleanupFns = [];
}

export function setRescueSubTab(tab) {
  if (["office", "printer", "update", "hardware"].includes(tab)) activeSubTab = tab;
}

export async function renderRescueView(container, ctx) {
  stopHardwareDiagnosticsTests();
  const isVi = ctx.lang === "vi";
  const state = await rpc("rescue.state");

  container.innerHTML = `
    <div class="view-container">
      <div class="subtabs">
        <button type="button" class="subtab-btn ${activeSubTab === "office" ? "active" : ""}" data-sub="office">
          ⚡ ${isVi ? "Sơ Cứu Văn Phòng 1-Click" : "1-Click Office Rescue"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "printer" ? "active" : ""}" data-sub="printer">
          🖨️ ${isVi ? "Sửa Lỗi Máy In LAN An Toàn" : "Safe LAN Printer Rescue"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "update" ? "active" : ""}" data-sub="update">
          🔄 ${isVi ? "Kiểm Soát Windows Update" : "Windows Update Controller"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "hardware" ? "active" : ""}" data-sub="hardware">
          🔬 ${isVi ? "Kiểm Tra Phần Cứng" : "Hardware Diagnostics"}
        </button>
      </div>
      <div id="rescueSubPanel"></div>
    </div>
  `;

  container.querySelectorAll("[data-sub]").forEach((b) => {
    b.onclick = () => { activeSubTab = b.getAttribute("data-sub"); renderRescueView(container, ctx); };
  });

  const panel = document.getElementById("rescueSubPanel");
  if (activeSubTab === "office") renderOfficeRescueTab(panel, ctx);
  else if (activeSubTab === "printer") renderPrinterTab(panel, ctx, state);
  else if (activeSubTab === "hardware") await renderHardwareDiagnosticsTab(panel, ctx);
  else renderUpdateControlTab(panel, ctx, state);
}

function renderOfficeRescueTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const cards = [
    {
      id: "explorer",
      icon: "🖥️",
      title: isVi ? "Cứu Đơ Taskbar & File Explorer" : "Rescue Frozen Taskbar & Explorer",
      desc: isVi ? "Khởi động lại tiến trình explorer.exe sạch sẽ khi thanh Taskbar bị liệt, không bấm được Start Menu hoặc màn hình bị treo." : "Cleanly restarts explorer.exe when Taskbar or Start Menu freezes.",
      btn: isVi ? "Khởi Động Lại Explorer" : "Restart Explorer",
      rpcMethod: "rescue.restartExplorer"
    },
    {
      id: "icons",
      icon: "🖼️",
      title: isVi ? "Sửa Lỗi Trắng Icon & Mất Ảnh Thu Nhỏ" : "Rebuild Blank Icons & Thumbnails",
      desc: isVi ? "Xóa sạch tệp bộ đệm iconcache*.db & thumbcache*.db bị hỏng và tự động tái tạo biểu tượng chuẩn." : "Deletes corrupted iconcache & thumbcache databases and refreshes Explorer.",
      btn: isVi ? "Tái Tạo Cache Icon" : "Rebuild Icon Cache",
      rpcMethod: "rescue.rebuildIcons"
    },
    {
      id: "sfcdism",
      icon: "🩺",
      title: isVi ? "Tự Phục Hồi Tệp Lõi Windows (SFC + DISM)" : "System Integrity Repair (SFC + DISM)",
      desc: isVi ? "Quét và tự sửa tệp hệ điều hành bị lỗi bằng công cụ chính hãng DISM RestoreHealth & SFC /scannow." : "Verifies and repairs corrupted Windows image and system files via DISM & SFC.",
      btn: isVi ? "Chạy DISM + SFC" : "Run DISM + SFC",
      rpcMethod: "rescue.sfcDism"
    },
    {
      id: "restore",
      icon: "🛡️",
      title: isVi ? "Tạo Điểm Khôi Phục Hệ Thống (Restore Point)" : "Create System Restore Checkpoint",
      desc: isVi ? "Chụp lại mốc an toàn Registry & Driver trước khi cài đặt phần mềm mới hoặc tinh chỉnh chuyên sâu." : "Captures a Windows System Restore snapshot before making system changes.",
      btn: isVi ? "Tạo Mốc An Toàn" : "Create Restore Point",
      rpcMethod: "rescue.restorePoint"
    }
  ];

  panel.innerHTML = `
    <div class="grid-2">
      ${cards.map((c) => `
        <section class="card">
          <div class="card-title">${c.icon} ${c.title}</div>
          <p class="card-desc" style="flex:1;">${c.desc}</p>
          <div>
            <button type="button" class="btn btn-primary" data-rescue-rpc="${c.rpcMethod}">${c.btn}</button>
          </div>
        </section>
      `).join("")}
    </div>
  `;

  panel.querySelectorAll("[data-rescue-rpc]").forEach((btn) => {
    btn.onclick = async () => {
      btn.disabled = true;
      try {
        const res = await rpc(btn.dataset.rescueRpc);
        ctx.toast(res.message, res.success ? "success" : "error");
      } finally {
        btn.disabled = false;
      }
    };
  });
}

function renderPrinterTab(panel, ctx, state) {
  const isVi = ctx.lang === "vi";
  panel.innerHTML = `
    <div class="card">
      <div class="banner banner-success">
        <span>🛡️</span>
        <div>
          <strong>${isVi ? "Thiết kế An Toàn Tuyệt Đối (Đã Vá Lỗ Hổng Bảo Mật Cũ):" : "Security-Hardened Printer Fixes:"}</strong>
          ${isVi
            ? "WinCare Studio KHÔNG thay thế tệp hệ thống System32 (spoolsv.exe / win32spl.dll — nguyên nhân mở lại lỗ hổng PrintNightmare) và KHÔNG bật AllowPlainTextPassword hay hạ cấp NTLMv1."
            : "WinCare Studio NEVER replaces signed System32 spooler binaries (preventing PrintNightmare regressions) and NEVER enables AllowPlainTextPassword or NTLMv1 downgrade."}
        </div>
      </div>

      <div class="list-stack">
        <div class="list-row">
          <div class="row-main">
            <div class="row-title">
              <span>🖨️ ${isVi ? "Sửa Lỗi Máy In Mạng LAN 0x00000709 (Chuẩn Chính Sách Microsoft)" : "Fix LAN Printer Error 0x00000709 (Official Microsoft RPC Policy)"}</span>
              <span class="badge ${state.printer709PolicyActive ? "badge-success" : "badge-accent"}">${state.printer709PolicyActive ? (isVi ? "Đang bật" : "Active") : (isVi ? "Mặc định" : "Default")}</span>
            </div>
            <div class="row-sub">${isVi ? "Bật RpcUseNamedPipeProtocol = 1 & RpcOverNamedPipes = 1 theo tài liệu Windows 11 22H2+ của Microsoft và dọn hàng đợi in." : "Applies Microsoft's documented Named Pipe RPC registry policy for Windows 11 22H2+ and restarts Print Spooler."}</div>
          </div>
          <div style="display:flex;gap:8px;">
            <button type="button" class="btn btn-primary btn-sm" id="btnFix709">${isVi ? "Áp Dụng 0x709" : "Apply Fix"}</button>
            ${state.printer709PolicyActive ? `<button type="button" class="btn btn-sm" id="btnRollback709">${isVi ? "Hoàn tác" : "Rollback"}</button>` : ""}
          </div>
        </div>

        <div class="list-row">
          <div class="row-main">
            <div class="row-title">
              <span>⚠️ ${isVi ? "Tương Thích Lỗi Máy In 0x0000011b (LAN Văn Phòng Cũ)" : "Legacy LAN Printer 0x0000011b Compatibility"}</span>
              <span class="badge ${state.printer11bCompatActive ? "badge-warning" : "badge-success"}">${state.printer11bCompatActive ? (isVi ? "Đang bật tương thích" : "Compat Mode") : (isVi ? "Bảo mật chuẩn" : "Secure Default")}</span>
            </div>
            <div class="row-sub">${isVi ? "Đặt RpcAuthnLevelPrivacyEnabled = 0 chỉ dùng trong mạng LAN nội bộ đáng tin cậy. Có nút Hoàn tác 1-Click khi máy chủ in đã cập nhật." : "Sets RpcAuthnLevelPrivacyEnabled=0 for unpatched legacy print hosts on trusted LANs. Includes 1-click Rollback."}</div>
          </div>
          <button type="button" class="btn ${state.printer11bCompatActive ? "btn-success" : "btn-sm"}" id="btnToggle11b">
            ${state.printer11bCompatActive ? (isVi ? "Hoàn Tác Bảo Mật" : "Restore Secure") : (isVi ? "Bật Tương Thích" : "Enable Compat")}
          </button>
        </div>

        <div class="list-row">
          <div class="row-main">
            <div class="row-title">🧹 ${isVi ? "Xóa Kẹt Lệnh In & Khởi Động Lại Print Spooler" : "Flush Stuck Print Queue & Restart Spooler"}</div>
            <div class="row-sub">${isVi ? "Dừng dịch vụ Spooler, xóa toàn bộ lệnh in bị treo trong System32\\spool\\PRINTERS và chạy lại Spooler." : "Stops Print Spooler, clears jammed spool jobs, and cleanly restarts the service."}</div>
          </div>
          <button type="button" class="btn btn-sm" id="btnClearQueue">${isVi ? "Dọn Hàng Đợi" : "Flush Queue"}</button>
        </div>
      </div>
    </div>
  `;

  document.getElementById("btnFix709").onclick = async () => {
    const res = await rpc("rescue.printer709", { rollback: false });
    ctx.toast(res.message, res.success ? "success" : "error");
    renderRescueView(panel.closest(".viewport"), ctx);
  };
  const rb709 = document.getElementById("btnRollback709");
  if (rb709) {
    rb709.onclick = async () => {
      const res = await rpc("rescue.printer709", { rollback: true });
      ctx.toast(res.message, res.success ? "success" : "error");
      renderRescueView(panel.closest(".viewport"), ctx);
    };
  }
  document.getElementById("btnToggle11b").onclick = async () => {
    const res = await rpc("rescue.printer11b", { enableCompat: !state.printer11bCompatActive });
    ctx.toast(res.message, res.success ? "success" : "error");
    renderRescueView(panel.closest(".viewport"), ctx);
  };
  document.getElementById("btnClearQueue").onclick = async () => {
    const res = await rpc("rescue.clearPrintQueue");
    ctx.toast(res.message, res.success ? "success" : "error");
  };
}

function renderUpdateControlTab(panel, ctx, state) {
  const isVi = ctx.lang === "vi";
  const modes = [
    {
      id: "smart-block",
      title: isVi ? "Chế Độ Thông Minh — Chặn Tự Tải & Tự Khởi Động Lại (Khuyên dùng)" : "Smart Mode — Notify Before Download & No Auto-Reboot (Recommended)",
      desc: isVi ? "Ngăn Windows tự cập nhật gây đơ máy giữa giờ làm, NHƯNG vẫn tải được Microsoft Store và cập nhật định nghĩa Windows Defender." : "Stops unexpected updates & reboots during work while keeping Microsoft Store and Defender signatures working."
    },
    {
      id: "pause-35d",
      title: isVi ? "Tạm Hoãn Windows Update 35 Ngày (Chuẩn Microsoft)" : "Pause Windows Updates for 35 Days (Native Policy)",
      desc: isVi ? "Đặt mốc tạm hoãn chính thức trong Windows Update UX Settings trong 35 ngày mà không khóa chết dịch vụ wuauserv." : "Uses Windows' built-in 35-day pause policy cleanly without breaking service dependencies."
    },
    {
      id: "default",
      title: isVi ? "Khôi Phục Mặc Định Windows Update" : "Restore Default Windows Update",
      desc: isVi ? "Gỡ các chính sách tạm dừng để Windows nhận đầy đủ bản vá bảo mật định kỳ." : "Removes pause policies so Windows automatically installs security patches."
    }
  ];

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">🔄 ${isVi ? "Quản Lý Tự Động Cập Nhật Windows Update" : "Windows Update Policy Controller"}</div>
          <div class="card-desc">${isVi ? "Kiểm soát lịch cập nhật chủ động mà vẫn giữ Microsoft Store & bảo mật hoạt động bình thường" : "Stay in control of updates without breaking Microsoft Store or Windows Security"}</div>
        </div>
        <span class="badge badge-accent mono">${state.windowsUpdateMode}</span>
      </div>

      <div class="list-stack">
        ${modes.map((m) => `
          <div class="option-card ${state.windowsUpdateMode === m.id ? "selected" : ""}" data-wu-mode="${m.id}">
            <div>
              <div style="font-weight:700;font-size:13.5px;">${m.title}</div>
              <div style="font-size:12.5px;color:var(--text-secondary);margin-top:2px;">${m.desc}</div>
            </div>
            <span class="badge ${state.windowsUpdateMode === m.id ? "badge-accent" : ""}">${state.windowsUpdateMode === m.id ? (isVi ? "Đang áp dụng" : "Active") : (isVi ? "Chọn" : "Apply")}</span>
          </div>
        `).join("")}
      </div>
    </div>
  `;

  panel.querySelectorAll("[data-wu-mode]").forEach((card) => {
    card.onclick = async () => {
      const mode = card.dataset.wuMode;
      const res = await rpc("rescue.windowsUpdate", { mode });
      ctx.toast(res.message, res.success ? "success" : "error");
      renderRescueView(panel.closest(".viewport"), ctx);
    };
  });
}

const PIXEL_SLIDES = [
  { id: "red",      nameVi: "Đỏ (Red)",          nameEn: "Red",          bg: "#FF0000", darkText: false },
  { id: "green",    nameVi: "Xanh lá (Green)",   nameEn: "Green",        bg: "#00FF00", darkText: true  },
  { id: "blue",     nameVi: "Xanh dương (Blue)", nameEn: "Blue",         bg: "#0000FF", darkText: false },
  { id: "white",    nameVi: "Trắng (White)",     nameEn: "White",        bg: "#FFFFFF", darkText: true  },
  { id: "black",    nameVi: "Đen (Black)",       nameEn: "Black",        bg: "#000000", darkText: false },
  { id: "gray",     nameVi: "Xám 50% (Gray)",    nameEn: "50% Gray",     bg: "#808080", darkText: false },
  { id: "cyan",     nameVi: "Cyan",              nameEn: "Cyan",         bg: "#00FFFF", darkText: true  },
  { id: "magenta",  nameVi: "Magenta",           nameEn: "Magenta",      bg: "#FF00FF", darkText: false },
  { id: "yellow",   nameVi: "Vàng (Yellow)",     nameEn: "Yellow",       bg: "#FFFF00", darkText: true  },
  { id: "gradient", nameVi: "Dải xám (Banding)", nameEn: "Grayscale",    bg: "linear-gradient(90deg, #000000 0%, #FFFFFF 100%)", darkText: false }
];

const ANSI_KEYBOARD_ROWS = [
  [
    ["Escape", "Esc"], ["F1", "F1"], ["F2", "F2"], ["F3", "F3"], ["F4", "F4"],
    ["F5", "F5"], ["F6", "F6"], ["F7", "F7"], ["F8", "F8"],
    ["F9", "F9"], ["F10", "F10"], ["F11", "F11"], ["F12", "F12"], ["Delete", "Del"]
  ],
  [
    ["Backquote", "`"], ["Digit1", "1"], ["Digit2", "2"], ["Digit3", "3"], ["Digit4", "4"],
    ["Digit5", "5"], ["Digit6", "6"], ["Digit7", "7"], ["Digit8", "8"], ["Digit9", "9"],
    ["Digit0", "0"], ["Minus", "-"], ["Equal", "="], ["Backspace", "Bksp", "w2"]
  ],
  [
    ["Tab", "Tab", "w15"], ["KeyQ", "Q"], ["KeyW", "W"], ["KeyE", "E"], ["KeyR", "R"],
    ["KeyT", "T"], ["KeyY", "Y"], ["KeyU", "U"], ["KeyI", "I"], ["KeyO", "O"],
    ["KeyP", "P"], ["BracketLeft", "["], ["BracketRight", "]"], ["Backslash", "\\", "w15"]
  ],
  [
    ["CapsLock", "Caps", "w175"], ["KeyA", "A"], ["KeyS", "S"], ["KeyD", "D"], ["KeyF", "F"],
    ["KeyG", "G"], ["KeyH", "H"], ["KeyJ", "J"], ["KeyK", "K"], ["KeyL", "L"],
    ["Semicolon", ";"], ["Quote", "'"], ["Enter", "Enter", "w225"]
  ],
  [
    ["ShiftLeft", "Shift", "w225"], ["KeyZ", "Z"], ["KeyX", "X"], ["KeyC", "C"], ["KeyV", "V"],
    ["KeyB", "B"], ["KeyN", "N"], ["KeyM", "M"], ["Comma", ","], ["Period", "."],
    ["Slash", "/"], ["ShiftRight", "Shift", "w175"], ["ArrowUp", "↑"]
  ],
  [
    ["ControlLeft", "Ctrl", "w125"], ["MetaLeft", "Win", "w125"], ["AltLeft", "Alt", "w125"],
    ["Space", "Space", "w-space"],
    ["AltRight", "Alt", "w125"], ["ControlRight", "Ctrl", "w125"],
    ["ArrowLeft", "←"], ["ArrowDown", "↓"], ["ArrowRight", "→"]
  ]
];

async function renderHardwareDiagnosticsTab(panel, ctx) {
  stopHardwareDiagnosticsTests();
  const isVi = ctx.lang === "vi";
  panel.innerHTML = `<section class="card"><div class="card-desc">${isVi ? "Đang đọc thông số RAM DIMM, BIOS & phần cứng hệ thống..." : "Reading RAM DIMM slots, BIOS & platform telemetry..."}</div></section>`;

  const report = await rpc("hardware.diagnostics");
  const ramSlots = report.ramSlots || [];
  const disks = report.disks || [];
  const totalBoardKeys = ANSI_KEYBOARD_ROWS.reduce((acc, row) => acc + row.length, 0);

  panel.innerHTML = `
    <div style="display:flex;flex-direction:column;gap:16px;">
      <!-- 1. Platform Specs & RAM DIMM Slots -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🧠 ${isVi ? "Thông Số Phần Cứng, BIOS & Khe Cắm RAM (DIMM)" : "Platform Hardware, BIOS & RAM DIMM Slots"}</div>
            <div class="card-desc">${isVi ? "Kiểm tra nhanh cấu hình CPU, Mainboard, GPU, từng thanh RAM (DDR/Bus/Hãng) và ổ cứng" : "Inspect CPU, Motherboard, BIOS, GPU, physical RAM DIMM modules & disk health"}</div>
          </div>
          <span class="badge badge-accent mono">${report.totalRamGb} GB RAM • ${ramSlots.length} ${isVi ? "thanh" : "DIMMs"}</span>
        </div>

        <div class="grid-2">
          <div class="kv-grid">
            <div class="kv-k">CPU</div>
            <div class="kv-v">${escapeHtml(report.cpuName)} <span class="badge mono">${report.cpuCores} ${isVi ? "luồng/nhân" : "cores"}</span></div>
            <div class="kv-k">Mainboard</div>
            <div class="kv-v">${escapeHtml(report.motherboard)}</div>
            <div class="kv-k">BIOS</div>
            <div class="kv-v mono">${escapeHtml(report.biosVersion || "--")}</div>
            <div class="kv-k">GPU</div>
            <div class="kv-v">${escapeHtml(report.gpuName)}</div>
          </div>

          <div class="list-stack">
            ${ramSlots.length === 0 ? `
              <div class="banner banner-info"><span>ℹ️</span><div>${isVi ? "Không đọc được chi tiết từng khe RAM (có thể máy ảo hoặc cần quyền Admin)." : "No physical RAM DIMM entries reported."}</div></div>
            ` : ramSlots.map((slot) => `
              <div class="list-row" style="padding:9px 12px;">
                <div class="row-main">
                  <div class="row-title">
                    <span class="mono">${escapeHtml(slot.deviceLocator || slot.bankLabel)}</span>
                    <span class="badge badge-accent mono">${escapeHtml(slot.memoryType || "DDR")}</span>
                    <span class="badge badge-success mono">${slot.capacityGb} GB</span>
                    ${slot.speedMhz > 0 ? `<span class="badge mono">${slot.speedMhz} MHz</span>` : ""}
                  </div>
                  <div class="row-sub mono" style="font-size:11.5px;">${escapeHtml(slot.manufacturer || "Unknown")}${slot.partNumber ? ` • ${escapeHtml(slot.partNumber)}` : ""}</div>
                </div>
              </div>
            `).join("")}
          </div>
        </div>

        ${disks.length > 0 ? `
          <div style="margin-top:4px;display:flex;gap:8px;flex-wrap:wrap;">
            ${disks.map((d) => `
              <span class="badge mono" title="${escapeHtml(d.model)}">
                💾 ${escapeHtml(d.driveLetter)} ${escapeHtml(d.mediaType)} • ${d.freeGb}/${d.totalGb} GB ${isVi ? "trống" : "free"} • ${isVi ? "Sức khỏe" : "Health"} ${d.healthPercent}%${d.tempC > 0 ? ` • ${d.tempC}°C` : ""}
              </span>
            `).join("")}
          </div>
        ` : ""}
      </section>

      <!-- 2. Dead-Pixel / Screen Uniformity Test -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🖥️ ${isVi ? "Kiểm Tra Điểm Chết & Hở Sáng Màn Hình (Dead-Pixel Test)" : "Screen Dead-Pixel & Uniformity Test"}</div>
            <div class="card-desc">${isVi ? "Chọn nhanh một màu hoặc bấm Toàn Màn Hình — click chuột / Space / mũi tên để đổi màu, bấm Esc để thoát" : "Pick any color or start Fullscreen — Click / Space / Arrows to cycle colors, Esc to exit"}</div>
          </div>
          <button type="button" class="btn btn-primary btn-sm" id="btnStartPixelTest">🖥️ ${isVi ? "Bắt Đầu Toàn Màn Hình" : "Start Fullscreen Test"}</button>
        </div>

        <div class="pixel-swatches">
          ${PIXEL_SLIDES.map((s, idx) => `
            <button type="button" class="pixel-swatch-btn" data-pixel-idx="${idx}" title="${escapeHtml(isVi ? s.nameVi : s.nameEn)}">
              <span class="pixel-swatch-chip" style="background:${s.bg};"></span>
              <span>${escapeHtml(isVi ? s.nameVi : s.nameEn)}</span>
            </button>
          `).join("")}
        </div>
      </section>

      <!-- 3. Interactive Keyboard Tester -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">⌨️ ${isVi ? "Kiểm Tra Bàn Phím Trực Quan (Keyboard Tester)" : "Interactive Keyboard Tester"}</div>
            <div class="card-desc">${isVi ? "Bấm bất kỳ phím nào để kiểm tra liệt phím / dính phím. Phím đang giữ sáng xanh dương, phím đã test chuyển xanh lá." : "Press keys to verify switches & ghosting. Held keys glow accent, verified keys turn green."}</div>
          </div>
          <div style="display:flex;gap:8px;flex-wrap:wrap;align-items:center;">
            <span class="badge mono" id="kbdLastKey">${isVi ? "Phím cuối: --" : "Last key: --"}</span>
            <span class="badge badge-success mono" id="kbdCounter">0 / ${totalBoardKeys}</span>
            <button type="button" class="btn btn-sm" id="btnKbdLock">🔓 ${isVi ? "Khóa phím chức năng" : "Capture F-Keys/Tab"}</button>
            <button type="button" class="btn btn-sm" id="btnKbdReset">↺ ${isVi ? "Đặt lại" : "Reset"}</button>
          </div>
        </div>

        <div class="kbd-board" id="kbdBoard">
          ${ANSI_KEYBOARD_ROWS.map((row) => `
            <div class="kbd-row">
              ${row.map(([code, label, widthClass]) => `
                <div class="kbd-key ${widthClass || ""}" data-kbd-code="${code}">${escapeHtml(label)}</div>
              `).join("")}
            </div>
          `).join("")}
        </div>
      </section>

      <!-- 4. Mouse + Polling Rate (Hz) & 5. Stereo Audio / Mic -->
      <div class="grid-2">
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🖱️ ${isVi ? "Kiểm Tra Chuột & Tần Số Quét (Polling Hz)" : "Mouse Buttons & Polling Rate (Hz)"}</div>
              <div class="card-desc">${isVi ? "Di chuột nhanh trong khung bên dưới để đo Polling Rate, bấm đủ 5 nút & cuộn con lăn" : "Move rapidly inside the pad to measure Hz; test all 5 buttons and scroll wheel"}</div>
            </div>
            <button type="button" class="btn btn-sm" id="btnMouseReset">↺ ${isVi ? "Đặt lại" : "Reset"}</button>
          </div>

          <div class="mouse-pad" id="mouseTestPad" tabindex="0">
            <div class="mouse-hz-readout">
              <span class="mono" id="mouseHzLive" style="font-size:24px;font-weight:800;color:var(--accent);">0 Hz</span>
              <span class="mono" id="mouseHzPeak" style="font-size:12px;color:var(--text-muted);">${isVi ? "Đỉnh: 0 Hz" : "Peak: 0 Hz"}</span>
            </div>
            <div class="mouse-btn-grid">
              <div class="mouse-pill" data-mbtn="0">${isVi ? "Trái" : "Left"} <strong class="mono" data-mcnt="0">0</strong></div>
              <div class="mouse-pill" data-mbtn="1">${isVi ? "Giữa" : "Middle"} <strong class="mono" data-mcnt="1">0</strong></div>
              <div class="mouse-pill" data-mbtn="2">${isVi ? "Phải" : "Right"} <strong class="mono" data-mcnt="2">0</strong></div>
              <div class="mouse-pill" data-mbtn="3">Back <strong class="mono" data-mcnt="3">0</strong></div>
              <div class="mouse-pill" data-mbtn="4">Fwd <strong class="mono" data-mcnt="4">0</strong></div>
            </div>
            <div style="display:flex;gap:12px;font-size:12px;color:var(--text-secondary);">
              <span>▲ ${isVi ? "Cuộn lên:" : "Scroll Up:"} <strong class="mono" id="mouseScrollUp">0</strong></span>
              <span>▼ ${isVi ? "Cuộn xuống:" : "Scroll Down:"} <strong class="mono" id="mouseScrollDown">0</strong></span>
            </div>
          </div>
        </section>

        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🔊 ${isVi ? "Kiểm Tra Loa Stereo (Trái / Phải) & Micro" : "Stereo Speaker (L/R) & Microphone Test"}</div>
              <div class="card-desc">${isVi ? "Phát âm thanh kiểm tra từng kênh loa và đo cường độ thu âm trực tiếp từ Micro" : "Play clean Web Audio test tones per channel and monitor live microphone input"}</div>
            </div>
          </div>

          <div style="display:flex;flex-direction:column;gap:12px;">
            <div>
              <div class="field-label">${isVi ? "Phát âm thanh kiểm tra kênh loa" : "Play Stereo Channel Test Tone"}</div>
              <div style="display:flex;gap:8px;flex-wrap:wrap;">
                <button type="button" class="btn btn-sm" id="btnSpkLeft">◀️ ${isVi ? "Loa Trái (L)" : "Left (L)"}</button>
                <button type="button" class="btn btn-sm" id="btnSpkBoth">🔊 ${isVi ? "Cả Hai Loa (L+R)" : "Both (L+R)"}</button>
                <button type="button" class="btn btn-sm" id="btnSpkRight">${isVi ? "Loa Phải (R)" : "Right (R)"} ▶️</button>
              </div>
            </div>

            <div style="border-top:1px solid var(--border-subtle);padding-top:12px;display:flex;flex-direction:column;gap:8px;">
              <div style="display:flex;justify-content:space-between;align-items:center;gap:8px;">
                <span class="field-label" style="margin:0;">🎙️ ${isVi ? "Kiểm tra thu âm Microphone" : "Live Microphone Level Meter"}</span>
                <button type="button" class="btn btn-primary btn-sm" id="btnToggleMic">🎙️ ${isVi ? "Bắt Đầu Test Micro" : "Start Mic Test"}</button>
              </div>
              <div class="mic-meter-track">
                <div class="mic-meter-fill" id="micMeterFill" style="width:0%;"></div>
              </div>
              <div style="display:flex;justify-content:space-between;font-size:12px;color:var(--text-secondary);">
                <span id="micStatusText">${isVi ? "Chưa bật Micro — bấm nút bên trên để kiểm tra" : "Microphone idle — click Start to test"}</span>
                <span class="mono" id="micLevelPct">0%</span>
              </div>
            </div>
          </div>
        </section>
      </div>
    </div>
  `;

  // --- 1. Dead-Pixel Fullscreen Test ---
  let pixelOverlay = null;
  let pixelIndex = 0;

  const closePixelTest = () => {
    if (pixelOverlay) {
      pixelOverlay.remove();
      pixelOverlay = null;
    }
    window.removeEventListener("keydown", onPixelKey, true);
    if (document.fullscreenElement) {
      document.exitFullscreen?.().catch(() => {});
    }
  };

  const renderPixelSlide = () => {
    if (!pixelOverlay) return;
    const slide = PIXEL_SLIDES[pixelIndex % PIXEL_SLIDES.length];
    pixelOverlay.style.background = slide.bg;
    pixelOverlay.classList.toggle("dark-hint", slide.darkText);
    const labelEl = pixelOverlay.querySelector(".pixel-hint-pill");
    if (labelEl) {
      labelEl.textContent = `${pixelIndex + 1}/${PIXEL_SLIDES.length} • ${isVi ? slide.nameVi : slide.nameEn} • ${isVi ? "Click / Space đổi màu • Esc thoát" : "Click / Space next • Esc exit"}`;
    }
  };

  const onPixelKey = (e) => {
    if (!pixelOverlay) return;
    if (e.key === "Escape") {
      e.preventDefault();
      e.stopPropagation();
      closePixelTest();
    } else if (e.key === " " || e.key === "ArrowRight" || e.key === "Enter") {
      e.preventDefault();
      e.stopPropagation();
      pixelIndex = (pixelIndex + 1) % PIXEL_SLIDES.length;
      renderPixelSlide();
    } else if (e.key === "ArrowLeft") {
      e.preventDefault();
      e.stopPropagation();
      pixelIndex = (pixelIndex - 1 + PIXEL_SLIDES.length) % PIXEL_SLIDES.length;
      renderPixelSlide();
    }
  };

  const openPixelTest = (startIdx = 0) => {
    closePixelTest();
    pixelIndex = startIdx;
    pixelOverlay = document.createElement("div");
    pixelOverlay.className = "pixel-test-overlay";
    pixelOverlay.innerHTML = `<div class="pixel-hint-pill"></div>`;
    pixelOverlay.onclick = () => {
      pixelIndex = (pixelIndex + 1) % PIXEL_SLIDES.length;
      renderPixelSlide();
    };
    pixelOverlay.ondblclick = (e) => {
      e.stopPropagation();
      closePixelTest();
    };
    document.body.appendChild(pixelOverlay);
    renderPixelSlide();
    window.addEventListener("keydown", onPixelKey, true);
    pixelOverlay.requestFullscreen?.().catch(() => {});
  };

  document.getElementById("btnStartPixelTest").onclick = () => openPixelTest(0);
  panel.querySelectorAll("[data-pixel-idx]").forEach((btn) => {
    btn.onclick = () => openPixelTest(Number(btn.dataset.pixelIdx) || 0);
  });
  hwCleanupFns.push(closePixelTest);

  // --- 2. Interactive Keyboard Tester ---
  const testedKeys = new Set();
  let kbdCaptureLocked = false;
  const kbdBoard = document.getElementById("kbdBoard");
  const kbdLastEl = document.getElementById("kbdLastKey");
  const kbdCounterEl = document.getElementById("kbdCounter");
  const btnKbdLock = document.getElementById("btnKbdLock");

  const isTypingInControl = (target) => {
    if (!target) return false;
    const tag = target.tagName;
    return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || target.isContentEditable;
  };

  const onKbdDown = (e) => {
    if (pixelOverlay) return;
    if (!kbdCaptureLocked && isTypingInControl(e.target)) return;
    if (document.querySelector(".modal-backdrop.open")) return;
    if (kbdCaptureLocked) e.preventDefault();

    const keyEl = kbdBoard?.querySelector(`[data-kbd-code="${CSS.escape(e.code)}"]`);
    if (keyEl) {
      keyEl.classList.add("active", "tested");
      testedKeys.add(e.code);
      if (kbdCounterEl) kbdCounterEl.textContent = `${testedKeys.size} / ${totalBoardKeys}`;
    }
    if (kbdLastEl) {
      const displayKey = e.key === " " ? "Space" : e.key;
      kbdLastEl.textContent = `${isVi ? "Phím cuối" : "Last"}: ${e.code} (${displayKey})`;
    }
  };

  const onKbdUp = (e) => {
    const keyEl = kbdBoard?.querySelector(`[data-kbd-code="${CSS.escape(e.code)}"]`);
    if (keyEl) keyEl.classList.remove("active");
  };

  window.addEventListener("keydown", onKbdDown);
  window.addEventListener("keyup", onKbdUp);
  hwCleanupFns.push(() => {
    window.removeEventListener("keydown", onKbdDown);
    window.removeEventListener("keyup", onKbdUp);
  });

  btnKbdLock.onclick = () => {
    kbdCaptureLocked = !kbdCaptureLocked;
    btnKbdLock.classList.toggle("btn-primary", kbdCaptureLocked);
    btnKbdLock.textContent = kbdCaptureLocked
      ? (isVi ? "🔒 Đang khóa phím chức năng" : "🔒 Capturing F-Keys/Tab")
      : (isVi ? "🔓 Khóa phím chức năng" : "🔓 Capture F-Keys/Tab");
  };

  document.getElementById("btnKbdReset").onclick = () => {
    testedKeys.clear();
    kbdBoard?.querySelectorAll(".kbd-key").forEach((el) => el.classList.remove("active", "tested"));
    if (kbdCounterEl) kbdCounterEl.textContent = `0 / ${totalBoardKeys}`;
    if (kbdLastEl) kbdLastEl.textContent = isVi ? "Phím cuối: --" : "Last key: --";
  };

  // --- 3. Mouse & Polling Rate (Hz) Tester ---
  const mousePad = document.getElementById("mouseTestPad");
  const hzLiveEl = document.getElementById("mouseHzLive");
  const hzPeakEl = document.getElementById("mouseHzPeak");
  const scrollUpEl = document.getElementById("mouseScrollUp");
  const scrollDownEl = document.getElementById("mouseScrollDown");

  const btnCounts = [0, 0, 0, 0, 0];
  let scrollUpCount = 0;
  let scrollDownCount = 0;
  let peakHz = 0;
  let moveTimestamps = [];

  mousePad.oncontextmenu = (e) => e.preventDefault();

  mousePad.onmousedown = (e) => {
    e.preventDefault();
    const b = e.button;
    if (b >= 0 && b <= 4) {
      btnCounts[b]++;
      const pill = mousePad.querySelector(`[data-mbtn="${b}"]`);
      const cnt = mousePad.querySelector(`[data-mcnt="${b}"]`);
      if (pill) pill.classList.add("active", "tested");
      if (cnt) cnt.textContent = String(btnCounts[b]);
    }
  };

  const onMouseUp = (e) => {
    const pill = mousePad?.querySelector(`[data-mbtn="${e.button}"]`);
    if (pill) pill.classList.remove("active");
  };
  window.addEventListener("mouseup", onMouseUp);
  hwCleanupFns.push(() => window.removeEventListener("mouseup", onMouseUp));

  mousePad.onwheel = (e) => {
    e.preventDefault();
    if (e.deltaY < 0) {
      scrollUpCount++;
      scrollUpEl.textContent = String(scrollUpCount);
    } else if (e.deltaY > 0) {
      scrollDownCount++;
      scrollDownEl.textContent = String(scrollDownCount);
    }
  };

  mousePad.onpointermove = (e) => {
    const events = typeof e.getCoalescedEvents === "function" ? e.getCoalescedEvents() : [e];
    const now = performance.now();
    for (let i = 0; i < Math.max(1, events.length); i++) {
      moveTimestamps.push(now);
    }
    const cutoff = now - 500;
    while (moveTimestamps.length > 0 && moveTimestamps[0] < cutoff) {
      moveTimestamps.shift();
    }
    if (moveTimestamps.length >= 4) {
      const spanMs = Math.max(50, now - moveTimestamps[0]);
      const hz = Math.round(((moveTimestamps.length - 1) * 1000) / spanMs);
      if (hz > peakHz) peakHz = hz;
      hzLiveEl.textContent = `${hz} Hz`;
      hzPeakEl.textContent = `${isVi ? "Đỉnh" : "Peak"}: ${peakHz} Hz`;
    }
  };

  document.getElementById("btnMouseReset").onclick = () => {
    btnCounts.fill(0);
    scrollUpCount = 0;
    scrollDownCount = 0;
    peakHz = 0;
    moveTimestamps = [];
    hzLiveEl.textContent = "0 Hz";
    hzPeakEl.textContent = `${isVi ? "Đỉnh" : "Peak"}: 0 Hz`;
    scrollUpEl.textContent = "0";
    scrollDownEl.textContent = "0";
    mousePad.querySelectorAll("[data-mbtn]").forEach((p) => p.classList.remove("active", "tested"));
    mousePad.querySelectorAll("[data-mcnt]").forEach((c) => { c.textContent = "0"; });
  };

  // --- 4. Stereo Speaker Test (Web Audio API) ---
  let speakerCtx = null;
  const playStereoTone = (panValue, freqHz, label) => {
    try {
      const AudioCtx = window.AudioContext || window.webkitAudioContext;
      if (!AudioCtx) {
        ctx.toast(isVi ? "Trình duyệt/WebView không hỗ trợ Web Audio API." : "Web Audio API unavailable.", "error");
        return;
      }
      if (!speakerCtx || speakerCtx.state === "closed") {
        speakerCtx = new AudioCtx();
      }
      if (speakerCtx.state === "suspended") speakerCtx.resume();

      const now = speakerCtx.currentTime;
      const osc = speakerCtx.createOscillator();
      const gain = speakerCtx.createGain();
      osc.type = "sine";
      osc.frequency.setValueAtTime(freqHz, now);
      osc.frequency.exponentialRampToValueAtTime(freqHz * 1.18, now + 0.35);

      gain.gain.setValueAtTime(0.001, now);
      gain.gain.exponentialRampToValueAtTime(0.22, now + 0.04);
      gain.gain.exponentialRampToValueAtTime(0.001, now + 0.65);

      if (typeof speakerCtx.createStereoPanner === "function") {
        const panner = speakerCtx.createStereoPanner();
        panner.pan.setValueAtTime(panValue, now);
        osc.connect(gain).connect(panner).connect(speakerCtx.destination);
      } else {
        osc.connect(gain).connect(speakerCtx.destination);
      }

      osc.start(now);
      osc.stop(now + 0.68);
      ctx.toast(isVi ? `Đang phát âm kiểm tra: ${label}` : `Playing test tone: ${label}`, "info");
    } catch (err) {
      ctx.toast(err.message || String(err), "error");
    }
  };

  document.getElementById("btnSpkLeft").onclick = () => playStereoTone(-1, 440, isVi ? "Loa Trái (Left)" : "Left Channel");
  document.getElementById("btnSpkBoth").onclick = () => playStereoTone(0, 523.25, isVi ? "Cả Hai Loa (Stereo)" : "Both Channels");
  document.getElementById("btnSpkRight").onclick = () => playStereoTone(1, 587.33, isVi ? "Loa Phải (Right)" : "Right Channel");
  hwCleanupFns.push(() => {
    if (speakerCtx && speakerCtx.state !== "closed") {
      speakerCtx.close().catch(() => {});
      speakerCtx = null;
    }
  });

  // --- 5. Microphone Live Level Meter ---
  let micStream = null;
  let micCtx = null;
  let micRaf = null;
  const btnMic = document.getElementById("btnToggleMic");
  const micFill = document.getElementById("micMeterFill");
  const micStatus = document.getElementById("micStatusText");
  const micPct = document.getElementById("micLevelPct");

  const stopMic = () => {
    if (micRaf) { cancelAnimationFrame(micRaf); micRaf = null; }
    if (micStream) {
      micStream.getTracks().forEach((t) => t.stop());
      micStream = null;
    }
    if (micCtx && micCtx.state !== "closed") {
      micCtx.close().catch(() => {});
      micCtx = null;
    }
    if (micFill) micFill.style.width = "0%";
    if (micPct) micPct.textContent = "0%";
    if (btnMic) {
      btnMic.textContent = isVi ? "🎙️ Bắt Đầu Test Micro" : "🎙️ Start Mic Test";
      btnMic.classList.add("btn-primary");
      btnMic.classList.remove("btn-danger");
    }
    if (micStatus) {
      micStatus.textContent = isVi ? "Đã dừng thu âm Micro." : "Microphone stopped.";
    }
  };
  hwCleanupFns.push(stopMic);

  btnMic.onclick = async () => {
    if (micStream) {
      stopMic();
      return;
    }
    if (!navigator.mediaDevices?.getUserMedia) {
      micStatus.textContent = isVi ? "Thiết bị hoặc môi trường không hỗ trợ truy cập Micro." : "Microphone API not supported in this environment.";
      ctx.toast(micStatus.textContent, "error");
      return;
    }
    try {
      micStream = await navigator.mediaDevices.getUserMedia({ audio: true });
      const AudioCtx = window.AudioContext || window.webkitAudioContext;
      micCtx = new AudioCtx();
      const source = micCtx.createMediaStreamSource(micStream);
      const analyser = micCtx.createAnalyser();
      analyser.fftSize = 256;
      source.connect(analyser);

      const data = new Uint8Array(analyser.frequencyBinCount);
      btnMic.textContent = isVi ? "⏹ Dừng Micro" : "⏹ Stop Mic";
      btnMic.classList.remove("btn-primary");
      btnMic.classList.add("btn-danger");
      micStatus.textContent = isVi ? "Đang thu âm trực tiếp — hãy nói thử vào Micro..." : "Listening live — speak into your microphone...";

      const tick = () => {
        if (!micStream) return;
        analyser.getByteTimeDomainData(data);
        let sumSq = 0;
        for (let i = 0; i < data.length; i++) {
          const norm = (data[i] - 128) / 128;
          sumSq += norm * norm;
        }
        const rms = Math.sqrt(sumSq / data.length);
        const levelPct = Math.min(100, Math.round(rms * 320));
        if (micFill) micFill.style.width = `${levelPct}%`;
        if (micPct) micPct.textContent = `${levelPct}%`;
        micRaf = requestAnimationFrame(tick);
      };
      tick();
    } catch (err) {
      stopMic();
      micStatus.textContent = isVi
        ? "Không thể mở Micro (chưa cắm thiết bị hoặc từ chối quyền truy cập)."
        : `Cannot access microphone: ${err.message || err.name}`;
      ctx.toast(micStatus.textContent, "error");
    }
  };
}
