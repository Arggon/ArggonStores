







function intersects(a, b) {
    return a.left < b.right && a.right > b.left && a.top < b.bottom && a.bottom > b.top;
}

function layoutRect(el) {
    
    
    
    const rect = el.getBoundingClientRect();
    const t = getComputedStyle(el).transform;
    if (!t || t === 'none') return rect;
    const m = new DOMMatrixReadOnly(t);
    return new DOMRect(rect.left - m.m41, rect.top - m.m42, rect.width, rect.height);
}





function promote(el) {
    if (typeof el.showPopover !== 'function') return;
    try {
        if (!el.hasAttribute('popover')) el.setAttribute('popover', 'manual');
        if (!el.matches(':popover-open')) el.showPopover();
    } catch {  }
}





let lastPressed = null;
const remember = (e) => {
    const t = e.target;
    if (t instanceof Element && !t.closest('.toast-placement')) {
        
        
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



export function isTooTallToAvoid(rect, viewportHeight) {
    return rect.height > viewportHeight / 2;
}



let lastPointer = null;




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

export function setLastPointer(x, y) { lastPointer = { x, y }; pointerGone = false; } 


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





function pointerOverNow(el) {
    if (!el || !el.isConnected || pointerGone) return false;
    if (el.matches(':hover')) return true;
    if (!lastPointer) return false;
    const hit = document.elementFromPoint(lastPointer.x, lastPointer.y);
    return !!(hit && el.contains(hit));
}







export function isPointerOver(el) {
    return document.hasFocus() && pointerOverNow(el);
}

const nextFrame = () => new Promise(res => requestAnimationFrame(() => res()));






export async function isHeldAfterEntrance(el) {
    if (isHeld(el)) return true;
    if (!el || !el.isConnected) return false;
    
    
    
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
    
    
    if (!document.hasFocus()) { pointerLost(); release(); }
    return { dispose: stop };
}




export function otherEscOwner(el, focused) {
    const isOther = n => n !== el && !n.closest('.toast-placement') && !n.contains(el) && n.getClientRects().length > 0;
    let popovers = [];
    try { popovers = [...document.querySelectorAll(':popover-open')]; } catch {  }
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
    
    
    
    
    const onDocOut = (e) => { if (!e.relatedTarget) schedule(); };
    el.addEventListener('mouseleave', schedule);
    el.addEventListener('pointerleave', schedule);
    document.addEventListener('pointerleave', schedule);
    document.documentElement.addEventListener('mouseout', onDocOut);
    window.addEventListener('blur', schedule);
    promote(el);
    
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
