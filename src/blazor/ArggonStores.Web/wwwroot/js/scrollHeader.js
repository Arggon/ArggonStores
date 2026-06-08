window.publicHeaderScroll = (() => {
    let handler = null;
    return {
        attach(el) {
            if (!el || handler) return;
            handler = () => {
                if (window.scrollY > 50) el.classList.add('public-header-scrolled');
                else el.classList.remove('public-header-scrolled');
            };
            window.addEventListener('scroll', handler, { passive: true });
            handler();
        },
        detach() {
            if (handler) {
                window.removeEventListener('scroll', handler);
                handler = null;
            }
        }
    };
})();
