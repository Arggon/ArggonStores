// localStorage helpers
window.saveToStorage = (key, value) => {
    try {
        localStorage.setItem(key, JSON.stringify(value));
    } catch (e) {
        console.warn('saveToStorage failed', e);
    }
};

window.getFromStorage = (key) => {
    try {
        const item = localStorage.getItem(key);
        return item ? JSON.parse(item) : null;
    } catch (e) {
        return null;
    }
};

// Wrappers that preserve `this` context for Blazor JS interop
window.localStorageGetItem = (key) => localStorage.getItem(key);
window.localStorageSetItem = (key, value) => localStorage.setItem(key, value);
window.localStorageRemoveItem = (key) => localStorage.removeItem(key);

// ProductFormModal escape key handler
window.hermesKanbanPfm = {
    _currentCallback: null,

    attachEscape: function (dotNetRef) {
        this._currentCallback = dotNetRef;
        document.removeEventListener('keydown', this._onKeyDown);
        document.addEventListener('keydown', this._onKeyDown.bind(this));
    },

    detachEscape: function () {
        document.removeEventListener('keydown', this._onKeyDown);
        this._currentCallback = null;
    },

    _onKeyDown: async function (e) {
        if (e.key === 'Escape' && window.hermesKanbanPfm._currentCallback) {
            e.preventDefault();
            await window.hermesKanbanPfm._currentCallback.invokeMethodAsync('OnEscapePressed');
        }
    }
};