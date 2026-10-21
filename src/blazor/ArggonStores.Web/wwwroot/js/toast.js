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

// Last control the user pressed or focused outside any toast. Fallback target
// for the overlap check when focus has dropped to <body> (e.g. a button that
// was disabled while saving), and the focus-restore target when a toast that
// held focus goes away.
let lastPressed = null;
const remember = (e) => {
    const t = e.target;
    if (t instanceof Element && !t.closest('.toast-placement')) {
        // Only focusable controls: a click on plain text must not become a
        // focus-restore target (Designer P3 on #713).
        const focusable = t.closest('button, a[href], input, select, textarea, [tabindex]:not([tabindex="-1"]), [role="switch"]');
        if (focusable) lastPressed = focusable;
    }
};
document.addEventListener('pointerdown', remember, { capture: true, passive: true });
document.addEventListener('focusin', remember, { capture: true });

function isLost(node) {
    return !node || node === document.body || !node.isConnected;
}

export function focusTarget(el) {
    const focused = document.activeElement;
    if (!isLost(focused) && !(el && el.contains(focused))) return focused;
    return lastPressed && lastPressed.isConnected ? lastPressed : null;
}

// An element taller than half the viewport (e.g. a dialog container holding
// initial focus) cannot be avoided by flipping; leave the toast where it is.
export function isTooTallToAvoid(rect, viewportHeight) {
    return rect.height > viewportHeight / 2;
}

// Last pointer position. A new toast mounted under a stationary pointer gets no
// mouseenter and may not match :hover yet, so isHeld also hit-tests this point.
let lastPointer = null;
document.addEventListener('pointermove', (e) => {
    if (e.pointerType !== 'touch') lastPointer = { x: e.clientX, y: e.clientY };
}, { capture: true, passive: true });
document.addEventListener('pointerleave', () => { lastPointer = null; }, { passive: true });
// A blurred window gets no pointer events, so the last position goes stale.
window.addEventListener('blur', () => { lastPointer = null; });

export function setLastPointer(x, y) { lastPointer = { x, y }; } // test/diagnostic hook

/** True when the pointer is over the toast or focus is inside it. */
export function isHeld(el) {
    if (!el || !el.isConnected) return false;
    if (el.contains(document.activeElement) || el.matches(':hover')) return true;
    if (!lastPointer) return false;
    const hit = document.elementFromPoint(lastPointer.x, lastPointer.y);
    if (hit && el.contains(hit)) return true;
    const r = layoutRect(el);
    return lastPointer.x >= r.left && lastPointer.x <= r.right && lastPointer.y >= r.top && lastPointer.y <= r.bottom;
}

/**
 * Pointer-only hold check (focus ignored): :hover, or a hit-test of the last
 * pointer position while the window has focus. Used when focus leaves a toast
 * whose pointer hold was never confirmed, and before the 10s fallback releases.
 */
export function isPointerOver(el) {
    if (!el || !el.isConnected) return false;
    if (el.matches(':hover')) return true;
    if (!lastPointer || !document.hasFocus()) return false;
    const hit = document.elementFromPoint(lastPointer.x, lastPointer.y);
    return !!(hit && el.contains(hit));
}

// A start-paused toast mounted under a stationary pointer never gets mouseenter,
// so it never gets mouseleave either (QA on #713 at ed5931cc). Until the hold is
// confirmed by a real hover/focus, re-hit-test on the first pointer move anywhere
// and release when the pointer has left the page or window.
export function watchHold(el, dotnetRef) {
    if (!el || !dotnetRef) return null;
    let done = false;
    const opts = { capture: true, passive: true };
    const release = () => {
        if (done) return;
        stop();
        dotnetRef.invokeMethodAsync('ReleaseStartHold').catch(() => { });
    };
    const onMove = (e) => {
        if (e.pointerType === 'touch') return;
        lastPointer = { x: e.clientX, y: e.clientY };
        // A move over the toast fires a real mouseenter, which confirms the hold.
        if (!isHeld(el)) release(); else stop();
    };
    const onOut = (e) => { if (!e.relatedTarget) { lastPointer = null; release(); } };
    function stop() {
        done = true;
        document.removeEventListener('pointermove', onMove, opts);
        document.removeEventListener('pointerleave', release);
        document.documentElement.removeEventListener('mouseout', onOut);
        window.removeEventListener('blur', release);
    }
    document.addEventListener('pointermove', onMove, opts);
    document.addEventListener('pointerleave', release);
    document.documentElement.addEventListener('mouseout', onOut);
    window.addEventListener('blur', release);
    // The window may have blurred between the mount isHeld check and this call
    // (possible cause of QA's 390/200% window-blur flake); no blur event would follow.
    if (!document.hasFocus()) { lastPointer = null; release(); }
    return { dispose: stop };
}

function openModal() {
    const dialogs = [...document.querySelectorAll('dialog[open], [role="dialog"][aria-modal="true"], [role="alertdialog"][aria-modal="true"]')]
        .filter(d => d.isConnected && d.getClientRects().length > 0);
    return dialogs.length ? dialogs[dialogs.length - 1] : null;
}

// After a toast goes away, put focus back where the user was. If an open modal
// dialog exists, focus must stay inside it (QA on #712: POS payment dialog).
export function restoreFocus() {
    const focused = document.activeElement;
    const modal = openModal();
    const lost = isLost(focused) || !!focused.closest?.('.toast-placement');
    const escaped = modal && focused && !modal.contains(focused);
    if (!lost && !escaped) return;
    let target = lastPressed && lastPressed.isConnected ? lastPressed : null;
    if (modal && (!target || !modal.contains(target))) {
        target = modal.querySelector('[autofocus], button:not([disabled]), [href], input:not([disabled]), select, textarea, [tabindex]:not([tabindex="-1"])') || modal;
        if (target === modal && !modal.hasAttribute('tabindex')) modal.setAttribute('tabindex', '-1');
    }
    target?.focus?.({ preventScroll: true });
}

export function avoidFocused(el) {
    if (!el) return null;
    let frame = 0;
    const check = () => {
        if (!el.isConnected) return;
        const focused = focusTarget(el);
        if (!focused || el.contains(focused)) return;
        el.removeAttribute('data-toast-flip');
        const target = focused.getBoundingClientRect();
        if (isTooTallToAvoid(target, window.innerHeight)) return;
        if (intersects(layoutRect(el), target)) {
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
            restoreFocus();
        }
    };
}

export function dispose(handle) {
    handle?.dispose?.();
}
