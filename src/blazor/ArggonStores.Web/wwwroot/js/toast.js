// Keeps a toast from covering the focused control (task-toast-responsive-placement).
// When the focused element's box intersects the toast, the toast flips to the
// opposite vertical edge via data-toast-flip; the CSS does the rest.
function intersects(a, b) {
    return a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top;
}

export function avoidFocused(el) {
    if (!el) return null;
    const check = () => {
        const focused = document.activeElement;
        if (!focused || focused === document.body || el.contains(focused)) return;
        el.removeAttribute('data-toast-flip');
        if (intersects(el.getBoundingClientRect(), focused.getBoundingClientRect())) {
            el.setAttribute('data-toast-flip', '');
        }
    };
    document.addEventListener('focusin', check);
    window.addEventListener('resize', check);
    check();
    return {
        dispose: () => {
            document.removeEventListener('focusin', check);
            window.removeEventListener('resize', check);
        }
    };
}

export function dispose(handle) {
    handle?.dispose?.();
}
