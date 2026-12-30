/**
 * Zero-dependency ISO/IEC 18004 QR Code encoder (Versions 1..10, Error Correction Level M, Byte mode).
 * Used 100% offline to generate scannable Wi-Fi sharing QR codes directly in the UI.
 */

// Level M capacity & RS block specs for Versions 1..10: [totalCodewords, ecPerBlock, g1Blocks, g1Data, g2Blocks, g2Data]
const VER_M = [
  null,
  [26,  10, 1, 16, 0, 0],  // V1 (21x21, 14B)
  [44,  16, 1, 28, 0, 0],  // V2 (25x25, 26B)
  [70,  26, 1, 44, 0, 0],  // V3 (29x29, 42B)
  [100, 18, 2, 32, 0, 0],  // V4 (33x33, 62B)
  [134, 24, 2, 43, 0, 0],  // V5 (37x37, 84B)
  [172, 16, 4, 27, 0, 0],  // V6 (41x41, 106B)
  [196, 18, 4, 31, 0, 0],  // V7 (45x45, 122B)
  [242, 22, 2, 38, 2, 39], // V8 (49x49, 152B)
  [292, 22, 3, 36, 2, 37], // V9 (53x53, 180B)
  [346, 26, 4, 43, 1, 44]  // V10 (57x57, 213B)
];

const ALIGN_POS = [
  null,
  [], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34],
  [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]
];

const GF_EXP = new Uint8Array(512);
const GF_LOG = new Uint8Array(256);
(() => {
  let x = 1;
  for (let i = 0; i < 255; i++) {
    GF_EXP[i] = x;
    GF_LOG[x] = i;
    x <<= 1;
    if (x & 0x100) x ^= 0x11d;
  }
  for (let i = 255; i < 512; i++) GF_EXP[i] = GF_EXP[i - 255];
})();

function gfMul(a, b) {
  if (a === 0 || b === 0) return 0;
  return GF_EXP[GF_LOG[a] + GF_LOG[b]];
}

function rsGeneratorPoly(degree) {
  let poly = new Uint8Array([1]);
  for (let i = 0; i < degree; i++) {
    const next = new Uint8Array(poly.length + 1);
    const root = GF_EXP[i];
    for (let j = 0; j < poly.length; j++) {
      next[j] ^= poly[j];
      next[j + 1] ^= gfMul(poly[j], root);
    }
    poly = next;
  }
  return poly;
}

function rsComputeEcc(data, ecLen) {
  const gen = rsGeneratorPoly(ecLen);
  const rem = new Uint8Array(ecLen);
  for (let i = 0; i < data.length; i++) {
    const factor = data[i] ^ rem[0];
    for (let j = 0; j < ecLen - 1; j++) rem[j] = rem[j + 1];
    rem[ecLen - 1] = 0;
    if (factor !== 0) {
      for (let j = 0; j < ecLen; j++) rem[j] ^= gfMul(gen[j + 1], factor);
    }
  }
  return rem;
}

function bchFormatBits(ecBits2, mask3) {
  const data = (ecBits2 << 3) | mask3;
  let rem = data << 10;
  for (let i = 14; i >= 10; i--) {
    if (rem & (1 << i)) rem ^= 0x537 << (i - 10);
  }
  return ((data << 10) | rem) ^ 0x5412;
}

function bchVersionBits(ver) {
  let rem = ver << 12;
  for (let i = 17; i >= 12; i--) {
    if (rem & (1 << i)) rem ^= 0x1f25 << (i - 12);
  }
  return (ver << 12) | rem;
}

export function encodeQrMatrix(text) {
  const bytes = new TextEncoder().encode(String(text ?? ""));
  let ver = 0;
  for (let v = 1; v <= 10; v++) {
    const [, , g1b, g1d, g2b, g2d] = VER_M[v];
    const totalDataBytes = g1b * g1d + g2b * g2d;
    const countBits = v <= 9 ? 8 : 16;
    const neededBits = 4 + countBits + bytes.length * 8;
    if (neededBits <= totalDataBytes * 8) {
      ver = v;
      break;
    }
  }
  if (ver === 0) throw new Error("QR payload exceeds supported length (max 213 bytes).");

  const [, ecPerBlock, g1Blocks, g1Data, g2Blocks, g2Data] = VER_M[ver];
  const totalDataBytes = g1Blocks * g1Data + g2Blocks * g2Data;

  // Build bit stream: Byte mode (0100) + length + payload + terminator + pad
  const bits = [];
  const pushBits = (val, len) => {
    for (let i = len - 1; i >= 0; i--) bits.push((val >>> i) & 1);
  };
  pushBits(0b0100, 4);
  pushBits(bytes.length, ver <= 9 ? 8 : 16);
  for (const b of bytes) pushBits(b, 8);

  const maxBits = totalDataBytes * 8;
  for (let i = 0; i < 4 && bits.length < maxBits; i++) bits.push(0);
  while (bits.length % 8 !== 0) bits.push(0);

  const dataCw = new Uint8Array(totalDataBytes);
  for (let i = 0; i < bits.length / 8; i++) {
    let v = 0;
    for (let b = 0; b < 8; b++) v = (v << 1) | bits[i * 8 + b];
    dataCw[i] = v;
  }
  let padIdx = bits.length / 8;
  const padBytes = [0xec, 0x11];
  for (let k = 0; padIdx < totalDataBytes; padIdx++, k++) {
    dataCw[padIdx] = padBytes[k & 1];
  }

  // Split into RS blocks & interleave
  const dataBlocks = [];
  const eccBlocks = [];
  let offset = 0;
  for (let i = 0; i < g1Blocks; i++) {
    const blk = dataCw.slice(offset, offset + g1Data);
    offset += g1Data;
    dataBlocks.push(blk);
    eccBlocks.push(rsComputeEcc(blk, ecPerBlock));
  }
  for (let i = 0; i < g2Blocks; i++) {
    const blk = dataCw.slice(offset, offset + g2Data);
    offset += g2Data;
    dataBlocks.push(blk);
    eccBlocks.push(rsComputeEcc(blk, ecPerBlock));
  }

  const finalCw = [];
  const maxDataLen = Math.max(g1Data, g2Data);
  for (let i = 0; i < maxDataLen; i++) {
    for (const blk of dataBlocks) if (i < blk.length) finalCw.push(blk[i]);
  }
  for (let i = 0; i < ecPerBlock; i++) {
    for (const ecc of eccBlocks) finalCw.push(ecc[i]);
  }

  const size = ver * 4 + 17;
  const grid = Array.from({ length: size }, () => new Uint8Array(size));
  const isFunc = Array.from({ length: size }, () => new Uint8Array(size));

  const setFunc = (r, c, dark) => {
    if (r >= 0 && r < size && c >= 0 && c < size) {
      grid[r][c] = dark ? 1 : 0;
      isFunc[r][c] = 1;
    }
  };

  // Finder patterns + separators
  const drawFinder = (tr, tc) => {
    for (let dr = -1; dr <= 7; dr++) {
      for (let dc = -1; dc <= 7; dc++) {
        const r = tr + dr, c = tc + dc;
        if (r < 0 || r >= size || c < 0 || c >= size) continue;
        const inOuter = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
        const dark = inOuter && (
          dr === 0 || dr === 6 || dc === 0 || dc === 6 ||
          (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4)
        );
        setFunc(r, c, dark);
      }
    }
  };
  drawFinder(0, 0);
  drawFinder(0, size - 7);
  drawFinder(size - 7, 0);

  // Alignment patterns
  const align = ALIGN_POS[ver];
  for (const ar of align) {
    for (const ac of align) {
      if (isFunc[ar][ac]) continue;
      for (let dr = -2; dr <= 2; dr++) {
        for (let dc = -2; dc <= 2; dc++) {
          const dark = Math.max(Math.abs(dr), Math.abs(dc)) !== 1;
          setFunc(ar + dr, ac + dc, dark);
        }
      }
    }
  }

  // Timing patterns & dark module
  for (let i = 8; i < size - 8; i++) {
    setFunc(6, i, i % 2 === 0);
    setFunc(i, 6, i % 2 === 0);
  }
  setFunc(size - 8, 8, true);

  // Reserve format info areas
  for (let i = 0; i <= 8; i++) {
    if (i !== 6) {
      setFunc(8, i, false);
      setFunc(i, 8, false);
    }
  }
  for (let i = size - 8; i < size; i++) {
    setFunc(8, i, false);
    setFunc(i, 8, false);
  }

  // Version info areas (V7+)
  if (ver >= 7) {
    const vbits = bchVersionBits(ver);
    for (let i = 0; i < 18; i++) {
      const bit = ((vbits >>> i) & 1) === 1;
      const a = Math.floor(i / 3);
      const b = size - 11 + (i % 3);
      setFunc(a, b, bit);
      setFunc(b, a, bit);
    }
  }

  // Place data bits in zigzag columns
  let bitIndex = 0;
  const totalBits = finalCw.length * 8;
  for (let right = size - 1; right >= 1; right -= 2) {
    if (right === 6) right = 5;
    const upward = (((size - 1 - right) >> 1) & 1) === 0;
    for (let step = 0; step < size; step++) {
      const r = upward ? (size - 1 - step) : step;
      for (let j = 0; j < 2; j++) {
        const c = right - j;
        if (!isFunc[r][c]) {
          let dark = 0;
          if (bitIndex < totalBits) {
            dark = (finalCw[bitIndex >> 3] >>> (7 - (bitIndex & 7))) & 1;
            bitIndex++;
          }
          grid[r][c] = dark;
        }
      }
    }
  }

  // Evaluate 8 masks & pick lowest penalty
  const maskFn = [
    (r, c) => (r + c) % 2 === 0,
    (r, _) => r % 2 === 0,
    (_, c) => c % 3 === 0,
    (r, c) => (r + c) % 3 === 0,
    (r, c) => (Math.floor(r / 2) + Math.floor(c / 3)) % 2 === 0,
    (r, c) => ((r * c) % 2) + ((r * c) % 3) === 0,
    (r, c) => ((((r * c) % 2) + ((r * c) % 3)) % 2) === 0,
    (r, c) => ((((r + c) % 2) + ((r * c) % 3)) % 2) === 0
  ];

  const writeFormat = (mat, maskId) => {
    // Level M EC format indicator = 00
    const fbits = bchFormatBits(0b00, maskId);
    for (let i = 0; i <= 5; i++) mat[8][i] = (fbits >>> (14 - i)) & 1;
    mat[8][7] = (fbits >>> 8) & 1;
    mat[8][8] = (fbits >>> 7) & 1;
    mat[7][8] = (fbits >>> 6) & 1;
    for (let i = 9; i < 15; i++) mat[14 - i][8] = (fbits >>> (14 - i)) & 1;

    for (let i = 0; i < 8; i++) mat[8][size - 1 - i] = (fbits >>> i) & 1;
    for (let i = 0; i < 7; i++) mat[size - 7 + i][8] = (fbits >>> (14 - i)) & 1;
    mat[size - 8][8] = 1;
  };

  let bestMat = null;
  let bestPenalty = Infinity;
  for (let m = 0; m < 8; m++) {
    const mat = grid.map((row, r) => {
      const copy = row.slice();
      for (let c = 0; c < size; c++) {
        if (!isFunc[r][c] && maskFn[m](r, c)) copy[c] ^= 1;
      }
      return copy;
    });
    writeFormat(mat, m);
    const pen = computePenalty(mat, size);
    if (pen < bestPenalty) {
      bestPenalty = pen;
      bestMat = mat;
    }
  }

  return bestMat;
}

function computePenalty(mat, size) {
  let pen = 0;
  // Rule 1: 5+ same-color in row/col
  for (let r = 0; r < size; r++) {
    let run = 1;
    for (let c = 1; c < size; c++) {
      if (mat[r][c] === mat[r][c - 1]) run++;
      else { if (run >= 5) pen += 3 + (run - 5); run = 1; }
    }
    if (run >= 5) pen += 3 + (run - 5);
  }
  for (let c = 0; c < size; c++) {
    let run = 1;
    for (let r = 1; r < size; r++) {
      if (mat[r][c] === mat[r - 1][c]) run++;
      else { if (run >= 5) pen += 3 + (run - 5); run = 1; }
    }
    if (run >= 5) pen += 3 + (run - 5);
  }
  // Rule 2: 2x2 blocks
  for (let r = 0; r < size - 1; r++) {
    for (let c = 0; c < size - 1; c++) {
      const v = mat[r][c];
      if (v === mat[r][c + 1] && v === mat[r + 1][c] && v === mat[r + 1][c + 1]) pen += 3;
    }
  }
  // Rule 4: balance
  let dark = 0;
  for (let r = 0; r < size; r++) for (let c = 0; c < size; c++) dark += mat[r][c];
  const pct = (dark * 100) / (size * size);
  pen += Math.floor(Math.abs(pct - 50) / 5) * 10;
  return pen;
}

export function buildWifiQrPayload(ssid, password, authentication) {
  const esc = (s) => String(s ?? "").replace(/([\\;,:"])/g, "\\$1");
  const auth = String(authentication || "").toUpperCase();
  const secType = !password || auth.includes("OPEN") ? "nopass"
    : auth.includes("WEP") ? "WEP"
    : "WPA";
  return `WIFI:T:${secType};S:${esc(ssid)};P:${secType === "nopass" ? "" : esc(password)};;`;
}

export function renderQrSvg(text, sizePx = 200) {
  const mat = encodeQrMatrix(text);
  const n = mat.length;
  const qz = 2;
  const total = n + qz * 2;
  let d = "";
  for (let r = 0; r < n; r++) {
    let c = 0;
    while (c < n) {
      if (mat[r][c]) {
        const c0 = c;
        while (c < n && mat[r][c]) c++;
        d += `M${c0 + qz} ${r + qz}h${c - c0}v1h-${c - c0}z`;
      } else {
        c++;
      }
    }
  }
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${sizePx}" height="${sizePx}" viewBox="0 0 ${total} ${total}" shape-rendering="crispEdges"><rect width="${total}" height="${total}" fill="#ffffff"/><path fill="#000000" d="${d}"/></svg>`;
}
