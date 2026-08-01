// Keyboard shortcuts for Blazor WASM POS.
// Handles navigation and quick actions via keyboard.
// Physical barcode scanners are handled in barcode.js — this module
// only deals with explicit keyboard shortcuts (Ctrl, Arrow, Delete, Escape).
// Uses non-capture phase so Blazor @onkeydown fires first.

let dotNetRef = null;
let keydownHandler = null;

export function startListening(dotNetObjectRef) {
  dotNetRef = dotNetObjectRef;
  if (dotNetRef) {
    keydownHandler = (e) => handleKeyDown(e);
    window.addEventListener('keydown', keydownHandler, { capture: false });
  }
}

/** Focus a DOM element by ID. */
export function focusElement(id) {
  document.getElementById(id)?.focus();
}

/** Click a DOM element by ID. */
export function clickElement(id) {
  document.getElementById(id)?.click();
}

export function stopListening() {
  if (keydownHandler) {
    window.removeEventListener('keydown', keydownHandler, { capture: false });
    keydownHandler = null;
  }
  dotNetRef = null;
}

function handleKeyDown(e) {
  const isEditable =
    e.target.tagName === 'INPUT' ||
    e.target.tagName === 'TEXTAREA' ||
    e.target.isContentEditable;

  // Ctrl/Meta shortcuts
  if (e.ctrlKey || e.metaKey) {
    const key = e.key.toLowerCase();

    // Ctrl+Shift+1..9 for frequent products (Ctrl+number conflicts with browser tabs)
    // Use e.code (Digit1-Digit9) instead of e.key to avoid Shift-modified values
    if (e.shiftKey && e.code.startsWith('Digit')) {
      const num = parseInt(e.code.slice(5));
      if (num >= 1 && num <= 9) {
        e.preventDefault();
        if (dotNetRef) dotNetRef.invokeMethodAsync('OnCtrlNumber', num).catch(() => {});
        return;
      }
    }

    // Other Ctrl shortcuts are blocked in editable fields to avoid conflicts
    if (isEditable) return;

    if (key === 'k') {
      e.preventDefault();
      focusElement('pos-product-search');
      return;
    }
    if (key === 'p') {
      e.preventDefault();
      clickElement('pos-pay-now');
      return;
    }
    if (key === 'l') {
      e.preventDefault();
      clickElement('pos-clear-cart');
      return;
    }
  }

  // Escape always fires — even in editable fields, modals depend on this
  if (e.key === 'Escape') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnEscape').catch(() => {});
    return;
  }

  // Navigation keys (non-editable only — barcode.js handles non-editable keydown for buffering)
  if (isEditable) return;
  if (e.ctrlKey || e.metaKey || e.altKey) return;

  if (e.key === 'ArrowUp') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnArrowUp').catch(() => {});
    return;
  }
  if (e.key === 'ArrowDown') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnArrowDown').catch(() => {});
    return;
  }
  if (e.key === 'Delete' || e.key === 'Backspace') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnDelete').catch(() => {});
    return;
  }
}
