import { rpc } from "../bridge.js";

let activeSubTab = "office";

export function setRescueSubTab(tab) {
  if (["office", "printer", "update"].includes(tab)) activeSubTab = tab;
}

export async function renderRescueView(container, ctx) {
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
