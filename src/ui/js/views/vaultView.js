import { rpc, isNativeDesktop } from "../bridge.js";
import { escapeHtml, formatBytes } from "../i18n.js";

let activeSubTab = "locker";
let lastRecoveryKey = null;

export function setVaultSubTab(tab) {
  if (["locker", "license"].includes(tab)) activeSubTab = tab;
}

export async function renderVaultView(container, ctx) {
  const isVi = ctx.lang === "vi";

  container.innerHTML = `
    <div class="view-container">
      <div class="subtabs">
        <button type="button" class="subtab-btn ${activeSubTab === "locker" ? "active" : ""}" data-sub="locker">
          🔐 ${isVi ? "Két Khóa Thư Mục AES-256-GCM" : "AES-256-GCM Folder Vault"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "license" ? "active" : ""}" data-sub="license">
          🔑 ${isVi ? "Bản Quyền Chính Hãng & BitLocker" : "Genuine License & BitLocker"}
        </button>
      </div>
      <div id="vaultSubPanel"></div>
    </div>
  `;

  container.querySelectorAll("[data-sub]").forEach((btn) => {
    btn.onclick = () => {
      activeSubTab = btn.getAttribute("data-sub");
      renderVaultView(container, ctx);
    };
  });

  const panel = document.getElementById("vaultSubPanel");
  if (activeSubTab === "locker") await renderLockerTab(panel, ctx);
  else await renderLicenseTab(panel, ctx);
}

async function renderLockerTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const vaults = await rpc("vault.list");

  panel.innerHTML = `
    <div class="banner banner-info" style="margin-bottom:14px;">
      <span>🛡️</span>
      <div>
        <strong>${isVi ? "Mã hóa xác thực AES-256-GCM + PBKDF2-HMAC-SHA256 (310.000 vòng):" : "Authenticated AES-256-GCM + PBKDF2-HMAC-SHA256 (310,000 iterations):"}</strong>
        ${isVi
          ? "Khóa dữ liệu thực sự (không phải ẩn attrib +s +h sơ sài). Két lưu trên ổ D:/E:/USB luôn mở lại được ngay cả sau khi cài lại Windows ổ C!"
          : "True authenticated encryption (not superficial attrib +h hiding). Vaults stored on D:/E:/USB survive full OS reinstalls on C:."}
      </div>
    </div>

    ${lastRecoveryKey ? `
      <div class="card" style="margin-bottom:14px;border-color:var(--accent);">
        <div class="card-header">
          <div>
            <div class="card-title">🔑 ${isVi ? "Mã Khôi Phục Khẩn Cấp (Lưu Lại Ngay!)" : "Emergency Recovery Key (Save Immediately!)"}</div>
            <div class="card-desc">${isVi ? "Mã này chỉ hiển thị 1 lần. Hãy sao chép lưu vào Zalo Cloud, Google Drive hoặc giấy nhớ để mở khóa nếu quên mật khẩu." : "Shown once. Store safely in cloud notes or offline backup to unlock if you forget your password."}</div>
          </div>
          <button type="button" class="btn btn-sm" id="btnDismissRk">✕</button>
        </div>
        <div class="recovery-box" id="rkValue">${escapeHtml(lastRecoveryKey)}</div>
        <div style="display:flex;gap:8px;justify-content:center;">
          <button type="button" class="btn btn-primary btn-sm" id="btnCopyRk">📋 ${isVi ? "Sao chép Mã Khôi Phục" : "Copy Recovery Key"}</button>
        </div>
      </div>
    ` : ""}

    <div class="grid-2">
      <section class="card">
        <div class="card-title">🔒 ${isVi ? "1. Khóa & Mã Hóa Thư Mục Mới" : "1. Lock & Encrypt New Folder"}</div>

        <div>
          <label class="field-label">${isVi ? "Đường dẫn thư mục cần bảo mật" : "Folder path to encrypt"}</label>
          <div class="input-row">
            <input type="text" class="input mono" id="inpVaultFolder" placeholder="D:\\TaiLieuKeToan..." />
            ${isNativeDesktop() ? `<button type="button" class="btn" id="btnPickVaultDir">📁</button>` : ""}
          </div>
        </div>

        <div class="grid-2">
          <div>
            <label class="field-label">${isVi ? "Mật khẩu khóa (≥ 6 ký tự)" : "Vault password (≥ 6 chars)"}</label>
            <input type="password" class="input" id="inpVaultPass" placeholder="••••••••" />
          </div>
          <div>
            <label class="field-label">${isVi ? "Nhập lại mật khẩu" : "Confirm password"}</label>
            <input type="password" class="input" id="inpVaultPass2" placeholder="••••••••" />
          </div>
        </div>

        <div>
          <label class="field-label">${isVi ? "Gợi ý nhớ mật khẩu (Tùy chọn)" : "Password hint (Optional)"}</label>
          <input type="text" class="input" id="inpVaultHint" placeholder="${isVi ? "VD: Năm sinh + tên viết tắt" : "e.g. Favorite city"}" />
        </div>

        <label style="display:flex;align-items:center;gap:9px;font-size:13px;cursor:pointer;">
          <input type="checkbox" class="chk" id="chkVaultStealth" />
          <span>${isVi ? "Chế độ Tàng hình (Ẩn thư mục .wcvault khỏi File Explorer thông thường)" : "Stealth Mode (Hide encrypted container in File Explorer)"}</span>
        </label>

        <button type="button" class="btn btn-primary btn-lg" id="btnLockVault">
          🔐 ${isVi ? "Khóa & Mã Hóa AES-256-GCM Ngay" : "Encrypt & Lock Folder Now"}
        </button>
      </section>

      <section class="card">
        <div class="card-header">
          <div class="card-title">🔓 ${isVi ? "2. Thư Mục Đang Khóa" : "2. Locked Vaults"} (${vaults.length})</div>
          <button type="button" class="btn btn-sm" id="btnRefreshVaults">↻</button>
        </div>

        ${vaults.length === 0 ? `
          <div class="card-desc" style="padding:18px 0;">
            ${isVi ? "Chưa có thư mục nào đang khóa. Chọn thư mục bên trái để mã hóa AES-256-GCM, hoặc nhập đường dẫn két .wcvault từ ổ D/E/USB bên dưới." : "No locked vaults yet. Encrypt a folder on the left or discover an existing .wcvault container below."}
          </div>
        ` : `
          <div class="list-stack">
            ${vaults.map((v) => `
              <div class="list-row" style="flex-direction:column;align-items:stretch;gap:8px;">
                <div style="display:flex;justify-content:space-between;align-items:center;">
                  <div class="row-title">
                    <span>🔒 ${escapeHtml(v.folderName)}</span>
                    ${v.stealthMode ? `<span class="badge badge-warning">Stealth</span>` : `<span class="badge badge-accent">AES-256-GCM</span>`}
                  </div>
                  <span class="mono" style="font-size:12px;color:var(--text-muted);">${v.fileCount} files • ${formatBytes(v.totalBytes)}</span>
                </div>
                <div class="row-sub mono" style="font-size:11.5px;">${escapeHtml(v.vaultContainerPath)}</div>
                ${v.passwordHint ? `<div class="row-sub">${isVi ? "Gợi ý" : "Hint"}: ${escapeHtml(v.passwordHint)}</div>` : ""}
                <div class="input-row">
                  <input type="password" class="input" data-unlock-secret="${v.vaultId}" placeholder="${isVi ? "Nhập mật khẩu hoặc mã WC-RK-..." : "Password or WC-RK-... key"}" />
                  <button type="button" class="btn btn-success btn-sm" data-unlock-btn="${v.vaultId}">${isVi ? "Mở Khóa" : "Unlock"}</button>
                </div>
              </div>
            `).join("")}
          </div>
        `}

        <div style="margin-top:auto;padding-top:10px;border-top:1px solid var(--border-subtle);">
          <label class="field-label">${isVi ? "Khôi phục két .wcvault từ ổ D/E/USB sau khi cài lại Win" : "Import existing .wcvault from D:/E:/USB"}</label>
          <div class="input-row">
            <input type="text" class="input mono" id="inpDiscoverVault" placeholder="D:\\Secret.wcvault" />
            <button type="button" class="btn btn-sm" id="btnDiscoverVault">${isVi ? "Nhận Két" : "Import"}</button>
          </div>
        </div>
      </section>
    </div>
  `;

  if (lastRecoveryKey) {
    document.getElementById("btnDismissRk").onclick = () => { lastRecoveryKey = null; renderLockerTab(panel, ctx); };
    document.getElementById("btnCopyRk").onclick = () => {
      navigator.clipboard?.writeText(lastRecoveryKey);
      ctx.toast(isVi ? "Đã sao chép Mã Khôi Phục Khẩn Cấp!" : "Copied Emergency Recovery Key!", "success");
    };
  }

  const pickBtn = document.getElementById("btnPickVaultDir");
  if (pickBtn) {
    pickBtn.onclick = async () => {
      const picked = await rpc("ui.pickFolder");
      if (!picked.cancelled && picked.path) document.getElementById("inpVaultFolder").value = picked.path;
    };
  }

  document.getElementById("btnLockVault").onclick = async () => {
    const folderPath = document.getElementById("inpVaultFolder").value.trim();
    const p1 = document.getElementById("inpVaultPass").value;
    const p2 = document.getElementById("inpVaultPass2").value;
    const hint = document.getElementById("inpVaultHint").value.trim();
    const stealth = document.getElementById("chkVaultStealth").checked;

    if (!folderPath) return ctx.toast(isVi ? "Hãy nhập đường dẫn thư mục cần khóa." : "Enter folder path.", "error");
    if (p1.length < 6) return ctx.toast(isVi ? "Mật khẩu phải từ 6 ký tự trở lên." : "Password must be ≥ 6 characters.", "error");
    if (p1 !== p2) return ctx.toast(isVi ? "Hai mật khẩu không trùng khớp." : "Passwords do not match.", "error");

    const res = await rpc("vault.lock", { folderPath, password: p1, hint, stealth });
    if (res.success) {
      lastRecoveryKey = res.recoveryKey;
      ctx.toast(res.message, "success");
      renderLockerTab(panel, ctx);
    } else {
      ctx.toast(res.message, "error");
    }
  };

  panel.querySelectorAll("[data-unlock-btn]").forEach((btn) => {
    btn.onclick = async () => {
      const id = btn.getAttribute("data-unlock-btn");
      const inp = panel.querySelector(`[data-unlock-secret="${id}"]`);
      const secret = (inp?.value || "").trim();
      if (!secret) return ctx.toast(isVi ? "Nhập mật khẩu hoặc mã khôi phục WC-RK-..." : "Enter password or recovery key.", "error");
      const useRecoveryKey = secret.toUpperCase().startsWith("WC-RK-");
      const res = await rpc("vault.unlock", { vaultId: id, secret, useRecoveryKey });
      ctx.toast(res.message, res.success ? "success" : "error");
      if (res.success) renderLockerTab(panel, ctx);
    };
  });

  document.getElementById("btnRefreshVaults").onclick = () => renderLockerTab(panel, ctx);
  document.getElementById("btnDiscoverVault").onclick = async () => {
    const p = document.getElementById("inpDiscoverVault").value.trim();
    if (!p) return;
    const found = await rpc("vault.discover", { containerPath: p });
    ctx.toast(found ? (isVi ? `Đã nhận két '${found.folderName}'!` : `Imported vault '${found.folderName}'!`) : (isVi ? "Không tìm thấy két hợp lệ." : "No valid vault found."), found ? "success" : "error");
    renderLockerTab(panel, ctx);
  };
}

async function renderLicenseTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const rep = await rpc("license.report");

  panel.innerHTML = `
    <div class="grid-2">
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🪟 ${isVi ? "Thông Tin Bản Quyền Windows Chính Hãng" : "Genuine Windows Licensing Inspector"}</div>
            <div class="card-desc">${isVi ? "Kích hoạt bằng Product Key hợp pháp qua slmgr.vbs (đã khóa regex chống Command Injection)" : "Official Microsoft slmgr.vbs activation with strict key validation"}</div>
          </div>
          <span class="badge ${rep.unauthorizedHooksDetected ? "badge-danger" : "badge-success"}">
            ${rep.unauthorizedHooksDetected ? (isVi ? "Phát hiện hook KMS/lạ" : "Unauthorized hook detected") : (isVi ? "Hệ thống sạch" : "Clean Licensing")}
          </span>
        </div>

        <div class="kv-grid">
          <div class="kv-k">${isVi ? "Phiên bản OS" : "OS Edition"}</div>
          <div class="kv-v">${escapeHtml(rep.osEdition)}</div>
          <div class="kv-k">OS Build</div>
          <div class="kv-v mono">${escapeHtml(rep.osBuild)}</div>
          <div class="kv-k">${isVi ? "Trạng thái" : "Status"}</div>
          <div class="kv-v" style="color:var(--success);">${escapeHtml(rep.activationStatus)}</div>
          <div class="kv-k">${isVi ? "Kênh phân phối" : "Channel"}</div>
          <div class="kv-v mono">${escapeHtml(rep.licenseChannel)}</div>
          <div class="kv-k">${isVi ? "Khóa hiện tại" : "Partial Key"}</div>
          <div class="kv-v mono">${escapeHtml(rep.partialProductKey)}</div>
          <div class="kv-k">OEM ACPI Key</div>
          <div class="kv-v">${escapeHtml(rep.oemKeyStatus)}</div>
        </div>

        <div style="padding-top:10px;border-top:1px solid var(--border-subtle);">
          <label class="field-label">${isVi ? "Nhập Product Key bản quyền hợp lệ (25 ký tự)" : "Enter genuine 25-character Windows Product Key"}</label>
          <div class="input-row">
            <input type="text" class="input mono" id="inpProductKey" placeholder="XXXXX-XXXXX-XXXXX-XXXXX-XXXXX" maxlength="29" />
            <button type="button" class="btn btn-primary" id="btnActivateKey">${isVi ? "Kích hoạt" : "Activate"}</button>
          </div>
        </div>
      </section>

      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🔐 ${isVi ? "Két Sắt Sao Lưu Mã Khóa BitLocker" : "BitLocker Recovery Key Safe Backup"}</div>
            <div class="card-desc">${isVi ? "Xuất mã khôi phục BitLocker ra USB/ổ D để tránh bị khóa trắng dữ liệu sau khi cập nhật BIOS hoặc Windows" : "Back up BitLocker recovery protectors before BIOS/Windows updates lock your drive"}</div>
          </div>
        </div>

        <div class="list-stack">
          ${rep.bitLockerVolumes.map((b) => `
            <div class="list-row">
              <div class="row-main">
                <div class="row-title"><span class="mono">${escapeHtml(b.mountPoint)}</span> — ${escapeHtml(b.protectionStatus)}</div>
                <div class="row-sub">${escapeHtml(b.encryptionMethod)} • Key ID: <span class="mono">${escapeHtml(b.maskedKeyId)}</span></div>
              </div>
              <span class="badge ${b.hasRecoveryPassword ? "badge-success" : "badge-accent"}">${b.hasRecoveryPassword ? "Active" : "Standby"}</span>
            </div>
          `).join("")}
        </div>

        <div>
          <label class="field-label">${isVi ? "Thư mục lưu file sao lưu BitLocker (Khuyên dùng USB / ổ D)" : "Target folder for BitLocker backup (USB / D: recommended)"}</label>
          <div class="input-row">
            <input type="text" class="input mono" id="inpBitLockerDir" value="D:\\WinCare_Backups" />
            <button type="button" class="btn btn-primary" id="btnBackupBitLocker">${isVi ? "Xuất Sao Lưu" : "Export Backup"}</button>
          </div>
        </div>
      </section>
    </div>
  `;

  document.getElementById("btnActivateKey").onclick = async () => {
    const key = document.getElementById("inpProductKey").value.trim();
    const res = await rpc("license.activate", { productKey: key });
    ctx.toast(res.message, res.success ? "success" : "error");
  };

  document.getElementById("btnBackupBitLocker").onclick = async () => {
    const targetFolder = document.getElementById("inpBitLockerDir").value.trim();
    const res = await rpc("bitlocker.backup", { targetFolder });
    ctx.toast(res.message, res.success ? "success" : "error");
  };
}
