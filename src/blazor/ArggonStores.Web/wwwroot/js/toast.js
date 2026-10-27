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
// Set when the pointer leaves the document or the window blurs. Chromium keeps
// :hover and elementFromPoint still hits the toast after a blur, so until a new
// real pointer event arrives no pointer-based check may report a hold (QA on #713
// at 2811e0ab: blur/leave re-held through the fallback/focusout re-check).
let pointerGone = false;
const pointerSeen = (e) => {
    if (e.pointerType === 'touch') return;
    lastPointer = { x: e.clientX, y: e.clientY };
    pointerGone = false;
};
const pointerLost = () => { lastPointer = null; pointerGone = true; };
document.addEventListener('pointermove', pointerSeen, { capture: true, passive: true });
document.addEventListener('pointerover', pointerSeen, { capture: true, passive: true });
document.addEventListener('pointerleave', pointerLost, { passive: true });
document.documentElement.addEventListener('mouseout', (e) => { if (!e.relatedTarget) pointerLost(); });
window.addEventListener('blur', pointerLost);

export function setLastPointer(x, y) { lastPointer = { x, y }; pointerGone = false; } // test/diagnostic hook

/** True when the pointer is over the toast or focus is inside it. */
export function isHeld(el) {
    if (!el || !el.isConnected) return false;
    if (el.contains(document.activeElement)) return true;
    if (pointerGone) return false;
    if (el.matches(':hover')) return true;
    if (!lastPointer) return false;
    const hit = document.elementFromPoint(lastPointer.x, lastPointer.y);
    if (hit && el.contains(hit)) return true;
    const r = layoutRect(el);
    return lastPointer.x >= r.left && lastPointer.x <= r.right && lastPointer.y >= r.top && lastPointer.y <= r.bottom;
}

// Shared pointer hit-test (focus ignored): :hover, or a hit-test of the last
// pointer position. False after a blur/leave until a new real pointer event
// (pointerGone). avoidFocused uses this directly: during a hover the window has
// focus anyway, and a flip must never move the toast out from under the pointer.
function pointerOverNow(el) {
    if (!el || !el.isConnected || pointerGone) return false;
    if (el.matches(':hover')) return true;
    if (!lastPointer) return false;
    const hit = document.elementFromPoint(lastPointer.x, lastPointer.y);
    return !!(hit && el.contains(hit));
}

/**
 * Pointer-only hold check (focus ignored): pointerOverNow, and additionally only
 * while the window has focus (Chromium keeps :hover after a blur). Used when focus
 * leaves a toast whose pointer hold was never confirmed, and before the 10s
 * fallback releases.
 */
export function isPointerOver(el) {
    return document.hasFocus() && pointerOverNow(el);
}

const nextFrame = () => new Promise(res => requestAnimationFrame(() => res()));

/**
 * Mount check for a start-paused toast (Designer P2 on #713): the entrance
 * animation moves the box, so a false isHeld mid-animation is re-checked on
 * animationend (or after two frames, capped at 1s) before the hold is released.
 */
export async function isHeldAfterEntrance(el) {
    if (isHeld(el)) return true;
    if (!el || !el.isConnected) return false;
    // Only wait while an entrance animation is actually running or pending
    // (Reviewer nit on #713 round 6). A just-mounted toast may not have created its
    // animation yet, so after two frames look once more before giving up.
    const animating = () => typeof el.getAnimations === 'function'
        && el.getAnimations().some(a => a.pending || a.playState === 'running');
    if (!animating()) {
        await nextFrame();
        await nextFrame();
    }
    if (el.isConnected && animating()) {
        await new Promise(res => {
            const done = () => { el.removeEventListener('animationend', done); clearTimeout(t); res(); };
            const t = setTimeout(done, 1000);
            el.addEventListener('animationend', done);
        });
    }
    return isHeld(el);
}

/**
 * Lifetime watcher: a window blur or the pointer leaving the document always
 * releases the pointer hold (confirmed or not) and resumes the timer, whatever
 * :hover or the last pointer position say. A real pointer event over the toast
 * holds it again.
 */
export function watchLeave(el, dotnetRef) {
    if (!el || !dotnetRef) return null;
    const notify = () => { pointerLost(); dotnetRef.invokeMethodAsync('PointerLeftWindow').catch(() => { }); };
    const onOut = (e) => { if (!e.relatedTarget) notify(); };
    document.addEventListener('pointerleave', notify);
    document.documentElement.addEventListener('mouseout', onOut);
    window.addEventListener('blur', notify);
    return {
        dispose: () => {
            document.removeEventListener('pointerleave', notify);
            document.documentElement.removeEventListener('mouseout', onOut);
            window.removeEventListener('blur', notify);
        }
    };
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
        // Keep watching even when over the toast: Firefox/Safari (and synthetic
        // moves) may never deliver mouseenter, and the watch must still see a
        // later move off, leave or blur. A real mouseenter disposes it from .NET.
        if (!isHeld(el)) release();
    };
    const onOut = (e) => { if (!e.relatedTarget) { pointerLost(); release(); } };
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
    if (!document.hasFocus()) { pointerLost(); release(); }
    return { dispose: stop };
}

// True when something other than this toast should get Esc: an open popover
// (native :popover-open or [data-popover-open]) or dialog that is not a toast,
// or a focused widget that reports an expanded popup (combobox, menu button).
export function otherEscOwner(el, focused) {
    const isOther = n => n !== el && !n.closest('.toast-placement') && !n.contains(el) && n.getClientRects().length > 0;
    let popovers = [];
    try { popovers = [...document.querySelectorAll(':popover-open')]; } catch { /* no :popover-open support */ }
    const open = [
        ...popovers,
        ...document.querySelectorAll('dialog[open], [role="dialog"]:not([hidden]), [role="alertdialog"]:not([hidden]), [role="menu"]:not([hidden]), [role="listbox"]:not([hidden]), [data-popover-open]'),
    ];
    if (open.some(isOther)) return true;
    const expanded = focused instanceof Element ? focused.closest('[aria-expanded="true"]') : null;
    return !!(expanded && !expanded.closest('.toast-placement'));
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
        // Never move a toast out from under a pointer that is holding it: the flip
        // (and its restarted animation) made Chromium fire mouseleave ~17ms after
        // keyboard focus moved to another control, dropping a real hover hold
        // (Designer P2 on #713 round 5). The focused control may stay covered while
        // the user deliberately hovers the toast; leaving the toast, the document or
        // the window re-checks (see the listeners below).
        if (pointerOverNow(el)) return;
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
    // The flip is skipped while the pointer holds the toast, so re-check once the
    // pointer leaves it, the document or the window (Designer P1 on #713 round 6,
    // WCAG 2.4.11: the focused control stayed covered until dismissal). The module
    // pointerLost listeners run first, so pointerOverNow is already false here.
    const onDocOut = (e) => { if (!e.relatedTarget) schedule(); };
    el.addEventListener('mouseleave', schedule);
    el.addEventListener('pointerleave', schedule);
    document.addEventListener('pointerleave', schedule);
    document.documentElement.addEventListener('mouseout', onDocOut);
    window.addEventListener('blur', schedule);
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
            el.removeEventListener('mouseleave', schedule);
            el.removeEventListener('pointerleave', schedule);
            document.removeEventListener('pointerleave', schedule);
            document.documentElement.removeEventListener('mouseout', onDocOut);
            window.removeEventListener('blur', schedule);
            restoreFocus();
        }
    };
}

// #874: keyboard access. Toasts render in the top layer from wherever their host
// sits in the DOM, so in Tab order the close button can be many stops away from
// the control that triggered the toast (6-15 on StoreSettings). Without stealing
// focus (the error is still announced through role=alert):
// - Esc closes the newest toast when focus is inside it, or when no other open
//   popover, dialog or expanded widget can handle Esc (otherEscOwner); otherwise
//   the event is left untouched for that owner.
// - For error/warning toasts, Tab from the control focused when the toast
//   appeared moves to the close button; Tab from the close button continues
//   after that control and Shift+Tab goes back to it.
const keyStack = [];
const FOCUSABLE = 'button:not([disabled]), a[href], input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

function visibleFocusables() {
    return [...document.querySelectorAll(FOCUSABLE)].filter(n => !n.closest('.toast-placement') && n.getClientRects().length > 0);
}

export function watchKeys(el, dotnetRef, urgent) {
    if (!el || !dotnetRef) return null;
    const trigger = focusTarget(el);
    const entry = { el };
    keyStack.push(entry);
    const closeBtn = () => el.querySelector('.toast-close');
    const leaving = () => !el.isConnected || el.classList.contains('animate-toast-out');
    const onKey = (e) => {
        if (keyStack[keyStack.length - 1] !== entry || leaving() || e.defaultPrevented) return;
        const focused = document.activeElement;
        const inToast = el.contains(focused);
        if (e.key === 'Escape') {
            // Focus outside the toast: leave Esc alone (no preventDefault, no
            // stopPropagation) whenever another open popover, dialog or expanded
            // widget can handle it (Reviewer on #899: the toast swallowed Esc for
            // non-modal popovers).
            if (!inToast && otherEscOwner(el, focused)) return;
            e.preventDefault();
            e.stopPropagation();
            if (inToast) {
                const back = trigger && trigger.isConnected ? trigger : (lastPressed && lastPressed.isConnected ? lastPressed : null);
                back?.focus?.({ preventScroll: true });
            }
            dotnetRef.invokeMethodAsync('CloseFromEscape').catch(() => { });
            return;
        }
        if (e.key !== 'Tab' || !urgent || e.altKey || e.ctrlKey || e.metaKey) return;
        const btn = closeBtn();
        if (!btn) return;
        if (!e.shiftKey && trigger && focused === trigger) {
            e.preventDefault();
            btn.focus();
        } else if (focused === btn && trigger && trigger.isConnected) {
            e.preventDefault();
            if (e.shiftKey) { trigger.focus(); return; }
            const list = visibleFocusables();
            const next = list[list.indexOf(trigger) + 1];
            (next || trigger).focus();
        }
    };
    document.addEventListener('keydown', onKey, true);
    return {
        dispose: () => {
            document.removeEventListener('keydown', onKey, true);
            const i = keyStack.indexOf(entry);
            if (i >= 0) keyStack.splice(i, 1);
        }
    };
}

export function dispose(handle) {
    handle?.dispose?.();
}
