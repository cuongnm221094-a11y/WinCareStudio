import { rpc } from "../bridge.js";
import { THEMES, escapeHtml } from "../i18n.js";
import { renderAuthorDonateContent, bindAuthorDonateInteractions } from "../authorDonate.js";

const chatMessages = [];

export async function renderAssistantView(container, ctx) {
  const isVi = ctx.lang === "vi";
  const updateInfo = await rpc("updater.check");

  if (chatMessages.length === 0) {
    chatMessages.push({
      role: "bot",
      text: isVi
        ? "Xin chào! Tôi là Trợ Lý Chẩn Đoán Cục Bộ của WinCare Studio (chạy 100% offline trên máy bạn). Hãy chọn nhanh tình huống bên dưới hoặc nhập vấn đề bạn đang gặp phải!"
        : "Hello! I'm WinCare Studio's 100% Offline Diagnostic Assistant. Pick a quick topic below or ask about any Windows issue!",
      actions: []
    });
  }

  container.innerHTML = `
    <div class="view-container">
      <!-- Local Diagnostic Assistant -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🤖 ${isVi ? "Trợ Lý Chẩn Đoán Cục Bộ & Sửa Lỗi 1-Click" : "100% Offline Diagnostic Assistant"}</div>
            <div class="card-desc">${isVi ? "Đọc thông số sức khỏe máy thực tế và gợi ý nút xử lý ngay — không gửi dữ liệu ra internet" : "Evaluates live local health metrics and offers direct 1-click fixes — zero cloud tracking"}</div>
          </div>
          <span class="badge badge-success">Offline • Zero Telemetry</span>
        </div>

        <div style="display:flex;gap:6px;flex-wrap:wrap;">
          ${[
            isVi ? "Ổ C đầy đỏ vì Zalo" : "C: drive full from Zalo",
            isVi ? "Máy chậm & RAM quá tải" : "PC slow & high RAM",
            isVi ? "Lỗi máy in mạng LAN 0x00000709" : "LAN printer error 0x00000709",
            isVi ? "Khóa thư mục mật khẩu AES-256" : "Encrypt folder with AES-256",
            isVi ? "Chặn Windows Update & cứu Taskbar" : "Pause Windows Update & fix Taskbar"
          ].map((prompt) => `<button type="button" class="btn btn-sm" data-quick-ask="${escapeHtml(prompt)}">${escapeHtml(prompt)}</button>`).join("")}
        </div>

        <div class="chat-log" id="chatLog">
          ${chatMessages.map((m) => `
            <div class="chat-msg ${m.role}">
              <div>${escapeHtml(m.text)}</div>
              ${m.actions?.length ? `
                <div class="chat-actions">
                  ${m.actions.map((a) => `<button type="button" class="btn btn-primary btn-sm" data-assist-act="${escapeHtml(a.actionId)}">${escapeHtml(isVi ? a.labelVi : a.labelEn)}</button>`).join("")}
                </div>
              ` : ""}
            </div>
          `).join("")}
        </div>

        <div class="input-row">
          <input type="text" class="input" id="inpChatAsk" placeholder="${isVi ? "Nhập câu hỏi (VD: Tại sao ổ C đầy? Cách sửa máy in 0x0000011b?)" : "Ask a question (e.g. Why is my C: drive full?)..."}" />
          <button type="button" class="btn btn-primary" id="btnSendAsk">${isVi ? "Hỏi Trợ Lý" : "Ask"}</button>
        </div>
      </section>

      <!-- 8 Curated Designer Themes Gallery -->
      <section class="card">
        <div class="card-header">
          <div>
            <div class="card-title">🎨 ${isVi ? "Bộ Sưu Tập 8 Giao Diện Thiết Kế Cao Cấp (Miễn Phí 100%)" : "8 Curated Designer Themes (100% Free)"}</div>
            <div class="card-desc">${isVi ? "Chuyển đổi tức thì không tải lại trang — tối ưu độ tương phản và độ dễ đọc cho mắt" : "Instant zero-flicker switching — calibrated contrast ratios for day and night"}</div>
          </div>
        </div>

        <div class="theme-grid">
          ${THEMES.map((t) => `
            <button type="button" class="theme-swatch-card ${ctx.prefs.theme === t.id ? "active" : ""}" data-pick-theme="${t.id}">
              <div class="swatch-preview">
                <div style="flex:1.4;background:${t.bg};"></div>
                <div style="flex:1.2;background:${t.surface};"></div>
                <div style="flex:0.8;background:${t.accent};"></div>
              </div>
              <div style="font-weight:700;font-size:12.5px;">${escapeHtml(isVi ? t.nameVi : t.nameEn)}</div>
              <div style="font-size:11px;color:var(--text-muted);">${t.light ? "Light Mode" : "Dark Mode"} ${ctx.prefs.theme === t.id ? "• ✓ Active" : ""}</div>
            </button>
          `).join("")}
        </div>
      </section>

      <!-- Preferences & SHA-256 Verified Updater -->
      <div class="grid-2">
        <section class="card">
          <div class="card-title">⚙️ ${isVi ? "Cài Đặt Ứng Dụng & Khay Hệ Thống" : "Application & System Tray Preferences"}</div>
          <div class="list-stack">
            <div class="list-row">
              <div class="row-main">
                <div class="row-title">${isVi ? "Thu gọn xuống Khay Hệ Thống khi đóng (Mở lại < 0.02s)" : "Minimize to System Tray on close (< 0.02s instant wake)"}</div>
                <div class="row-sub">${isVi ? "Giữ Tự cứu RAM 24/7 hoạt động ngầm siêu nhẹ" : "Keeps 24/7 Auto-RAM rescue active with minimal footprint"}</div>
              </div>
              <label class="switch">
                <input type="checkbox" id="prefTray" ${ctx.prefs.minimizeToTray ? "checked" : ""} />
                <span class="switch-track"></span>
              </label>
            </div>
            <div class="list-row">
              <div class="row-main">
                <div class="row-title">${isVi ? "Tự động khởi chạy cùng Windows" : "Start automatically with Windows"}</div>
                <div class="row-sub">${isVi ? "Khởi động ẩn trong khay hệ thống khi đăng nhập" : "Launches silently into tray on login"}</div>
              </div>
              <label class="switch">
                <input type="checkbox" id="prefStartWin" ${ctx.prefs.startWithWindows ? "checked" : ""} />
                <span class="switch-track"></span>
              </label>
            </div>
          </div>
        </section>

        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">🛡️ ${isVi ? "Cập Nhật Tự Động Xác Thực SHA-256" : "SHA-256 Verified GitHub Updater"}</div>
              <div class="card-desc">${isVi ? "Khóa cứng domain GitHub Releases & kiểm tra mã băm SHA-256 trước khi chạy" : "Enforces HTTPS GitHub Releases allowlist + mandatory SHA-256 verification"}</div>
            </div>
            <span class="badge badge-success mono">v${updateInfo.currentVersion}</span>
          </div>

          <div class="banner banner-info">
            <span>✓</span>
            <div>${escapeHtml(isVi ? updateInfo.latest.releaseNotesVi : updateInfo.latest.releaseNotesEn)}</div>
          </div>

          <div>
            <div class="field-label">${isVi ? "Tùy chọn trì hoãn thông báo cập nhật" : "Snooze update reminders"}</div>
            <div style="display:flex;gap:8px;flex-wrap:wrap;">
              <button type="button" class="btn btn-sm" data-snooze="7">${isVi ? "Hoãn 7 ngày" : "7 Days"}</button>
              <button type="button" class="btn btn-sm" data-snooze="30">${isVi ? "Hoãn 1 tháng" : "1 Month"}</button>
              <button type="button" class="btn btn-sm" data-snooze="90">${isVi ? "Hoãn 3 tháng" : "3 Months"}</button>
              ${updateInfo.snoozed ? `<button type="button" class="btn btn-primary btn-sm" data-snooze="0">${isVi ? "Bật lại" : "Clear Snooze"}</button>` : ""}
            </div>
          </div>
        </section>
      </div>

      <!-- Author & VietQR Donate Section -->
      <section class="card" id="authorDonateCard">
        <div class="card-header">
          <div>
            <div class="card-title">☕ ${isVi ? "Thông Tin Tác Giả & Ủng Hộ Dự Án (VietQR)" : "Author Info & Support the Project (VietQR)"}</div>
            <div class="card-desc">${isVi ? "Quét mã VietQR chuẩn NAPAS 247 (100% offline) bằng mọi app ngân hàng Việt Nam hoặc sao chép nhanh STK Vietcombank" : "Scan the 100% offline NAPAS 247 VietQR with any Vietnamese banking app or copy the Vietcombank account"}</div>
          </div>
          <span class="badge badge-success">VietQR • 100% Offline</span>
        </div>
        ${renderAuthorDonateContent(isVi)}
      </section>
    </div>
  `;

  const chatLog = document.getElementById("chatLog");
  if (chatLog) chatLog.scrollTop = chatLog.scrollHeight;

  const sendQuestion = async (q) => {
    const trimmed = q.trim();
    if (!trimmed) return;
    chatMessages.push({ role: "user", text: trimmed });
    const reply = await rpc("assistant.ask", { question: trimmed });
    chatMessages.push({ role: "bot", text: isVi ? reply.answerVi : reply.answerEn, actions: reply.actions });
    renderAssistantView(container, ctx);
  };

  document.getElementById("btnSendAsk").onclick = () => sendQuestion(document.getElementById("inpChatAsk").value);
  document.getElementById("inpChatAsk").onkeydown = (e) => {
    if (e.key === "Enter") sendQuestion(e.target.value);
  };
  container.querySelectorAll("[data-quick-ask]").forEach((b) => {
    b.onclick = () => sendQuestion(b.dataset.quickAsk);
  });
  container.querySelectorAll("[data-assist-act]").forEach((b) => {
    b.onclick = () => ctx.handleQuickAction(b.dataset.assistAct);
  });
  container.querySelectorAll("[data-pick-theme]").forEach((b) => {
    b.onclick = async () => {
      await ctx.applyTheme(b.dataset.pickTheme, true);
      await ctx.rerender();
    };
  });

  document.getElementById("prefTray").onchange = (e) => ctx.updatePrefs({ minimizeToTray: e.target.checked });
  document.getElementById("prefStartWin").onchange = (e) => ctx.updatePrefs({ startWithWindows: e.target.checked });

  container.querySelectorAll("[data-snooze]").forEach((b) => {
    b.onclick = async () => {
      const res = await rpc("updater.snooze", { days: Number(b.dataset.snooze) });
      ctx.toast(res.message, res.success ? "success" : "error");
      renderAssistantView(container, ctx);
    };
  });

  bindAuthorDonateInteractions(document.getElementById("authorDonateCard"), { isVi, toast: ctx.toast });
}
