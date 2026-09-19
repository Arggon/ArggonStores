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
};
