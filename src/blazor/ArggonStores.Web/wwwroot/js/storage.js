export function getItem(key) { return localStorage.getItem(key); }
export function setItem(key, value) { localStorage.setItem(key, value); }
export function removeItem(key) { localStorage.removeItem(key); }

// Sweep stale guest order tokens (task sweep-stale-guest-order-tokens-from-localstorage):
// tokens for orders the shopper never returns to (abandoned pending payment) would
// otherwise persist forever — removal at consumption only covers revisited orders.
// Envelope entries ({token, createdAt}, ISO-8601) older than maxAgeMs are removed.
// Legacy plain-token entries have no timestamp: they are deliberately left in place
// and are removed by the consumption path instead (terminal payment status), so the
// sweep can never delete a token a returning shopper still needs. Any other
// unparsable payload is left untouched. Returns the removed keys.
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
      // Malformed JSON: not an envelope, keep consumption-only semantics.
    }
    if (stale) {
      localStorage.removeItem(key);
      removed.push(key);
    }
  }
  return removed;
}
