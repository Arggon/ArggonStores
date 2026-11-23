





const registrations = new Map();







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





export function unregister(root) {
  const handler = registrations.get(root);
  if (handler) {
    document.removeEventListener('pointerdown', handler, true);
    registrations.delete(root);
  }
}
