







const FOCUSABLE_SELECTOR = [
  'a[href]',
  'button:not([disabled])',
  'input:not([disabled]):not([type="hidden"])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[tabindex]:not([tabindex="-1"])',
].join(', ');

let scrollLockCount = 0;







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









export function activateDialog(element, dotNetRef) {
  if (!element || element.__dialogActive) {
    return;
  }
  element.__dialogActive = true;

  
  
  
  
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
      
      e.preventDefault();
      element.focus({ preventScroll: true });
      return;
    }
    const first = focusables[0];
    const last = focusables[focusables.length - 1];
    const current = document.activeElement;
    if (current === element || !element.contains(current)) {
      
      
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

  
  
  
  if (!element.contains(document.activeElement)) {
    element.focus({ preventScroll: true });
  }
}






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
