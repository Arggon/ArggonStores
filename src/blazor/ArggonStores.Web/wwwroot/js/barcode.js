



let buffer = '';
let lastKeyTime = 0;
let resetTimer = null;
let dotNetRef = null;


let KEY_GAP_MS = 50;


let BUFFER_TIMEOUT_MS = 150;


const MIN_LENGTH = 3;


let leakedChars = 0;


let lastBarcode = null;
let lastAcceptedAt = 0;


const DEFAULT_DUP_COOLDOWN_MS = 1500;
let DUP_COOLDOWN_MS = DEFAULT_DUP_COOLDOWN_MS;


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
    
  }
}


export function startListening(dotNetObjectRef, keyGapMs = 50, bufferTimeoutMs = 150, dupCooldownMs = DEFAULT_DUP_COOLDOWN_MS) {
  dotNetRef = dotNetObjectRef;
  KEY_GAP_MS = keyGapMs;
  BUFFER_TIMEOUT_MS = bufferTimeoutMs;
  DUP_COOLDOWN_MS = dupCooldownMs;
  if (dotNetRef) {
    window.addEventListener('keydown', handleKeyDown, { capture: true });
  }
}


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

  
  if (e.ctrlKey || e.metaKey || e.altKey) return;

  
  if (e.repeat) return;

  if (e.key.length !== 1 && e.key !== 'Enter') return;

  const now = Date.now();

  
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
      
      
      
      
      
      
      
      
      
      
      
      leakedChars++;
    }
    buffer += e.key;
  }
}


function tryDispatch(barcode, now) {
  if (barcode === lastBarcode && now - lastAcceptedAt < DUP_COOLDOWN_MS) return;
  lastBarcode = barcode;
  lastAcceptedAt = now;
  playBeep();
  if (dotNetRef) {
    dotNetRef.invokeMethodAsync('OnBarcodeScanned', barcode).catch(() => {});
  }
}


function revertLeakedChars(e) {
  const target = e.target;
  if (!target || leakedChars <= 0) return;
  if (
    (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA') &&
    typeof target.value === 'string'
  ) {
    const before = target.value;
    target.value = before.slice(0, Math.max(0, before.length - leakedChars));
    
    
    
    
    
    
    if (target.value !== before) {
      target.dispatchEvent(new Event('input', { bubbles: true }));
    }
  }
  leakedChars = 0;
}