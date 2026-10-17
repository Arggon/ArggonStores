// Material Symbols renders icons through ligatures: until its (large, ~4 MB)
// font is ready, every icon would paint as its name ("dashboard", "logout").
// font-display: block only hides text for ~3 s, which a slow connection
// exceeds while also downloading the WASM runtime. So icons stay hidden
// (see `html:not(.icons-ready)` in Styles/app.css) until this confirms the
// font is loaded. If it never loads, reveal the names anyway after a long
// timeout so icon-only buttons are not left blank.
(function () {
    var root = document.documentElement;
    var done = false;
    function ready() {
        if (done) return;
        done = true;
        root.classList.add('icons-ready');
    }
    if (!document.fonts || !document.fonts.load) { ready(); return; }
    var timer = setTimeout(ready, 20000);
    document.fonts.load('24px "Material Symbols Outlined"', 'home').then(function (faces) {
        if (faces && faces.length) { clearTimeout(timer); ready(); }
    }, function () { /* keep waiting for the timeout */ });
})();
