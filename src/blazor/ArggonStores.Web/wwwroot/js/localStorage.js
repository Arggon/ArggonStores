window.localStorageHelper = {
    getItem: function (key) {
        return localStorage.getItem(key);
    },
    setItem: function (key, value) {
        localStorage.setItem(key, value);
    },
    removeItem: function (key) {
        localStorage.removeItem(key);
    }
};

window.printHelper = {
    printReceipt: function () {
        window.print();
    }
};

window.barcodeScanner = {
    onScan: null,
    init: function (dotNetHelper) {
        this.onScan = function (e) {
            // Only handle barcode scanner input (rapid consecutive characters)
            if (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA') return;
            var char = e.key;
            if (char.length === 1 && char.match(/[\w\-]/)) {
                dotNetHelper.invokeMethodAsync('HandleBarcodeCharacter', char);
            }
            if (e.key === 'Enter') {
                dotNetHelper.invokeMethodAsync('HandleBarcodeEnter');
            }
        };
        document.addEventListener('keydown', this.onScan);
    },
    destroy: function () {
        if (this.onScan) {
            document.removeEventListener('keydown', this.onScan);
            this.onScan = null;
        }
    }
};
