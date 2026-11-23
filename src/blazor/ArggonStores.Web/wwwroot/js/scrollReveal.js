






window.scrollReveal = {
    intoView(el) {
        if (!el) return;
        const prefersReducedMotion = typeof window.matchMedia === 'function'
            && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        el.scrollIntoView({
            behavior: prefersReducedMotion ? 'auto' : 'smooth',
            block: 'start',
        });
    },

    
    
    
    
    
    
    
    toCartAside(id) {
        const el = document.getElementById(id);
        if (!el) return;
        if (typeof el.focus === 'function') {
            el.focus({ preventScroll: true });
        }
        this.intoView(el);
    },
};
