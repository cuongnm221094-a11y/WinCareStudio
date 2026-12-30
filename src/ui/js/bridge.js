/**
 * Dual-transport JSON-RPC bridge:
 *  - Inside Windows WebView2: Zero-port IPC via window.chrome.webview.postMessage()
 *  - Inside Preview Server: HTTP POST /api/rpc on 127.0.0.1
 */
const pending = new Map();
const hostListeners = new Map();
let seq = 1;

const isWebView2 = typeof window !== "undefined" && !!(window.chrome && window.chrome.webview);

if (isWebView2) {
  window.chrome.webview.addEventListener("message", (event) => {
    try {
      const msg = typeof event.data === "string" ? JSON.parse(event.data) : event.data;
      if (msg && msg.event) {
        const list = hostListeners.get(msg.event);
        if (list) list.forEach((fn) => fn(msg));
        return;
      }
      if (msg && msg.id && pending.has(msg.id)) {
        const { resolve, reject } = pending.get(msg.id);
        pending.delete(msg.id);
        if (msg.ok) resolve(msg.result);
        else reject(new Error(msg.error || "Unknown IPC error"));
      }
    } catch (err) {
      console.error("WebView2 IPC parse error:", err);
    }
  });
}

export function onHostEvent(eventName, handler) {
  if (!hostListeners.has(eventName)) hostListeners.set(eventName, new Set());
  hostListeners.get(eventName).add(handler);
  return () => hostListeners.get(eventName)?.delete(handler);
}

export async function rpc(method, params = {}) {
  const id = String(seq++);
  const payload = { id, method, params };

  if (isWebView2) {
    const isLongOp = method.startsWith("itpro.install") || method === "itpro.upgradeAll" || method === "rescue.sfcDism" || method === "itpro.exportDrivers" || method.startsWith("drivers.");
    const timeoutMs = isLongOp ? 360_000 : 120_000;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        if (pending.has(id)) {
          pending.delete(id);
          reject(new Error(`RPC timeout for ${method}`));
        }
      }, timeoutMs);

      pending.set(id, {
        resolve: (v) => { clearTimeout(timer); resolve(v); },
        reject: (e) => { clearTimeout(timer); reject(e); }
      });

      window.chrome.webview.postMessage(payload);
    });
  }

  const res = await fetch("/api/rpc", {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload)
  });

  if (!res.ok) {
    throw new Error(`HTTP ${res.status} calling ${method}`);
  }
  const data = await res.json();
  if (!data.ok) {
    throw new Error(data.error || `RPC error on ${method}`);
  }
  return data.result;
}

export function isNativeDesktop() {
  return isWebView2;
}
