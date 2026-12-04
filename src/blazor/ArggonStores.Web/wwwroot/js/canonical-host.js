(function () {
    var PUBLIC_ORIGIN = 'https://arggonstores.com';
    try {
        var meta = document.querySelector('meta[name="arggon-canonical-redirect"]');
        if (!meta || !meta.getAttribute('content')) {
            return;
        }
        if (window.location.origin === PUBLIC_ORIGIN) {
            return;
        }
        window.location.replace(PUBLIC_ORIGIN + window.location.pathname + window.location.search + window.location.hash);
    } catch (e) {
    }
})();
