// Canonical host redirect (domain step 1, docs/runbooks/public-origin.md; Security ruling on #1267).
// Static same-origin classic script (CSP script-src 'self'), loaded synchronously first in <head>
// before Blazor boots. It only ever sends the single SWA default host to the hard-coded public
// origin, keeping path + query + hash. The deploy-filled meta is ONLY an on/off switch (non-empty
// content = on); its value is never used as a URL. Everything else (localhost, the apex, SWA
// preview environments) is left alone. Inventory: ArggonManager/docs/security/payment-page-scripts.md.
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
        // Never block the app boot.
    }
})();
