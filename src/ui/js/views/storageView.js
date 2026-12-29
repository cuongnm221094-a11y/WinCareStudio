import { rpc, isNativeDesktop } from "../bridge.js";
import { renderInteractiveTreemap } from "../charts.js";
import { escapeHtml, formatBytes } from "../i18n.js";

let activeSubTab = "cleaner";
let cachedCleanGroups = null;
let cachedTreemap = null;
let cachedDuplicates = null;

export function setStorageSubTab(tab) {
  if (["cleaner", "zalo", "treemap", "duplicates"].includes(tab)) activeSubTab = tab;
}

export async function renderStorageView(container, ctx) {
  const isVi = ctx.lang === "vi";

  container.innerHTML = `
    <div class="view-container">
      <div class="subtabs">
        <button type="button" class="subtab-btn ${activeSubTab === "cleaner" ? "active" : ""}" data-sub="cleaner">
          🧹 ${isVi ? "Dọn Rác Sâu 14 Nhóm" : "14-Group Safe Cleaner"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "zalo" ? "active" : ""}" data-sub="zalo">
          💬 ${isVi ? "Chuyển Zalo Sang D/E" : "Zalo C: → D/E Migrator"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "treemap" ? "active" : ""}" data-sub="treemap">
          📊 ${isVi ? "Phân Tích Ổ Đĩa Treemap" : "Squarified Treemap"}
        </button>
        <button type="button" class="subtab-btn ${activeSubTab === "duplicates" ? "active" : ""}" data-sub="duplicates">
          🗂️ ${isVi ? "Dò Tệp Trùng Lặp (3-Stage)" : "3-Stage Duplicate Finder"}
        </button>
      </div>
      <div id="storageSubPanel"></div>
    </div>
  `;

  container.querySelectorAll("[data-sub]").forEach((btn) => {
    btn.onclick = () => {
      activeSubTab = btn.getAttribute("data-sub");
      renderStorageView(container, ctx);
    };
  });

  const panel = document.getElementById("storageSubPanel");
  if (activeSubTab === "cleaner") await renderCleanerTab(panel, ctx);
  else if (activeSubTab === "zalo") await renderZaloTab(panel, ctx);
  else if (activeSubTab === "treemap") await renderTreemapTab(panel, ctx);
  else await renderDuplicatesTab(panel, ctx);
}

async function renderCleanerTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  if (!cachedCleanGroups) {
    panel.innerHTML = `<div class="card"><div class="card-desc">${isVi ? "Đang quét 14 nhóm rác an toàn..." : "Scanning 14 safe cleanup groups..."}</div></div>`;
    cachedCleanGroups = await rpc("cleaner.scan");
  }

  const totalSelected = cachedCleanGroups.filter((g) => g.defaultSelected);
  const totalBytes = totalSelected.reduce((s, g) => s + g.sizeBytes, 0);
  const totalFiles = totalSelected.reduce((s, g) => s + g.fileCount, 0);

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "Danh Mục Dọn Rác Sâu 14 Nhóm An Toàn" : "14-Group Deep System & App Cleaner"}</div>
          <div class="card-desc">${isVi ? "Tự phát hiện ứng dụng đang mở để tránh lỗi phiên làm việc • Mặc định giữ lại Thùng rác" : "Auto-detects running browsers & Zalo to prevent corruption • Keeps Recycle Bin unchecked"}</div>
        </div>
        <div style="display:flex;gap:8px;flex-wrap:wrap;">
          <button type="button" class="btn btn-sm" id="btnRescanClean">↻ ${isVi ? "Quét lại" : "Rescan"}</button>
          <button type="button" class="btn btn-success" id="btnExecuteClean">${isVi ? "Dọn Sạch Mục Đã Chọn" : "Clean Selected"} (<span class="mono" id="cleanTotalSummary">${formatBytes(totalBytes)}</span>)</button>
        </div>
      </div>

      <div class="banner banner-success">
        <span>🛡️</span>
        <div>
          <strong>${isVi ? "Cam kết an toàn 100%:" : "100% Personal Data Safe:"}</strong>
          ${isVi
            ? `Chỉ dọn tệp tạm, bộ đệm cache, minidumps & crash logs. Không bao giờ đụng ảnh, Word/Excel, mật khẩu trình duyệt hay tin nhắn Zalo. Đã chọn ${totalSelected.length}/14 nhóm (${totalFiles.toLocaleString()} tệp).`
            : `Only deletes temporary files, browser/app caches, and crash logs. Never touches photos, documents, browser passwords, or Zalo messages.`}
        </div>
      </div>

      <div class="list-stack" id="cleanGroupList">
        ${cachedCleanGroups.map((g) => `
          <label class="list-row" style="cursor:pointer;">
            <input type="checkbox" class="chk clean-chk" data-gid="${g.id}" data-bytes="${g.sizeBytes}" ${g.defaultSelected ? "checked" : ""} />
            <div class="row-main">
              <div class="row-title">
                <span>${escapeHtml(isVi ? g.nameVi : g.nameEn)}</span>
                ${g.appCurrentlyRunning ? `<span class="badge badge-warning">${isVi ? "Đang mở — Tạm bảo vệ" : "Running — Protected"}</span>` : ""}
                ${g.isRecycleBin ? `<span class="badge">${isVi ? "Mặc định tắt" : "Off by default"}</span>` : ""}
              </div>
              <div class="row-sub">${escapeHtml(isVi ? g.descriptionVi : g.descriptionEn)}</div>
            </div>
            <div style="text-align:right;flex-shrink:0;">
              <div class="mono" style="font-weight:700;color:${g.sizeBytes > 100 * 1024 * 1024 ? "var(--warning)" : "var(--accent)"};">${formatBytes(g.sizeBytes)}</div>
              <div class="mono" style="font-size:11px;color:var(--text-muted);">${g.fileCount.toLocaleString()} ${isVi ? "tệp" : "files"}</div>
            </div>
          </label>
        `).join("")}
      </div>
    </div>
  `;

  const updateSummary = () => {
    let bytes = 0;
    panel.querySelectorAll(".clean-chk:checked").forEach((c) => { bytes += Number(c.dataset.bytes || 0); });
    const el = document.getElementById("cleanTotalSummary");
    if (el) el.textContent = formatBytes(bytes);
  };
  panel.querySelectorAll(".clean-chk").forEach((c) => { c.onchange = updateSummary; });

  document.getElementById("btnRescanClean").onclick = async () => {
    cachedCleanGroups = await rpc("cleaner.scan");
    renderCleanerTab(panel, ctx);
    ctx.toast(isVi ? "Đã quét lại 14 nhóm rác." : "Rescanned all 14 cleanup groups.", "info");
  };

  document.getElementById("btnExecuteClean").onclick = async () => {
    const ids = [...panel.querySelectorAll(".clean-chk:checked")].map((c) => c.dataset.gid);
    if (ids.length === 0) return ctx.toast(isVi ? "Chưa chọn nhóm nào để dọn." : "Select at least one group.", "error");
    const btn = document.getElementById("btnExecuteClean");
    btn.disabled = true;
    try {
      const summary = await rpc("cleaner.clean", { groupIds: ids });
      ctx.toast(
        isVi
          ? `Đã dọn sạch ${formatBytes(summary.freedBytes)} (${summary.deletedFiles} tệp)!`
          : `Freed ${formatBytes(summary.freedBytes)} (${summary.deletedFiles} files removed)!`,
        "success"
      );
      cachedCleanGroups = await rpc("cleaner.scan");
      await ctx.refreshSnapshot(true);
      renderCleanerTab(panel, ctx);
    } finally {
      btn.disabled = false;
    }
  };
}

async function renderZaloTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const status = await rpc("zalo.status");

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "Chuyển Trọn Bộ Zalo Từ Ổ C Sang Ổ D/E (Cầu Nối NTFS Junction)" : "Full Zalo PC Migration C: → D:/E: (Transactional NTFS Junction)"}</div>
          <div class="card-desc">${isVi ? "Quy trình 5 bước giao dịch an toàn: Kiểm tra NTFS & dung lượng 1.25x → Đối chiếu từng tệp → Tạo Junction → Giữ 100% tin nhắn & ảnh" : "5-step transactional flow: Verify NTFS & 1.25x free space → Copy & verify counts → Atomic backup → Junction link"}</div>
        </div>
        <span class="badge ${status.isMigrated ? "badge-success" : "badge-accent"}">
          ${status.isMigrated ? (isVi ? "✓ Đã chuyển sang ổ dữ liệu" : "✓ Migrated") : `${isVi ? "Tổng dung lượng" : "Total"}: ${formatBytes(status.totalSizeBytes)}`}
        </span>
      </div>

      ${status.zaloRunning ? `
        <div class="banner banner-warning">
          <span>⚠️</span>
          <div>${isVi ? "Phát hiện Zalo PC đang chạy! Vui lòng thoát hoàn toàn Zalo (kể cả ở khay hệ thống) trước khi chuyển để tránh hỏng cơ sở dữ liệu tin nhắn." : "Zalo PC is currently running. Please quit Zalo completely before migrating."}</div>
        </div>
      ` : ""}

      <div class="list-stack">
        ${status.entries.map((e) => `
          <div class="list-row">
            <div class="row-main">
              <div class="row-title">
                <span>${escapeHtml(isVi ? e.labelVi : e.labelEn)}</span>
                ${e.isJunction ? `<span class="badge badge-success">NTFS Junction</span>` : e.exists ? `<span class="badge badge-accent">${isVi ? "Đang ở ổ C" : "On Drive C"}</span>` : `<span class="badge">${isVi ? "Chưa tìm thấy" : "Not Found"}</span>`}
              </div>
              <div class="row-sub mono">${escapeHtml(e.sourcePath)}${e.linkedTargetPath ? ` → ${escapeHtml(e.linkedTargetPath)}` : ""}</div>
            </div>
            <span class="mono" style="font-weight:700;">${formatBytes(e.sizeBytes)}</span>
          </div>
        `).join("")}
      </div>

      <div style="display:flex;gap:10px;align-items:center;flex-wrap:wrap;padding-top:6px;">
        <select class="select" id="selZaloDrive" style="flex:1;min-width:260px;">
          ${status.availableTargetDrives.length > 0
            ? status.availableTargetDrives.map((d) => `
                <option value="${escapeHtml(d.rootPath)}">
                  ${escapeHtml(d.rootPath)} (${escapeHtml(d.volumeLabel)}) — ${isVi ? "Trống" : "Free"} ${formatBytes(d.freeBytes)} / ${formatBytes(d.totalBytes)} [${d.fileSystem}] ${d.isNtfs ? "✓" : "⚠ Non-NTFS"}
                </option>`).join("")
            : `<option value="D:\\">D:\\ (NTFS — ${isVi ? "Sẵn sàng trên Windows" : "Ready on Windows"})</option>`}
        </select>
        <button type="button" class="btn btn-primary" id="btnMigrateZalo">${isVi ? "Chuyển Zalo Sang Ổ Đích" : "Migrate Zalo Safely"}</button>
        <button type="button" class="btn" id="btnRestoreZalo">${isVi ? "Khôi Phục Về Ổ C Gốc" : "Restore to C:"}</button>
      </div>
    </div>
  `;

  document.getElementById("btnMigrateZalo").onclick = async () => {
    const drive = document.getElementById("selZaloDrive").value;
    const res = await rpc("zalo.migrate", { targetDrive: drive });
    ctx.toast(res.message, res.success ? "success" : "error");
    renderZaloTab(panel, ctx);
  };

  document.getElementById("btnRestoreZalo").onclick = async () => {
    const res = await rpc("zalo.restore");
    ctx.toast(res.message, res.success ? "success" : "error");
    renderZaloTab(panel, ctx);
  };
}

async function renderTreemapTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  if (!cachedTreemap) {
    panel.innerHTML = `<div class="card"><div class="card-desc">${isVi ? "Đang phân tích cấu trúc lưu trữ & vẽ biểu đồ Treemap..." : "Analyzing storage layout and building Squarified Treemap..."}</div></div>`;
    cachedTreemap = await rpc("storage.analyze", { path: "", largeMb: 50 });
  }

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "Bản Đồ Lưu Trữ Squarified Treemap (Tương Tác)" : "Interactive Squarified Treemap Analyzer"}</div>
          <div class="card-desc">${isVi ? "Di chuột xem chi tiết • Nhấp vào ô thư mục để phóng sâu vào bên trong" : "Hover tiles for exact sizes • Click any folder tile to drill down"}</div>
        </div>
        <span class="badge badge-accent mono">${formatBytes(cachedTreemap.totalSizeBytes)} • ${cachedTreemap.totalFiles.toLocaleString()} ${isVi ? "tệp" : "files"} (${cachedTreemap.elapsedMs}ms)</span>
      </div>

      <div class="input-row">
        <input type="text" class="input mono" id="inpTreemapPath" value="${escapeHtml(cachedTreemap.rootPath)}" placeholder="C:\\Users\\..." />
        ${isNativeDesktop() ? `<button type="button" class="btn" id="btnPickTreemapDir">📁</button>` : ""}
        <button type="button" class="btn btn-primary" id="btnScanTreemap">${isVi ? "Phân Tích" : "Analyze"}</button>
      </div>

      <div class="treemap-stage">
        <canvas id="treemapCanvas" class="treemap-canvas"></canvas>
        <div id="treemapTooltip" class="treemap-tooltip"></div>
      </div>

      <div class="grid-2">
        <div>
          <div style="font-size:12.5px;font-weight:700;color:var(--text-secondary);margin-bottom:8px;">${isVi ? "Phân Bổ Theo Định Dạng" : "Breakdown By File Category"}</div>
          <div class="list-stack">
            ${cachedTreemap.categories.slice(0, 6).map((c) => `
              <div class="list-row" style="padding:8px 12px;">
                <span style="font-weight:600;">${escapeHtml(c.category)}</span>
                <span class="mono" style="color:var(--accent);">${formatBytes(c.sizeBytes)} (${c.percent}%)</span>
              </div>
            `).join("")}
          </div>
        </div>
        <div>
          <div style="font-size:12.5px;font-weight:700;color:var(--text-secondary);margin-bottom:8px;">${isVi ? "Tệp Tin Nặng Nhất (> 50 MB)" : "Largest Files (> 50 MB)"}</div>
          <div class="list-stack">
            ${cachedTreemap.largeFiles.length > 0
              ? cachedTreemap.largeFiles.slice(0, 6).map((f) => `
                  <div class="list-row" style="padding:8px 12px;">
                    <div class="row-main">
                      <div class="row-title">${escapeHtml(f.name)}</div>
                      <div class="row-sub mono" style="font-size:11px;">${escapeHtml(f.fullPath)}</div>
                    </div>
                    <span class="mono" style="font-weight:700;color:var(--warning);">${formatBytes(f.sizeBytes)}</span>
                  </div>`).join("")
              : `<div class="card-desc">${isVi ? "Không phát hiện tệp nào vượt quá 50 MB trong thư mục này." : "No files exceeding 50 MB found in this folder."}</div>`}
          </div>
        </div>
      </div>
    </div>
  `;

  const analyzePath = async (path) => {
    cachedTreemap = await rpc("storage.analyze", { path, largeMb: 50 });
    renderTreemapTab(panel, ctx);
  };

  renderInteractiveTreemap(
    document.getElementById("treemapCanvas"),
    document.getElementById("treemapTooltip"),
    cachedTreemap.treemapItems,
    (dirPath) => analyzePath(dirPath)
  );

  document.getElementById("btnScanTreemap").onclick = () => analyzePath(document.getElementById("inpTreemapPath").value);
  const pickBtn = document.getElementById("btnPickTreemapDir");
  if (pickBtn) {
    pickBtn.onclick = async () => {
      const picked = await rpc("ui.pickFolder");
      if (!picked.cancelled && picked.path) analyzePath(picked.path);
    };
  }
}

async function renderDuplicatesTab(panel, ctx) {
  const isVi = ctx.lang === "vi";
  const defaultRoot = cachedDuplicates?.scannedRoot || cachedTreemap?.rootPath || "";

  panel.innerHTML = `
    <div class="card">
      <div class="card-header">
        <div>
          <div class="card-title">${isVi ? "Dò Tìm & Dọn Tệp Trùng Lặp (3-Stage SHA-256 Hash)" : "3-Stage Hash Duplicate File Finder"}</div>
          <div class="card-desc">${isVi ? "Tầng 1: Kích thước → Tầng 2: Băm đầu/cuối 4KB → Tầng 3: Toàn phần SHA-256 • Luôn giữ bản gốc & chuyển bản trùng vào Thùng rác" : "Size → Partial 4KB Hash → Full SHA-256 • Preserves oldest original & moves duplicates safely to Recycle Bin"}</div>
        </div>
        ${cachedDuplicates ? `<span class="badge badge-warning mono">${isVi ? "Có thể thu hồi" : "Reclaimable"}: ${formatBytes(cachedDuplicates.totalReclaimableBytes)}</span>` : ""}
      </div>

      <div class="input-row">
        <input type="text" class="input mono" id="inpDupPath" value="${escapeHtml(defaultRoot)}" placeholder="${isVi ? "Nhập đường dẫn thư mục cần quét (Downloads, Documents, Ảnh...)" : "Enter user folder path to scan..."}" />
        ${isNativeDesktop() ? `<button type="button" class="btn" id="btnPickDupDir">📁</button>` : ""}
        <button type="button" class="btn btn-primary" id="btnScanDup">${isVi ? "Quét Trùng Lặp" : "Scan Duplicates"}</button>
      </div>

      ${cachedDuplicates ? `
        <div class="banner banner-info">
          <span>🔍</span>
          <div>${isVi
            ? `Đã quét ${cachedDuplicates.totalFilesScanned.toLocaleString()} tệp trong ${cachedDuplicates.elapsedMs}ms — phát hiện <strong>${cachedDuplicates.duplicateGroupsCount} nhóm trùng lặp</strong> (${formatBytes(cachedDuplicates.totalReclaimableBytes)}).`
            : `Scanned ${cachedDuplicates.totalFilesScanned.toLocaleString()} files in ${cachedDuplicates.elapsedMs}ms — found <strong>${cachedDuplicates.duplicateGroupsCount} duplicate groups</strong> (${formatBytes(cachedDuplicates.totalReclaimableBytes)}).`}
          </div>
        </div>

        ${cachedDuplicates.groups.length > 0 ? `
          <div style="display:flex;justify-content:flex-end;">
            <button type="button" class="btn btn-danger btn-sm" id="btnRecycleDupSelected">${isVi ? "Chuyển Bản Trùng Vào Thùng Rác" : "Move Selected Duplicates to Recycle Bin"}</button>
          </div>
          <div class="list-stack">
            ${cachedDuplicates.groups.slice(0, 25).map((g) => `
              <div class="list-row" style="flex-direction:column;align-items:stretch;gap:8px;">
                <div style="display:flex;justify-content:space-between;">
                  <span class="mono" style="font-size:11.5px;color:var(--text-muted);">SHA-256: ${g.sha256.slice(0, 20)}...</span>
                  <span class="badge badge-warning mono">${formatBytes(g.fileSizeBytes)} × ${g.files.length}</span>
                </div>
                ${g.files.map((f) => `
                  <label style="display:flex;align-items:center;gap:10px;font-size:12.5px;cursor:pointer;">
                    <input type="checkbox" class="chk dup-chk" data-path="${escapeHtml(f.path)}" ${f.isOriginal ? "disabled" : "checked"} />
                    <span class="badge ${f.isOriginal ? "badge-success" : "badge-danger"}">${f.isOriginal ? (isVi ? "Bản gốc (Giữ)" : "Original (Keep)") : (isVi ? "Trùng lặp" : "Duplicate")}</span>
                    <span class="mono" style="word-break:break-all;color:var(--text-secondary);">${escapeHtml(f.path)}</span>
                  </label>
                `).join("")}
              </div>
            `).join("")}
          </div>
        ` : `<div class="card-desc">${isVi ? "Tuyệt vời! Không có tệp trùng lặp nào trong thư mục này." : "Great! No duplicate files detected."}</div>`}
      ` : `<div class="card-desc">${isVi ? "Chọn thư mục tài liệu, ảnh hoặc Downloads rồi bấm Quét Trùng Lặp. Các thư mục hệ thống như C:\\Windows được tự động chặn bảo vệ." : "Enter a user folder and click Scan Duplicates. System folders are automatically protected."}</div>`}
    </div>
  `;

  document.getElementById("btnScanDup").onclick = async () => {
    const p = document.getElementById("inpDupPath").value.trim();
    if (!p) return ctx.toast(isVi ? "Vui lòng nhập đường dẫn thư mục." : "Please enter a folder path.", "error");
    cachedDuplicates = await rpc("duplicates.scan", { path: p, minKb: 1 });
    renderDuplicatesTab(panel, ctx);
  };

  const pickBtn = document.getElementById("btnPickDupDir");
  if (pickBtn) {
    pickBtn.onclick = async () => {
      const picked = await rpc("ui.pickFolder");
      if (!picked.cancelled && picked.path) document.getElementById("inpDupPath").value = picked.path;
    };
  }

  const delBtn = document.getElementById("btnRecycleDupSelected");
  if (delBtn) {
    delBtn.onclick = async () => {
      const paths = [...panel.querySelectorAll(".dup-chk:checked")].map((c) => c.dataset.path);
      if (paths.length === 0) return;
      const res = await rpc("duplicates.recycle", { paths });
      ctx.toast(res.message, res.success ? "success" : "error");
      cachedDuplicates = await rpc("duplicates.scan", { path: cachedDuplicates.scannedRoot, minKb: 1 });
      renderDuplicatesTab(panel, ctx);
    };
  }
}
