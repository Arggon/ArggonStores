// Barcode scanner hook for Blazor WASM POS.
// Physical barcode scanners send rapid keypresses (no gap between characters).
// We buffer keystrokes and fire when Enter is received after rapid input.

let buffer = '';
let lastKeyTime = 0;
let resetTimer = null;
let dotNetRef = null;

/** Minimum interval (ms) between keystrokes that indicates manual typing. */
let KEY_GAP_MS = 50;

/** How long to wait before flushing the buffer on silence. */
let BUFFER_TIMEOUT_MS = 150;

/** Minimum barcode length to be accepted. */
const MIN_LENGTH = 3;

/** Chars of an in-field burst that reached the field before the scan's terminating Enter (D4 best-effort revert: the whole burst). */
let leakedChars = 0;

// Duplicate scan suppression state (D1).
let lastBarcode = null;
let lastAcceptedAt = 0;

/** Cooldown (ms) during which an identical barcode is discarded. */
const DEFAULT_DUP_COOLDOWN_MS = 1500;
let DUP_COOLDOWN_MS = DEFAULT_DUP_COOLDOWN_MS;

/** Play a short beep sound using Web Audio API. */
function playBeep() {
  try {
    const ctx = new (window.AudioContext || window.webkitAudioContext)();
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.connect(gain);
    gain.connect(ctx.destination);
    osc.frequency.value = 880;
    gain.gain.value = 0.15;
    osc.start();
    gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.12);
    osc.stop(ctx.currentTime + 0.12);
    setTimeout(() => ctx.close(), 150);
  } catch (_) {
    // Web Audio not available — silently ignore
  }
}

/** Start listening for barcode scan events. */
export function startListening(dotNetObjectRef, keyGapMs = 50, bufferTimeoutMs = 150, dupCooldownMs = DEFAULT_DUP_COOLDOWN_MS) {
  dotNetRef = dotNetObjectRef;
  KEY_GAP_MS = keyGapMs;
  BUFFER_TIMEOUT_MS = bufferTimeoutMs;
  DUP_COOLDOWN_MS = dupCooldownMs;
  if (dotNetRef) {
    window.addEventListener('keydown', handleKeyDown, { capture: true });
  }
}

/** Stop listening and clean up. */
export function stopListening() {
  window.removeEventListener('keydown', handleKeyDown, { capture: true });
  buffer = '';
  clearTimeout(resetTimer);
  dotNetRef = null;
}

function handleKeyDown(e) {
  const isEditable =
    e.target.tagName === 'INPUT' ||
    e.target.tagName === 'TEXTAREA' ||
    e.target.isContentEditable;

  // Ignore modifier keys, arrow keys, function keys.
  if (e.ctrlKey || e.metaKey || e.altKey) return;

  // Ignore OS auto-repeat of a held key (~30 ms cadence mimics scanner timing).
  if (e.repeat) return;

  if (e.key.length !== 1 && e.key !== 'Enter') return;

  const now = Date.now();

  // If the gap since the last key is large, manual typing — reset the burst.
  if (now - lastKeyTime > KEY_GAP_MS) {
    buffer = '';
    leakedChars = 0;
  }

  clearTimeout(resetTimer);
  resetTimer = setTimeout(() => {
    buffer = '';
    leakedChars = 0;
  }, BUFFER_TIMEOUT_MS);

  lastKeyTime = now;

  if (e.key === 'Enter') {
    // Rule (bug-app-enter-key-activation-blocked): Enter belongs to the browser
    // unless a valid scanner burst is buffered. The keydown default action is
    // what activates a focused button/link, so swallowing Enter without a scan
    // breaks keyboard activation in the POS and Manager layouts; a burst's
    // Enter still commits the scan and deliberately does NOT activate the
    // focused control. Outside a burst, Enter keeps its normal behavior inside
    // and outside editable elements alike (D4: only swallow a valid scan).
    if (buffer.length >= MIN_LENGTH) {
      e.preventDefault();
      tryDispatch(buffer, now);
      if (isEditable) revertLeakedChars(e);
    }
    buffer = '';
    leakedChars = 0;
    return;
  } else if (e.key.length === 1) {
    if (isEditable) {
      // D4 (reworked by task-pos-input-edge-polish I2): burst characters are never
      // suppressed with preventDefault. Suppression is irreversible, and the old
      // rule (stop inserting from the 3rd rapid character on) destroyed the tail of
      // any human typing run that crossed KEY_GAP_MS for two consecutive keys: the
      // keydowns kept arriving but the input events never fired, so the field — and
      // the debounced search — kept only the truncated prefix (the QA fast-typing
      // swallow). Every burst character in an editable field is counted as leaked
      // instead; a valid scan reverts the WHOLE burst on its terminating Enter
      // (best-effort revert + input re-dispatch below), and a burst abandoned
      // without Enter simply stays as the text the user typed. No keystroke is
      // ever lost.
      leakedChars++;
    }
    buffer += e.key;
  }
}

/** Dispatch a buffered barcode honoring duplicate suppression (D1). */
function tryDispatch(barcode, now) {
  if (barcode === lastBarcode && now - lastAcceptedAt < DUP_COOLDOWN_MS) return;
  lastBarcode = barcode;
  lastAcceptedAt = now;
  playBeep();
  if (dotNetRef) {
    dotNetRef.invokeMethodAsync('OnBarcodeScanned', barcode).catch(() => {});
  }
}

/** Best-effort removal of the burst chars that entered an editable field before the scan's terminating Enter (D4: the whole burst, task-pos-input-edge-polish I2). */
function revertLeakedChars(e) {
  const target = e.target;
  if (!target || leakedChars <= 0) return;
  if (
    (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA') &&
    typeof target.value === 'string'
  ) {
    const before = target.value;
    target.value = before.slice(0, Math.max(0, before.length - leakedChars));
    // The revert changes the field outside the framework's event pipeline: a
    // .NET-bound model (the POS search term and its results dropdown) would keep
    // the leaked prefix and render stale results over the cart. Re-dispatch the
    // input event so the owning component re-reads the reverted value; this also
    // covers bursts the duplicate-suppression window discards, which never reach
    // .NET at all.
    if (target.value !== before) {
      target.dispatchEvent(new Event('input', { bubbles: true }));
    }
  }
  leakedChars = 0;
}