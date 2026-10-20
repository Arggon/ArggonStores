// Material Symbols renders icons through ligatures: until its font is ready,
// every icon would paint as its name ("dashboard", "logout"). Icons stay
// hidden (see `html:not(.icons-ready)` in Styles/app.css) until this confirms
// the font loaded, or that it failed, in which case the names show at once.
// The font is a ~13 KB subset (scripts/subset-icon-font.sh), and the CSS
// reveals each icon after 6 s on its own if this script never runs.
(function () {
    var root = document.documentElement;
    function ready() { root.classList.add('icons-ready'); }
    if (!document.fonts || !document.fonts.load) { ready(); return; }
    // Resolved (with faces, or empty when the font cannot match) or rejected:
    // either way reveal now, as icons or as their names.
    document.fonts.load('24px "Material Symbols Outlined"', 'home').then(ready, ready);
})();
