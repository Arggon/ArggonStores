// Dialog helpers for the ModalSheet/ModalDialog primitives
// (Components/UI/ModalSheet.razor, Components/UI/ModalDialog.razor).
// A presented dialog (bottom sheet on phones, centered dialog on md+) follows
// the ARIA APG dialog pattern: Tab is cycled within the dialog, focus moves into
// it on open and returns to the trigger on close, and the background page cannot
// scroll while a dialog is open. Blazor has no native focus trap, so the trap
// lives here and is driven via JS interop.

const FOCUSABLE_SELECTOR = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(', ');

let scrollLockCount = 0;

// Last element focused outside any dialog: the trigger to return focus to when a
// dialog closes. Tracked from module evaluation (index.html loads this module
// with the app shell) because a hosted form may move focus to its primary input
// before the dialog activates — by then document.activeElement already points
// inside the panel. See the focus-return regression in
// bug-hand-rolled-dialogs-missing-semantics.
let lastFocusOutsideDialog = null;

if (typeof document !== 'undefined') {
  document.addEventListener(
    'focusin',
    (event) => {
      const target = event.target;
      if (target instanceof HTMLElement && !target.closest('[role="dialog"]')) {
        lastFocusOutsideDialog = target;
      }
    },
    true,
  );
}

function getFocusable(root) {
  return Array.from(root.querySelectorAll(FOCUSABLE_SELECTOR)).filter(
    (el) => el.offsetParent !== null || el === document.activeElement,
  );
}

/**
 * Make Tab cycle inside the dialog, move focus into it, lock background
 * scrolling and remember the trigger so focus can be returned on close.
 * Also closes the dialog on document-level Escape: the in-panel keydown handler
 * only fires when focus is inside the panel, and focus can legitimately rest on
 * the body (bug-storefront-crash-on-weight-entry-and-checkout smoke finding).
 * Idempotent: activating an already-active dialog is a no-op.
 */
export function activateDialog(element, dotNetRef) {
  if (!element || element.__dialogActive) {
    return;
  }
  element.__dialogActive = true;

  // Focus return (ARIA APG dialog pattern): remember the element that opened the
  // dialog so deactivateDialog can restore it. Prefer the focused element, but a
  // hosted form may have already focused its primary input by activation time —
  // fall back to the last focus seen outside any dialog (the trigger).
  const active = document.activeElement;
  const captured =
    active instanceof HTMLElement && !element.contains(active) ? active : lastFocusOutsideDialog;
  element.__dialogReturnFocus = captured instanceof HTMLElement && !element.contains(captured)
    ? captured
    : null;

  element.__dialogTrap = (e) => {
    if (e.key !== 'Tab') {
      return;
    }
    const focusables = getFocusable(element);
    if (focusables.length === 0) {
      // Nothing tabbable inside: keep focus on the panel instead of escaping.
      e.preventDefault();
      element.focus({ preventScroll: true });
      return;
    }
    const first = focusables[0];
    const last = focusables[focusables.length - 1];
    const current = document.activeElement;
    if (current === element || !element.contains(current)) {
      // The panel itself (or an element outside it) holds focus: Tab enters the
      // dialog at the right end instead of walking into the background.
      e.preventDefault();
      (e.shiftKey ? last : first).focus();
    } else if (e.shiftKey && current === first) {
      e.preventDefault();
      last.focus();
    } else if (!e.shiftKey && current === last) {
      e.preventDefault();
      first.focus();
    }
  };
  element.addEventListener('keydown', element.__dialogTrap);

  if (dotNetRef) {
    element.__dialogDotNetRef = dotNetRef;
    element.__dialogEscape = (e) => {
      if (e.key === 'Escape') {
        dotNetRef.invokeMethodAsync('OnEscape');
      }
    };
    document.addEventListener('keydown', element.__dialogEscape);
  }

  scrollLockCount += 1;
  document.body.style.overflow = 'hidden';

  // Move focus into the dialog; hosted forms may then move it to their primary
  // input (their OnAfterRenderAsync runs after this activation). Skipped when
  // focus is already inside, e.g. a re-render while the dialog stays open.
  if (!element.contains(document.activeElement)) {
    element.focus({ preventScroll: true });
  }
}

/**
 * Release the focus trap, unlock background scrolling and return focus to the
 * element that opened the dialog.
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

  if (element.__dialogEscape) {
    document.removeEventListener('keydown', element.__dialogEscape);
    delete element.__dialogEscape;
  }
  if (element.__dialogDotNetRef) {
    delete element.__dialogDotNetRef;
  }

  scrollLockCount = Math.max(0, scrollLockCount - 1);
  if (scrollLockCount === 0) {
    document.body.style.overflow = '';
  }

  const returnFocus = element.__dialogReturnFocus;
  delete element.__dialogReturnFocus;
  if (returnFocus && returnFocus.isConnected && typeof returnFocus.focus === 'function') {
    returnFocus.focus({ preventScroll: true });
  }
}
