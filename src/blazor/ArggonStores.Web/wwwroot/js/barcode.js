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
export function startListening(dotNetObjectRef, keyGapMs = 50, bufferTimeoutMs = 150) {
  dotNetRef = dotNetObjectRef;
  KEY_GAP_MS = keyGapMs;
  BUFFER_TIMEOUT_MS = bufferTimeoutMs;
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
  // Ignore keys while user is typing in editable fields.
  const isEditable =
    e.target.tagName === 'INPUT' ||
    e.target.tagName === 'TEXTAREA' ||
    e.target.isContentEditable;

  if (isEditable) return;

  // Ignore modifier keys, arrow keys, function keys.
  if (e.ctrlKey || e.metaKey || e.altKey) return;
  if (e.key.length !== 1 && e.key !== 'Enter') return;

  const now = Date.now();

  // If the gap since the last key is large, manual typing — reset the buffer.
  if (now - lastKeyTime > KEY_GAP_MS) {
    buffer = '';
  }

  clearTimeout(resetTimer);
  resetTimer = setTimeout(() => {
    buffer = '';
  }, BUFFER_TIMEOUT_MS);

  lastKeyTime = now;

  if (e.key === 'Enter') {
    e.preventDefault();
    if (buffer.length >= MIN_LENGTH) {
      const barcode = buffer;
      buffer = '';
      playBeep();
      if (dotNetRef) {
        dotNetRef.invokeMethodAsync('OnBarcodeScanned', barcode).catch(() => {});
      }
    }
  } else if (e.key.length === 1) {
    buffer += e.key;
  }
}