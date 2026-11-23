





(function () {
    var SWA_DEFAULT_HOST = 'lively-rock-0b3899b0f.7.azurestaticapps.net';
    var PUBLIC_ORIGIN = 'https://arggonstores.com';
    try {
        var meta = document.querySelector('meta[name="arggon-canonical-redirect"]');
        if (!meta || !meta.getAttribute('content')) {
            return;
        }
        if (window.location.hostname !== SWA_DEFAULT_HOST) {
            return;
        }
        window.location.replace(PUBLIC_ORIGIN + window.location.pathname + window.location.search + window.location.hash);
    } catch (e) {
        
    }
})();
