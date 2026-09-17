// Select-on-focus helper for POS modals.
// Replaces the legacy inline onfocus="this.select()" attribute, which the
// production CSP (script-src 'self', no 'unsafe-inline') blocks.

/**
 * Selects the full text of an input/textarea element.
 * @param {HTMLInputElement|HTMLTextAreaElement} element - element to select.
 */
export function selectText(element) {
  if (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement) {
    element.select();
  }
}
