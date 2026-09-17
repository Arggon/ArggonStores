// Dialog helpers for the ModalSheet primitive (Components/UI/ModalSheet.razor).
// A presented dialog (bottom sheet on phones, centered dialog on md+) follows
// the ARIA APG dialog pattern: Tab is cycled within the dialog, and the
// background page cannot scroll while a dialog is open. Blazor has no native
// focus trap, so the trap lives here and is driven via JS interop.

const FOCUSABLE_SELECTOR = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(', ');

let scrollLockCount = 0;

function getFocusable(root) {
  return Array.from(root.querySelectorAll(FOCUSABLE_SELECTOR)).filter(
    (el) => el.offsetParent !== null || el === document.activeElement,
  );
}

/**
 * Make Tab cycle inside the dialog and lock background scrolling.
 * Idempotent: activating an already-active dialog is a no-op.
 */
export function activateDialog(element) {
  if (!element || element.__dialogActive) {
    return;
  }
  element.__dialogActive = true;

  element.__dialogTrap = (e) => {
    if (e.key !== 'Tab') {
      return;
    }
    const focusables = getFocusable(element);
    if (focusables.length === 0) {
      return;
    }
    const first = focusables[0];
    const last = focusables[focusables.length - 1];
    if (e.shiftKey && document.activeElement === first) {
      e.preventDefault();
      last.focus();
    } else if (!e.shiftKey && document.activeElement === last) {
      e.preventDefault();
      first.focus();
    }
  };
  element.addEventListener('keydown', element.__dialogTrap);

  scrollLockCount += 1;
  document.body.style.overflow = 'hidden';
}

/**
 * Release the focus trap and unlock background scrolling.
 * Safe to call when the dialog was never activated (e.g. disposal races).
 */
export function deactivateDialog(element) {
  if (!element || !element.__dialogActive) {
    return;
  }
  element.__dialogActive = false;

  if (element.__dialogTrap) {
    element.removeEventListener('keydown', element.__dialogTrap);
    delete element.__dialogTrap;
  }

  scrollLockCount = Math.max(0, scrollLockCount - 1);
  if (scrollLockCount === 0) {
    document.body.style.overflow = '';
  }
}
