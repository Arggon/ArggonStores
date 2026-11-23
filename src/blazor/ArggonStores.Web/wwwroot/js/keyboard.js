









let dotNetRef = null;
let keydownHandler = null;
let scope = 'pos';

export function startListening(dotNetObjectRef, listenerScope) {
  if (keydownHandler) {
    window.removeEventListener('keydown', keydownHandler, { capture: false });
    keydownHandler = null;
  }
  dotNetRef = dotNetObjectRef;
  scope = listenerScope === 'escape' ? 'escape' : 'pos';
  if (dotNetRef) {
    keydownHandler = (e) => handleKeyDown(e);
    window.addEventListener('keydown', keydownHandler, { capture: false });
  }
}


export function focusElement(id) {
  document.getElementById(id)?.focus();
}


export function clickElement(id) {
  document.getElementById(id)?.click();
}

export function stopListening() {
  if (keydownHandler) {
    window.removeEventListener('keydown', keydownHandler, { capture: false });
    keydownHandler = null;
  }
  dotNetRef = null;
}

function handleKeyDown(e) {
  const isEditable =
    e.target.tagName === 'INPUT' ||
    e.target.tagName === 'TEXTAREA' ||
    e.target.isContentEditable;

  
  if (scope === 'pos' && (e.ctrlKey || e.metaKey)) {
    const key = e.key.toLowerCase();

    
    
    if (e.shiftKey && e.code.startsWith('Digit')) {
      const num = parseInt(e.code.slice(5));
      if (num >= 1 && num <= 9) {
        e.preventDefault();
        if (dotNetRef) dotNetRef.invokeMethodAsync('OnCtrlNumber', num).catch(() => {});
        return;
      }
    }

    
    if (isEditable) return;

    if (key === 'k') {
      e.preventDefault();
      focusElement('pos-product-search');
      return;
    }
    if (key === 'p') {
      e.preventDefault();
      clickElement('pos-pay-now');
      return;
    }
    if (key === 'l') {
      e.preventDefault();
      clickElement('pos-clear-cart');
      return;
    }
  }

  
  if (e.key === 'Escape') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnEscape').catch(() => {});
    return;
  }

  
  
  if (scope !== 'pos') return;

  
  if (isEditable) return;
  if (e.ctrlKey || e.metaKey || e.altKey) return;

  if (e.key === 'ArrowUp') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnArrowUp').catch(() => {});
    return;
  }
  if (e.key === 'ArrowDown') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnArrowDown').catch(() => {});
    return;
  }
  if (e.key === 'Delete' || e.key === 'Backspace') {
    e.preventDefault();
    if (dotNetRef) dotNetRef.invokeMethodAsync('OnDelete').catch(() => {});
    return;
  }
}
