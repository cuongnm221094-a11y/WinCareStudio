import { rpc } from "../bridge.js";
import { escapeHtml } from "../i18n.js";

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
        <button type="button" class="subtab-btn ${activeSubTab === "office" ? "active" : ""}" data-sub="office">
          📄 ${isVi ? "Cấu Hình Office ODT" : "Office ODT XML Studio"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "drivers" ? "active" : ""}" data-sub="drivers">
          🔌 ${isVi ? "Driver OEM & Sao Lưu DISM" : "OEM Drivers & DISM Backup"}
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

async function renderAppsTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const catalog = await rpc("itpro.software");

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">📥 ${isVi ? "Cài Đặt Phần Mềm & Thư Viện Runtime Chính Hãng (WinGet)" : "Curated WinGet Software & Runtime Hub"}</div>
          <div class="card-desc">${isVi ? "Chỉ dùng nguồn WinGet chính thức của Microsoft — không đóng gói bộ cài lậu, tự động bỏ qua hộp thoại Next" : "Uses official Microsoft WinGet catalog — zero repackaged binaries, clean silent installation"}</div>
        </div>
        <button type="button" class="btn btn-primary btn-sm" id="btnUpgradeAllWinget">↻ ${isVi ? "Cập Nhật Tất Cả (WinGet)" : "Upgrade All Apps"}</button>
      </div>

      <div class="grid-3">
        ${catalog.map((app) => `
          <div class="list-row" style="flex-direction:column;align-items:stretch;gap:8px;">
            <div style="display:flex;justify-content:space-between;align-items:center;gap:6px;">
              <strong style="font-size:13.5px;">${escapeHtml(app.name)}</strong>
              <span class="badge ${app.isRuntime ? "badge-warning" : "badge-accent"}">${escapeHtml(app.category)}</span>
            </div>
            <div class="row-sub" style="flex:1;">${escapeHtml(isVi ? app.descriptionVi : app.descriptionEn)}</div>
            <div style="display:flex;justify-content:space-between;align-items:center;gap:8px;">
              <span class="mono" style="font-size:11px;color:var(--text-muted);">${escapeHtml(app.wingetId)}</span>
              <button type="button" class="btn btn-primary btn-sm" data-install-winget="${escapeHtml(app.wingetId)}">${isVi ? "Cài đặt" : "Install"}</button>
            </div>
          </div>
        `).join("")}
      </div>
    </div>
  `;

  document.getElementById("btnUpgradeAllWinget").onclick = async () => {
    const res = await rpc("itpro.upgradeAll");
    ctx.toast(res.message, res.success ? "success" : "error");
  };

  panel.querySelectorAll("[data-install-winget]").forEach((btn) => {
    btn.onclick = async () => {
      btn.disabled = true;
      try {
        const res = await rpc("itpro.installApp", { wingetId: btn.dataset.installWinget });
        ctx.toast(res.message, res.success ? "success" : "error");
      } finally {
        btn.disabled = false;
      }
    };
  });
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

async function renderDriversTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const info = await rpc("itpro.oemDriver");

  panel.innerHTML = `
    <div class="grid-2">
      <section class="card">
        <div class="card-title">🔍 ${isVi ? "Tra Cứu Driver Chính Hãng Theo Phần Cứng" : "Official OEM Driver Lookup"}</div>
        <div class="card-desc">${isVi ? "Tự đọc hãng sản xuất, Model & Serial Number để mở thẳng trang tải driver chính chủ (Dell, HP, Lenovo, ASUS, Acer, MSI, Gigabyte...)" : "Reads WMI Manufacturer/Model/Serial and opens the exact vendor driver portal."}</div>

        <div class="kv-grid">
          <div class="kv-k">${isVi ? "Hãng sản xuất" : "Manufacturer"}</div>
          <div class="kv-v">${escapeHtml(info.manufacturer)}</div>
          <div class="kv-k">Model</div>
          <div class="kv-v">${escapeHtml(info.model)}</div>
          <div class="kv-k">BaseBoard</div>
          <div class="kv-v">${escapeHtml(info.baseBoard)}</div>
          <div class="kv-k">Serial Number</div>
          <div class="kv-v mono">${escapeHtml(info.serialNumber)}</div>
          <div class="kv-k">${isVi ? "Trang tải chính chủ" : "Official Portal"}</div>
          <div class="kv-v mono" style="font-size:12px;color:var(--accent);">${escapeHtml(info.officialSupportUrl)}</div>
        </div>

        <div>
          <a class="btn btn-primary" href="${escapeHtml(info.officialSupportUrl)}" target="_blank" rel="noopener">🌐 ${isVi ? "Mở Trang Tải Driver Chính Hãng" : "Open Official Support Page"}</a>
        </div>
      </section>

      <section class="card">
        <div class="card-title">💾 ${isVi ? "Sao Lưu Toàn Bộ Driver Bên Thứ 3 (DISM)" : "Backup Third-Party Drivers via DISM"}</div>
        <div class="card-desc">${isVi ? "Xuất toàn bộ driver Wi-Fi, âm thanh, card đồ họa, VMD/IRST ra thư mục riêng trước khi cài lại Windows." : "Exports all installed third-party INF drivers via official Microsoft DISM before reinstalling Windows."}</div>

        <div>
          <label class="field-label">${isVi ? "Thư mục đích lưu Driver" : "Backup destination folder"}</label>
          <input type="text" class="input mono" id="inpDriverDest" value="D:\\WinCare_Drivers_Backup" />
        </div>

        <div>
          <button type="button" class="btn btn-primary" id="btnExportDrivers">💾 ${isVi ? "Sao Lưu Driver Ngay" : "Export Drivers (DISM)"}</button>
        </div>
      </section>
    </div>
  `;

  document.getElementById("btnExportDrivers").onclick = async () => {
    const res = await rpc("itpro.exportDrivers", { targetFolder: document.getElementById("inpDriverDest").value.trim() });
    ctx.toast(res.message, res.success ? "success" : "error");
  };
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
