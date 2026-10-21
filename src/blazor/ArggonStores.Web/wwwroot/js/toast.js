// Keeps a toast from covering the focused control (task-toast-responsive-placement).
// When the focused element's box intersects the toast, the toast flips to the
// opposite vertical edge via data-toast-flip; the CSS does the rest.
//
// The toast slides in with a transform, so a measurement taken mid-animation is
// off-screen. We measure the layout box with the transform stripped (offset
// from the transformed rect), and also re-check on animationend, scroll
// (capture) and on the next animation frame after mount.
function intersects(a, b) {
    return a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top;
}

function layoutRect(el) {
    // Subtract the animation's translation (the `transform` property) without
    // touching the element, so the animation is not restarted. The static
    // `translate` centering is a separate property and stays included.
    const rect = el.getBoundingClientRect();
    const t = getComputedStyle(el).transform;
    if (!t || t === 'none') return rect;
    const m = new DOMMatrixReadOnly(t);
    return new DOMRect(rect.left - m.m41, rect.top - m.m42, rect.width, rect.height);
}

// Render in the top layer (manual popover) so a transformed or modal ancestor
// (e.g. the POS payment dialog) can never become the containing block or clip
// the toast; it stays fixed to the viewport. A toast shown after a modal
// <dialog> sits above it in the top layer.
function promote(el) {
    if (typeof el.showPopover !== 'function') return;
    try {
        if (!el.hasAttribute('popover')) el.setAttribute('popover', 'manual');
        if (!el.matches(':popover-open')) el.showPopover();
    } catch { /* unsupported: CSS fixed placement still applies */ }
}

export function avoidFocused(el) {
    if (!el) return null;
    let frame = 0;
    const check = () => {
        if (!el.isConnected) return;
        const focused = document.activeElement;
        if (!focused || focused === document.body || el.contains(focused)) return;
        el.removeAttribute('data-toast-flip');
        if (intersects(layoutRect(el), focused.getBoundingClientRect())) {
            el.setAttribute('data-toast-flip', '');
        }
    };
    const schedule = () => {
        cancelAnimationFrame(frame);
        frame = requestAnimationFrame(check);
    };
    const scrollOpts = { capture: true, passive: true };
    document.addEventListener('focusin', schedule);
    window.addEventListener('resize', schedule);
    window.addEventListener('scroll', schedule, scrollOpts);
    el.addEventListener('animationend', check);
    promote(el);
    // Covers focus that was already on a control before the toast mounted.
    check();
    schedule();
    return {
        dispose: () => {
            cancelAnimationFrame(frame);
            document.removeEventListener('focusin', schedule);
            window.removeEventListener('resize', schedule);
            window.removeEventListener('scroll', schedule, scrollOpts);
            el.removeEventListener('animationend', check);
        }
    };
}

export function dispose(handle) {
    handle?.dispose?.();
}
