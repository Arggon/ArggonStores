// Material Symbols renders icons through ligatures: until its (large, ~4 MB)
// font is ready, every icon would paint as its name ("dashboard", "logout").
// font-display: block only hides text for ~3 s, which a slow connection
// exceeds while also downloading the WASM runtime. So icons stay hidden
// (see `html:not(.icons-ready)` in Styles/app.css) until this confirms the
// font is loaded. If load rejects or returns no faces, reveal the names
// immediately; otherwise fall back after 8 s so icon-only buttons are not
// left blank forever.
(function () {
    var root = document.documentElement;
    var done = false;
    function ready() {
        if (done) return;
        done = true;
        root.classList.add('icons-ready');
    }
    if (!document.fonts || !document.fonts.load) { ready(); return; }
    var timer = setTimeout(ready, 8000);
    document.fonts.load('24px "Material Symbols Outlined"', 'home').then(function (faces) {
        clearTimeout(timer);
        if (!faces || !faces.length) { ready(); return; }
        ready();
    }, function () {
        clearTimeout(timer);
        ready();
    });
})();
