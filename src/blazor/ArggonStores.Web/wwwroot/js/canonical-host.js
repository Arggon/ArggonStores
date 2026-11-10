// Canonical host redirect (domain step 1, docs/runbooks/public-origin.md).
// Classic script, loaded synchronously in <head> BEFORE Blazor boots, so a visitor on the old
// SWA default host lands on the public origin before any auth/session/order-token handling
// (browser storage is per origin). No-op unless the prod deploy filled the meta tag
// (scripts/deploy/set-canonical-origin.sh, only when PUBLIC_ORIGIN is set): content = the
// public origin, data-redirect-from = the exact SWA default host. Exact host match means
// localhost, the public origin itself and SWA preview environments (other host names) never
// redirect. Path, query and hash are preserved. Any error leaves the page alone.
(function () {
    try {
        var meta = document.querySelector('meta[name="arggon-canonical-origin"]');
        if (!meta) {
            return;
        }
        var target = (meta.getAttribute('content') || '').trim();
        var from = (meta.getAttribute('data-redirect-from') || '').trim().toLowerCase();
        if (!target || !from || window.location.hostname.toLowerCase() !== from) {
            return;
        }
        var url = new URL(target);
        if (url.protocol !== 'https:' || url.host === window.location.host) {
            return;
        }
        window.location.replace(url.origin + window.location.pathname + window.location.search + window.location.hash);
    } catch (e) {
        // Never block the app boot.
    }
})();
