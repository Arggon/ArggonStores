// Outside-pointer helper (task-pos-search-suggestions-dismiss, spec product-search-084).
// Replaces a transparent full-screen dismiss overlay, which swallowed the first
// click on whatever sat under it. A capture-phase document pointerdown listener
// observes the press WITHOUT preventing or stopping it, so the click still
// reaches its real target; presses inside the registered root are ignored.

const registrations = new Map();

/**
 * Starts notifying dotNetRef.OnOutsidePointerDown() on every pointerdown outside root.
 * Idempotent per root: re-registering replaces the previous listener.
 * @param {HTMLElement} root - element whose subtree counts as "inside".
 * @param {any} dotNetRef - DotNetObjectReference with an [JSInvokable] OnOutsidePointerDown.
 */
export function register(root, dotNetRef) {
  unregister(root);
  if (!root) return;
  const handler = (e) => {
    if (e.target instanceof Node && root.contains(e.target)) return;
    dotNetRef.invokeMethodAsync('OnOutsidePointerDown').catch(() => { });
  };
  document.addEventListener('pointerdown', handler, true);
  registrations.set(root, handler);
}

/**
 * Stops the listener registered for root (no-op when none).
 * @param {HTMLElement} root
 */
export function unregister(root) {
  const handler = registrations.get(root);
  if (handler) {
    document.removeEventListener('pointerdown', handler, true);
    registrations.delete(root);
  }
}
