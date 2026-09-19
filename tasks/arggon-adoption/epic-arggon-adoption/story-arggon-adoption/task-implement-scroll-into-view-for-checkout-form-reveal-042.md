---
type: task
status: in_progress
id: task-implement-scroll-into-view-for-checkout-form-reveal-042
title: Implement scroll-into-view for checkout form reveal (042)
assignee: Arggon
branch: feat/task-implement-scroll-into-view-for-checkout-form-reveal-042
parent: story-arggon-adoption
labels: [ux]
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:33:30.831Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-implement-scroll-into-view-for-checkout-form-reveal-042
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-implement-scroll-into-view-for-checkout-form-reveal-042.md
  Leaves live only under a story. id is the filename stem: task-implement-scroll-into-view-for-checkout-form-reveal-042.
  CLI `arggon create task implement-scroll-into-view-for-checkout-form-reveal-042` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Implement scroll-into-view for checkout form reveal (042)

## Context

<!-- Why this task exists. -->

`spec-customer-checkout-042` requires the revealed checkout form to scroll into view (smooth by default, instant under `prefers-reduced-motion`, never obscured by sticky elements); the code only did `FocusAsync` on the name field. The spec's implementation-status note recorded the gap.

## Acceptance

- [x] Revealing the checkout form scrolls the form container into view via `window.scrollReveal.intoView` JS interop, in the same `PendingFocus` trigger as the existing focus (`StorefrontCheckout.RevealAsync`)
- [x] Smooth behavior by default; instant fallback when `prefers-reduced-motion: reduce` (`matchMedia` check in `wwwroot/js/scrollReveal.js`)
- [x] Sticky public header (64px, z-40) does not obscure the form: container carries `scroll-mt-24` (96px scroll-margin-top), honored natively by `scrollIntoView`
- [x] Review-smoke fix (1280x620, lg): sticky cart-aside column scrolls internally (`lg:max-h-[calc(100vh-3rem)] lg:overflow-y-auto`) — when the revealed form makes the pinned column taller than the viewport the document cannot move it, so the column itself is the scroller; short-cart rendering unchanged (no overflow → no scrollbar/clipping); markup contract asserted in bUnit (`StorefrontCartAsideStickyColumnTest`), geometry covered by real-browser smoke
- [x] bUnit coverage: interop invocation with identifier + form container `ElementReference` at component level and through the full page reveal flow
- [x] Spec implementation-status note updated (gap closed); full Web test suite green

## Notes

### 2026-09-16 @Arggon
Origen: ola W05 (task-refactor-specs-w05-cart-storefront-ux, PR #93). `spec-customer-checkout-042` exige que el formulario revelado haga scroll-into-view con smooth behavior respetando `prefers-reduced-motion` y sin quedar oculto por elementos sticky; el código solo hace `FocusAsync` del campo nombre (`StorefrontCheckout.OnAfterRenderAsync`). El SHALL queda en la spec con nota de implementation-status; implementar el orchestration o degradar la spec con decisión de producto.

### 2026-09-19 @Arggon
Implementación completa (PR a review): StorefrontCheckout orquesta scroll-into-view + focus en el MISMO disparador PendingFocus (RevealAsync consumido vía RunAsync(Func<Task>), reset-antes-de-await preservado). Orden focus→scroll: el focus-scroll nativo de FocusAsync es instantáneo y cancelaría un smooth scroll en curso si fuera segundo; el scrollIntoView explícito asienta la posición final. JS: wwwroot/js/scrollReveal.js (window.scrollReveal.intoView) elige behavior smooth/auto con matchMedia('(prefers-reduced-motion: reduce)') — necesario porque el html tiene scroll-smooth global que no respeta la preferencia. Offset sticky por CSS: el contenedor ya llevaba scroll-mt-24 (96px > header sticky h-16/z-40 de PublicLayout), scrollIntoView lo honra nativamente — sin math en JS. Tests bUnit: invocación del interop con identifier + ElementReference del contenedor a nivel componente (StorefrontCheckoutTest) y por el flujo completo de revelado de página (StorefrontCheckoutFocusTest); la elección smooth/reduced-motion vive en JS y no es observable en bUnit — cubierta por smoke visual. Suite Web 1386/1386 verde. Spec: nota de implementation-status actualizada a gap cerrado (2026-09-19) — SHALL completo, nada degradado. Smoke visual sugerido al review: (1) viewport móvil/bajo, tap 'Finalizar Compra' con la página scrolleada lejos del aside → el formulario queda a la vista, nombre enfocado, sin quedar bajo el header sticky; (2) emular prefers-reduced-motion: reduce en DevTools → el scroll ocurre sin animación; (3) focus del campo nombre preservado.

### 2026-09-19 @Arggon
Fix del REQUEST CHANGES del smoke (PR #470, caso 1280x620 lg): la columna del aside es lg:sticky lg:top-6 — cuando el formulario revelado desborda por debajo del fold con overflow-y:visible, NINGÚN scroll del documento la mueve (columna clavada); era exactamente el gap del review. Fix (propuesto por el coordinator, adoptado tal cual): la columna sticky scrollea internamente en lg — lg:max-h-[calc(100vh-3rem)] lg:overflow-y-auto en StorefrontCartAside — así scrollIntoView tiene un ancestro scrolleable real (recorre TODOS los ancestros con scroll) y la orquestación focus→scroll funciona dentro de la columna; el scroll-mt-24 del formulario aplica también en ese scroll-port interno (24 top de columna + 96 > header 64px). Carrito corto sin desbordar: overflow-y:auto renderiza idéntico a visible (verificado: scrollHeight==clientHeight, sin scrollbar ni clipping). Smoke propio con navegador real (@playwright/cli + chromium, stack del worktree): (1) 1280x620, 1 producto, reveal → aside pinned top 24, scroll interno scrollTop 0→311 de 1144/572, form top 119.5 (=24+96 scroll-margin exacto), nombre 175.5–213.5 completamente en viewport, libre del header (bottom 64), enfocado; (2) probe directo window.scrollReveal.intoView(form) desde scrollTop 0: form 430.5→119.5 (antes 431→431); (3) cola del form (Cancelar) alcanzable por scroll interno (bottom 851.5 < 900 en 1280x900); (4) 1280x900: max-h 852, scroll interno activo, focus preservado. prefers-reduced-motion no es emulable por este CLI — sigue como check manual DevTools para el review (la rama matchMedia solo cambia behavior, no la geometría). Tests: StorefrontCartAsideStickyColumnTest (contrato de markup lg sticky+scroll interno — bUnit no tiene layout); suite Web completa 1387/1387 verde. Tailwind rebuilt (app.css). Nota: la elección del elemento ancla del scroll interno es el <aside> propuesto; el card interior rounded-3xl no se tocó.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED tras rework. PR #470 — el smoke del coordinator encontro el gap real (aside lg:sticky con overflow visible: la orquestacion scrollIntoView era inefectiva en viewports anchos-y-bajos, verificado con probe directo); fix verificado INDEPENDIENTEMENTE por el coordinator en el repro exacto: form top 431→120, scroll interno del aside activo (scrollTop 311), input visible bajo header y enfocado, cola del form alcanzable, carrito corto sin cambio de layout. Interop + orden focus→scroll + integracion PendingFocus + spec completa (nada degradado). Suite 1387/1387 + test nuevo de contrato de markup. reduced-motion queda como check manual (solo cambia behavior, geometria identica). Mergeado en dev.
