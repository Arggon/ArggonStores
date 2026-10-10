// Scroll-into-view helper for revealed sections (spec-customer-checkout-042):
// the storefront checkout form invokes this when it is revealed inside the
// cart aside, so the form is in view — not only focused — on any viewport.
// Smooth by default; instant when the user prefers reduced motion. Clearance
// for the sticky public header comes from CSS scroll-margin-top on the
// target (scroll-mt-24, 96px > the 64px header), which scrollIntoView
// honors natively — no pixel math here.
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

    // Storefront mobile cart bar (task-mobile-cart-discoverability-at-390):
    // bring the cart aside into view from the sticky bar's "Ver carrito". Focus
    // moves first (the aside is tabindex="-1"; preventScroll) so keyboard and
    // screen-reader users land in the cart instead of staying on the bar's
    // button, then the explicit scrollIntoView settles the target — the same
    // order the checkout reveal uses, because a native instant focus-scroll
    // would cancel an in-flight smooth scroll if it came second.
    toCartAside(id) {
        const el = document.getElementById(id);
        if (!el) return;
        if (typeof el.focus === 'function') {
            el.focus({ preventScroll: true });
        }
        this.intoView(el);
    },
};
