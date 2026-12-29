import { rpc, isNativeDesktop } from "./bridge.js";
import { escapeHtml } from "./i18n.js";

export const AUTHOR_INFO = {
  name: "CuongPBM",
  initials: "CP",
  roleVi: "Tác giả WinCare Studio",
  roleEn: "Creator of WinCare Studio",
  bioVi: "Xin chào, mình là Cường. Mình làm nội dung chia sẻ sách trên YouTube, TikTok, và thỉnh thoảng tìm tòi vọc vạch vài phần mềm nhỏ để phục vụ cho nhu cầu công việc.",
  bioEn: "Hi, I'm Cuong (CuongPBM). I share book reviews & insights on YouTube and TikTok, and build practical small desktop utilities for everyday workflows.",
  website: "https://cuongpbm.com/",
  websiteLabel: "cuongpbm.com",
  github: "https://github.com/cuongnm221094-a11y",
  githubLabel: "github.com/cuongnm221094-a11y",
  repo: "https://github.com/cuongnm221094-a11y/WinCareStudio",
  repoLabel: "WinCareStudio"
};

export const DONATE_INFO = {
  bankName: "Vietcombank (VCB)",
  bankBin: "970436",
  accountNumber: "1017851916",
  defaultNote: "Ung ho WinCare Studio",
  presets: [
    {
      id: "static",
      labelVi: "Tự nhập",
      labelEn: "Custom",
      captionVi: "QR tĩnh — tự nhập số tiền tùy tâm",
      captionEn: "Static VietQR — enter any amount",
      src: "assets/vietqr-static.svg"
    },
    {
      id: "20k",
      labelVi: "☕ 20K",
      labelEn: "☕ 20K",
      captionVi: "20.000 VNĐ — Mời tác giả 1 ly cà phê",
      captionEn: "20,000 VND — Buy the author a coffee",
      src: "assets/vietqr-20k.svg"
    },
    {
      id: "50k",
      labelVi: "🍜 50K",
      labelEn: "🍜 50K",
      captionVi: "50.000 VNĐ — Tiếp sức nâng cấp tính năng mới",
      captionEn: "50,000 VND — Fuel new features",
      src: "assets/vietqr-50k.svg"
    },
    {
      id: "100k",
      labelVi: "🚀 100K",
      labelEn: "🚀 100K",
      captionVi: "100.000 VNĐ — Đồng hành phát triển lâu dài",
      captionEn: "100,000 VND — Super supporter",
      src: "assets/vietqr-100k.svg"
    }
  ]
};

export async function openSafeExternalUrl(url, toast) {
  try {
    if (isNativeDesktop()) {
      await rpc("ui.openExternal", { url });
    } else {
      window.open(url, "_blank", "noopener,noreferrer");
    }
  } catch (err) {
    if (toast) toast(err.message || "Không mở được liên kết.", "error");
  }
}

export async function copyToClipboard(text) {
  if (navigator.clipboard && navigator.clipboard.writeText) {
    await navigator.clipboard.writeText(text);
    return;
  }
  const ta = document.createElement("textarea");
  ta.value = text;
  ta.style.position = "fixed";
  ta.style.opacity = "0";
  document.body.appendChild(ta);
  ta.select();
  document.execCommand("copy");
  ta.remove();
}

export function renderAuthorDonateContent(isVi) {
  const defaultPreset = DONATE_INFO.presets[0];
  return `
    <div class="author-donate-grid">
      <!-- Author Column -->
      <div class="author-col">
        <div class="author-identity">
          <div class="author-avatar" aria-hidden="true">${escapeHtml(AUTHOR_INFO.initials)}</div>
          <div style="min-width:0;">
            <div class="author-name-row">
              <strong style="font-size:16px;">${escapeHtml(AUTHOR_INFO.name)}</strong>
              <span class="badge badge-accent">${escapeHtml(isVi ? AUTHOR_INFO.roleVi : AUTHOR_INFO.roleEn)}</span>
            </div>
            <div style="font-size:12px;color:var(--text-muted);margin-top:2px;">
              ${isVi ? "Miễn phí 100% • Không quảng cáo • 0% Telemetry" : "100% Free • Zero Ads • Zero Telemetry"}
            </div>
          </div>
        </div>

        <p class="author-bio">${escapeHtml(isVi ? AUTHOR_INFO.bioVi : AUTHOR_INFO.bioEn)}</p>

        <div class="author-links">
          <button type="button" class="btn btn-sm author-link-btn" data-open-url="${escapeHtml(AUTHOR_INFO.website)}">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="10"/><path d="M2 12h20"/><path d="M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z"/></svg>
            <span>${escapeHtml(AUTHOR_INFO.websiteLabel)}</span>
          </button>
          <button type="button" class="btn btn-sm author-link-btn" data-open-url="${escapeHtml(AUTHOR_INFO.github)}">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M15 22v-4a4.8 4.8 0 0 0-1-3.5c3 0 6-2 6-5.5.08-1.25-.27-2.48-1-3.5.28-1.15.28-2.35 0-3.5 0 0-1 0-3 1.5-2.64-.5-5.36-.5-8 0C6 2 5 2 5 2c-.3 1.15-.3 2.35 0 3.5A5.403 5.403 0 0 0 4 9c0 3.5 3 5.5 6 5.5-.39.49-.68 1.05-.85 1.65-.17.6-.22 1.23-.15 1.85v4"/><path d="M9 18c-4.51 2-5-2-7-2"/></svg>
            <span>GitHub</span>
          </button>
          <button type="button" class="btn btn-sm author-link-btn" data-open-url="${escapeHtml(AUTHOR_INFO.repo)}">
            <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"/></svg>
            <span>${isVi ? "Mã nguồn & Release" : "Source & Releases"}</span>
          </button>
        </div>

        <div class="donate-bank-box">
          <div class="donate-bank-row">
            <span class="donate-bank-label">${isVi ? "Ngân hàng" : "Bank"}</span>
            <strong class="donate-bank-val" style="color:#10B981;">${escapeHtml(DONATE_INFO.bankName)}</strong>
          </div>
          <div class="donate-bank-row">
            <span class="donate-bank-label">${isVi ? "Số tài khoản" : "Account No."}</span>
            <div style="display:flex;align-items:center;gap:8px;">
              <strong class="mono donate-acc-num">${escapeHtml(DONATE_INFO.accountNumber)}</strong>
              <button type="button" class="btn btn-primary btn-sm" data-copy-text="${escapeHtml(DONATE_INFO.accountNumber)}" data-copy-kind="acc">
                ${isVi ? "Sao chép STK" : "Copy"}
              </button>
            </div>
          </div>
          <div class="donate-bank-row">
            <span class="donate-bank-label">${isVi ? "Nội dung CK" : "Note"}</span>
            <div style="display:flex;align-items:center;gap:8px;">
              <span class="mono" style="font-size:12px;color:var(--text-secondary);">${escapeHtml(DONATE_INFO.defaultNote)}</span>
              <button type="button" class="btn btn-sm" data-copy-text="${escapeHtml(DONATE_INFO.defaultNote)}" data-copy-kind="note">
                ${isVi ? "Chép" : "Copy"}
              </button>
            </div>
          </div>
        </div>

        <div class="banner banner-info" style="font-size:12px;">
          <span>☕</span>
          <div>${isVi
            ? "Nếu WinCare Studio giúp ích cho công việc của bạn, một ly cà phê nhỏ là động lực tuyệt vời để mình tiếp tục cập nhật và duy trì dự án miễn phí."
            : "If WinCare Studio saves you time, buying a small coffee helps keep this project free, clean, and actively maintained."}</div>
        </div>
      </div>

      <!-- VietQR Column -->
      <div class="donate-qr-col">
        <div class="vietqr-card">
          <div class="vietqr-card-head">
            <span class="vietqr-brand">VietQR • NAPAS 247</span>
            <span class="vietqr-bank-pill">VCB</span>
          </div>
          <div class="vietqr-frame">
            <img class="vietqr-img" data-vietqr-img src="${escapeHtml(defaultPreset.src)}" alt="VietQR Vietcombank ${escapeHtml(DONATE_INFO.accountNumber)}" width="210" height="210" />
          </div>
          <div class="vietqr-caption" data-vietqr-caption>${escapeHtml(isVi ? defaultPreset.captionVi : defaultPreset.captionEn)}</div>
          <div class="vietqr-presets">
            ${DONATE_INFO.presets.map((p, idx) => `
              <button type="button" class="vietqr-chip ${idx === 0 ? "active" : ""}" data-qr-preset="${escapeHtml(p.id)}">
                ${escapeHtml(isVi ? p.labelVi : p.labelEn)}
              </button>
            `).join("")}
          </div>
          <div class="vietqr-footnote">
            ${isVi
              ? "Quét bằng Vietcombank, MB, Techcombank, BIDV, MoMo... (100% offline)"
              : "Scan with any Vietnamese banking app or MoMo (100% offline QR)"}
          </div>
        </div>
      </div>
    </div>
  `;
}

export function bindAuthorDonateInteractions(rootEl, { isVi, toast }) {
  if (!rootEl) return;

  rootEl.querySelectorAll("[data-open-url]").forEach((btn) => {
    btn.onclick = () => openSafeExternalUrl(btn.dataset.openUrl, toast);
  });

  rootEl.querySelectorAll("[data-copy-text]").forEach((btn) => {
    btn.onclick = async () => {
      const value = btn.dataset.copyText || "";
      try {
        await copyToClipboard(value);
        const msg = btn.dataset.copyKind === "acc"
          ? (isVi ? `Đã sao chép STK Vietcombank: ${value}` : `Copied Vietcombank account: ${value}`)
          : (isVi ? `Đã sao chép nội dung: ${value}` : `Copied note: ${value}`);
        if (toast) toast(msg, "success");
      } catch {
        if (toast) toast(isVi ? "Không thể sao chép tự động." : "Clipboard copy failed.", "error");
      }
    };
  });

  const imgEl = rootEl.querySelector("[data-vietqr-img]");
  const captionEl = rootEl.querySelector("[data-vietqr-caption]");
  const chips = rootEl.querySelectorAll("[data-qr-preset]");
  chips.forEach((chip) => {
    chip.onclick = () => {
      const preset = DONATE_INFO.presets.find((p) => p.id === chip.dataset.qrPreset);
      if (!preset) return;
      chips.forEach((c) => c.classList.toggle("active", c === chip));
      if (imgEl) imgEl.src = preset.src;
      if (captionEl) captionEl.textContent = isVi ? preset.captionVi : preset.captionEn;
    };
  });
}
