export function getItem(key) { return localStorage.getItem(key); }
export function setItem(key, value) { localStorage.setItem(key, value); }
export function removeItem(key) { localStorage.removeItem(key); }









export function sweepStaleOrderTokens(maxAgeMs) {
  const now = Date.now();
  const removed = [];
  for (let i = localStorage.length - 1; i >= 0; i--) {
    const key = localStorage.key(i);
    if (!key || !key.startsWith('order_token_')) continue;
    let stale = false;
    try {
      const raw = localStorage.getItem(key);
      if (raw) {
        const envelope = JSON.parse(raw);
        if (envelope && typeof envelope.createdAt === 'string') {
          const created = Date.parse(envelope.createdAt);
          stale = Number.isFinite(created) && now - created > maxAgeMs;
        }
      }
    } catch {
      
    }
    if (stale) {
      localStorage.removeItem(key);
      removed.push(key);
    }
  }
  return removed;
}
