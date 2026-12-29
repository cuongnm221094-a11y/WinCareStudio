import { formatBytes } from "./i18n.js";

function cssVar(name) {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim();
}

function setupHiDpiCanvas(canvas) {
  const dpr = window.devicePixelRatio || 1;
  const rect = canvas.getBoundingClientRect();
  const w = Math.max(10, Math.floor(rect.width));
  const h = Math.max(10, Math.floor(rect.height));
  if (canvas.width !== w * dpr || canvas.height !== h * dpr) {
    canvas.width = w * dpr;
    canvas.height = h * dpr;
  }
  const ctx = canvas.getContext("2d");
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  return { ctx, w, h };
}

/**
 * Animated radial health gauge (/100)
 */
export function drawHealthGauge(canvas, score) {
  if (!canvas) return;
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  const cx = w / 2;
  const cy = h / 2;
  const radius = Math.min(w, h) / 2 - 11;
  const start = -Math.PI * 0.78;
  const sweep = Math.PI * 1.56;
  const pct = Math.max(0, Math.min(100, score)) / 100;

  ctx.clearRect(0, 0, w, h);

  // Track
  ctx.beginPath();
  ctx.arc(cx, cy, radius, start, start + sweep);
  ctx.strokeStyle = cssVar("--bg-surface-2") || "#1E2837";
  ctx.lineWidth = 10;
  ctx.lineCap = "round";
  ctx.stroke();

  // Active arc
  const color = score >= 85 ? cssVar("--success") : score >= 65 ? cssVar("--warning") : cssVar("--danger");
  ctx.beginPath();
  ctx.arc(cx, cy, radius, start, start + sweep * pct);
  ctx.strokeStyle = color || "#22C55E";
  ctx.lineWidth = 10;
  ctx.lineCap = "round";
  ctx.stroke();
}

/**
 * Crisp area sparkline for live CPU & RAM history
 */
export function drawSparkline(canvas, samples, strokeColorVar = "--accent", maxVal = 100) {
  if (!canvas || !samples || samples.length < 2) return;
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  ctx.clearRect(0, 0, w, h);

  const color = cssVar(strokeColorVar) || "#2F9BFF";
  const padX = 4;
  const padY = 8;
  const innerW = w - padX * 2;
  const innerH = h - padY * 2;

  // Subtle horizontal guide lines
  ctx.strokeStyle = cssVar("--border-subtle") || "rgba(148,163,184,0.12)";
  ctx.lineWidth = 1;
  for (let i = 1; i <= 2; i++) {
    const gy = padY + (innerH * i) / 3;
    ctx.beginPath();
    ctx.moveTo(padX, gy);
    ctx.lineTo(w - padX, gy);
    ctx.stroke();
  }

  const stepX = innerW / (samples.length - 1);
  const pts = samples.map((val, i) => ({
    x: padX + i * stepX,
    y: padY + innerH - (Math.max(0, Math.min(maxVal, val)) / maxVal) * innerH
  }));

  // Area fill
  const grad = ctx.createLinearGradient(0, padY, 0, h - padY);
  grad.addColorStop(0, color + "38");
  grad.addColorStop(1, color + "03");

  ctx.beginPath();
  ctx.moveTo(pts[0].x, h - padY);
  pts.forEach((p) => ctx.lineTo(p.x, p.y));
  ctx.lineTo(pts[pts.length - 1].x, h - padY);
  ctx.closePath();
  ctx.fillStyle = grad;
  ctx.fill();

  // Stroke
  ctx.beginPath();
  pts.forEach((p, i) => (i === 0 ? ctx.moveTo(p.x, p.y) : ctx.lineTo(p.x, p.y)));
  ctx.strokeStyle = color;
  ctx.lineWidth = 2;
  ctx.lineJoin = "round";
  ctx.stroke();

  // Latest sample point
  const last = pts[pts.length - 1];
  ctx.beginPath();
  ctx.arc(last.x, last.y, 3.5, 0, Math.PI * 2);
  ctx.fillStyle = color;
  ctx.fill();
}

/**
 * Interactive Squarified Treemap Renderer
 */
const TREEMAP_PALETTE = {
  Folder:        "#2563EB",
  Video:         "#D97706",
  Images:        "#0D9488",
  Audio:         "#0284C7",
  Documents:     "#16A34A",
  Archives:      "#CA8A04",
  "Apps & Code": "#0891B2",
  Other:         "#475569"
};

const FOLDER_TONES = [
  "#1D6FA5",
  "#0D9488",
  "#2563EB",
  "#B4691E",
  "#0891B2",
  "#1F8A5B",
  "#476685",
  "#9B7A1A"
];

export function renderInteractiveTreemap(canvas, tooltipEl, items, onDrillFolder) {
  if (!canvas) return;
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  const sx = w / 1000;
  const sy = h / 600;

  let hoveredIdx = -1;

  function draw() {
    ctx.clearRect(0, 0, w, h);
    if (!items || items.length === 0) {
      ctx.fillStyle = cssVar("--text-muted");
      ctx.font = "600 13px 'Plus Jakarta Sans', sans-serif";
      ctx.textAlign = "center";
      ctx.fillText("Không có dữ liệu hiển thị / No files found", w / 2, h / 2);
      return;
    }

    items.forEach((item, idx) => {
      const rx = item.x * sx + 1.5;
      const ry = item.y * sy + 1.5;
      const rw = Math.max(0, item.width * sx - 3);
      const rh = Math.max(0, item.height * sy - 3);
      if (rw < 2 || rh < 2) return;

      const baseColor = item.isDirectory
        ? FOLDER_TONES[idx % FOLDER_TONES.length]
        : (TREEMAP_PALETTE[item.category] || TREEMAP_PALETTE.Other);
      const isHover = idx === hoveredIdx;

      ctx.fillStyle = baseColor;
      ctx.globalAlpha = isHover ? 0.96 : 0.78;
      roundRect(ctx, rx, ry, rw, rh, 6);
      ctx.fill();

      ctx.globalAlpha = 1;
      ctx.strokeStyle = isHover ? "#FFFFFF" : "rgba(0,0,0,0.28)";
      ctx.lineWidth = isHover ? 2 : 1;
      roundRect(ctx, rx, ry, rw, rh, 6);
      ctx.stroke();

      // Draw crisp label if tile is large enough
      if (rw > 64 && rh > 34) {
        ctx.save();
        ctx.beginPath();
        ctx.rect(rx + 6, ry + 4, rw - 12, rh - 8);
        ctx.clip();

        ctx.fillStyle = "#FFFFFF";
        ctx.font = "700 12px 'Plus Jakarta Sans', sans-serif";
        ctx.textAlign = "left";
        ctx.textBaseline = "top";
        const prefix = item.isDirectory ? "📁 " : "";
        ctx.fillText(`${prefix}${item.name}`, rx + 8, ry + 7);

        if (rh > 48) {
          ctx.fillStyle = "rgba(255,255,255,0.82)";
          ctx.font = "600 11px 'JetBrains Mono', monospace";
          ctx.fillText(`${formatBytes(item.sizeBytes)} (${item.percentOfParent}%)`, rx + 8, ry + 24);
        }
        ctx.restore();
      }
    });
  }

  function findHit(mx, my) {
    const lx = mx / sx;
    const ly = my / sy;
    for (let i = 0; i < items.length; i++) {
      const it = items[i];
      if (lx >= it.x && lx <= it.x + it.width && ly >= it.y && ly <= it.y + it.height) {
        return i;
      }
    }
    return -1;
  }

  canvas.onmousemove = (e) => {
    const rect = canvas.getBoundingClientRect();
    const mx = e.clientX - rect.left;
    const my = e.clientY - rect.top;
    const hit = findHit(mx, my);
    if (hit !== hoveredIdx) {
      hoveredIdx = hit;
      draw();
    }
    if (hit >= 0 && tooltipEl) {
      const it = items[hit];
      tooltipEl.style.display = "block";
      tooltipEl.style.left = `${Math.min(rect.width - 260, Math.max(8, mx + 14))}px`;
      tooltipEl.style.top = `${Math.min(rect.height - 84, Math.max(8, my + 12))}px`;
      tooltipEl.innerHTML = `
        <div style="font-weight:700;margin-bottom:2px;">${it.isDirectory ? "📁 " : "📄 "}${it.name}</div>
        <div class="mono" style="color:var(--accent);font-size:11.5px;">${formatBytes(it.sizeBytes)} • ${it.percentOfParent}%</div>
        <div style="color:var(--text-muted);font-size:11px;margin-top:2px;">${it.isDirectory ? "Nhấp để mở thư mục này" : it.category}</div>
      `;
    } else if (tooltipEl) {
      tooltipEl.style.display = "none";
    }
  };

  canvas.onmouseleave = () => {
    hoveredIdx = -1;
    if (tooltipEl) tooltipEl.style.display = "none";
    draw();
  };

  canvas.onclick = (e) => {
    const rect = canvas.getBoundingClientRect();
    const hit = findHit(e.clientX - rect.left, e.clientY - rect.top);
    if (hit >= 0 && items[hit].isDirectory && onDrillFolder) {
      onDrillFolder(items[hit].fullPath);
    }
  };

  draw();
}

/**
 * Real-time Ping Latency Chart
 */
export function drawPingChart(canvas, history) {
  if (!canvas) return;
  const { ctx, w, h } = setupHiDpiCanvas(canvas);
  ctx.clearRect(0, 0, w, h);

  const padL = 36;
  const padR = 12;
  const padT = 12;
  const padB = 22;
  const innerW = w - padL - padR;
  const innerH = h - padT - padB;

  const maxMs = Math.max(60, ...history.map((x) => (x.success ? x.roundtripMs : 0))) * 1.2;

  ctx.strokeStyle = cssVar("--border-subtle");
  ctx.fillStyle = cssVar("--text-muted");
  ctx.font = "600 10.5px 'JetBrains Mono', monospace";
  ctx.textAlign = "right";
  ctx.textBaseline = "middle";

  for (let i = 0; i <= 3; i++) {
    const y = padT + (innerH * i) / 3;
    const msVal = Math.round(maxMs * (1 - i / 3));
    ctx.beginPath();
    ctx.moveTo(padL, y);
    ctx.lineTo(w - padR, y);
    ctx.stroke();
    ctx.fillText(`${msVal}ms`, padL - 6, y);
  }

  if (history.length === 0) return;

  const slots = Math.max(20, history.length);
  const barW = Math.max(4, innerW / slots - 4);
  history.slice(-slots).forEach((sample, idx) => {
    const x = padL + idx * (innerW / slots) + 2;
    if (!sample.success) {
      ctx.fillStyle = cssVar("--danger");
      ctx.fillRect(x, padT + innerH - 12, barW, 12);
      return;
    }
    const bh = Math.max(4, (sample.roundtripMs / maxMs) * innerH);
    const y = padT + innerH - bh;
    ctx.fillStyle = sample.roundtripMs < 40 ? cssVar("--success") : sample.roundtripMs < 100 ? cssVar("--warning") : cssVar("--danger");
    roundRect(ctx, x, y, barW, bh, 3);
    ctx.fill();
  });
}

function roundRect(ctx, x, y, w, h, r) {
  const rad = Math.min(r, w / 2, h / 2);
  ctx.beginPath();
  ctx.moveTo(x + rad, y);
  ctx.arcTo(x + w, y, x + w, y + h, rad);
  ctx.arcTo(x + w, y + h, x, y + h, rad);
  ctx.arcTo(x, y + h, x, y, rad);
  ctx.arcTo(x, y, x + w, y, rad);
  ctx.closePath();
}
