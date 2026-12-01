# Design System: ArggonStores

## 1. Brand Identity

### The Cart Arc

The logo is a stylized shopping cart rendered as a sweeping arc with two wheels — a single fluid stroke that doubles as a motion mark. It uses `currentColor` throughout, inheriting the text color of its container.

**SVG source:** `wwwroot/logo.svg` (viewBox `0 0 120 120`)

#### Sizes

| Context | Height | Usage |
|---------|--------|-------|
| Compact | 28px | Headers, nav bars, breadcrumbs |
| Standard | 64px | Login screen, empty states |
| Brand | 128px | Splash, onboarding, marketing |

#### Clear Space

Maintain a minimum clear space equal to the wheel radius (≈ 25% of logo height) on all sides. No other element may intrude.

#### Rules

- **Do** render in `currentColor` — the logo adapts to light and dark surfaces automatically.
- **Do** keep the logo on a solid or subtly textured background.
- **Don't** rotate, skew, or add drop shadows to the logo.
- **Don't** place on busy photographic backgrounds without a scrim.
- **Don't** recolor individual paths — the logo is monochrome.

---

## 2. Color Palette

### Core Tokens

| Token | Value | Role |
|-------|-------|------|
| `primary` | `#1a6ce8` | CTAs, links, active states |
| `on-primary` | `#ffffff` | Text on primary |
| `primary-container` | `#3471d9` | Hover/pressed primary surfaces |
| `on-primary-container` | `#ffffff` | Text on primary-container |
| `primary-fixed` | `#d8e2ff` | Primary-family text on dark chrome; tinted primary-family button surfaces on light panels |
| `primary-fixed-dim` | `#adc7ff` | Dimmer tinted primary-family button surfaces (same rule as `primary-fixed`) |
| `on-primary-fixed` | `#001a41` | Text on `primary-fixed`/`primary-fixed-dim` button surfaces (M3 tone 10 of the same blue family) |
| `secondary` | `#b6171e` | Destructive actions only (Clear Cart, Cancel) |
| `secondary-container` | `#da3433` | Danger hover/pressed surfaces, warning-toast surface |
| `on-secondary-container` | `#ffffff` | Text on secondary-container (warning toasts) |
| `secondary-on-dark` | `#ff7a74` | Destructive text on dark surfaces (inverse-surface cart footer, dark-chrome hover states) |
| `success` | `#a8f0c0` | Positive surface (pay-ins, success callouts); pairs with `on-success` at 4.94:1 |
| `on-success` | `#146c2e` | Positive amounts/icons on light surfaces (6.53:1 on white, 5.62:1 on `surface-container`); replaces raw `green-500` utilities |
| `on-dark` | `#ffffff` | Text on dark surfaces (sidebar, header) |
| `on-dark-muted` | `#94a3b8` | Secondary/informational text on dark chrome (copyrights, taglines, metadata, footer links) |

**Contrast rule (WCAG 2.1 AA, refs `bug-issue-52`):** informational text on `chrome-dark` / `chrome-dark-hover` MUST use `on-dark` or `on-dark-muted` — never low-opacity white utilities (`text-white/30`, `text-white/40`). Measured ratios: `white/30` ≈ 2.7:1 and `white/40` ≈ 3.6–3.8:1 (both fail the 4.5:1 AA minimum for normal text); `on-dark-muted` (`#94a3b8`) yields 6.96:1 on `chrome-dark` and 5.71:1 on `chrome-dark-hover`. Incidental/decorative text and disabled controls are exempt (WCAG 1.4.3 exceptions).

**Text-tone contrast (WCAG 2.1 AA, refs `bug-contrast-failures`):** every text pair is pinned by `tests/ArggonStores.Web.Tests/DesignTokenContrastTest.cs` at ≥ 4.5:1 against the token hex values, so a token tweak that regresses a pair fails the build. Key measured ratios:

- `on-primary` on `primary`: 4.82:1 (was `#1a6fff` at 4.41:1 — storefront CTAs). `primary` as text/links on white is the same 4.82:1 from the other side.
- `on-primary` on `primary-container`: 4.66:1 (was 3.50:1 — primary-button hover/pressed surfaces and the gradient CTA's far stop). `primary-container` stays lighter than `primary`, preserving the lighten-on-hover direction.
- `secondary-on-dark` on `inverse-surface`: 5.18:1 (the cart footer's "Vaciar Carrito"; `secondary` itself measured 1.96:1 there and must stay dark — it is the filled danger-button background under white text at 6.71:1). Dark-chrome hover states that tint red use it too.
- `on-secondary-container` on `secondary-container`: 4.65:1 (warning toasts; `bug-toast-missing-token` — the utility shipped before the token did, so the text silently inherited instead). The toast dismiss button's `hover:bg-secondary` swap keeps white text at 6.71:1. Same tone as `on-secondary`/`on-primary-container` — container pairs share the white on- tone.
- Active states on dark chrome (`bg-primary/15 text-primary` nav pill, role badge) use `primary-fixed`, not `primary`: a single `primary` value cannot pass both directions (white CTA text needs it dark, dark-chrome text needs it light). `primary-fixed` (`#d8e2ff`) measures 11.88:1 on the active pill and 13.81:1 on `chrome-dark`.
- Tinted primary-family button surfaces (`bg-primary-fixed`, `bg-primary-fixed-dim`, `bg-primary/10` on a light panel) MUST pair with `text-on-primary-fixed`, not `text-primary`: `primary` is capped for white CTA text and reads 3.73:1 on `primary-fixed`, 2.85:1 on `primary-fixed-dim`, 4.21:1 on a `primary/10` panel tint (`bug-pendingorders-contrast`, where these were the pending-orders detail-modal buttons; that action row moved to the standard `bg-primary` palette in `bug-modal-style-incongruences`, but the pairing rule stands for every primary-family tint that stays). `on-primary-fixed` (`#001a41`, M3 tone 10 of the same blue family) measures 13.27:1 on `primary-fixed`, 10.12:1 on `primary-fixed-dim`, and ≥13:1 on the `primary/10`–`primary/20` tints. `primary-fixed`/`primary-fixed-dim` remain text tones on dark chrome (pending-orders sidebar "Ver Detalle").
- The rule covers every primary-family tint (task-primaryfixed-surface-sweep): Orders "Completar" buttons/"Fulfilled" chip, Dashboard turnover "up" + movement chips, the POS add-item "En Stock" badge (all 2.85–3.73:1 with `text-primary`, now 10.12–13.27:1), and the shared `OrderStatusDisplay.GetPaymentStatusBadgeClass("Paid")` badge (renders "Pagado" on Orders and the pending-orders sidebar; 3.73:1 before). Gradients keep both stops on the same side of the family: the checkout card CTA went `from-primary-fixed-dim to-primary` + `text-on-primary` (white read 1.69:1 on the near stop; the text-only swap fails the far stop at 3.56:1) to `from-primary-fixed-dim to-primary-fixed` + `text-on-primary-fixed` (10.12/13.27:1). Icon-only surfaces on these tints (SalesHistory `receipt_long`, Orders `check_circle`) follow the 3:1 WCAG 1.4.11 non-text minimum — `text-primary` at 2.85:1 failed even that; `on-primary-fixed` reads 10.12:1.

### Surface Tokens

| Token | Value |
|-------|-------|
| `surface` | `#f7f9fb` |
| `surface-container-lowest` | `#ffffff` |
| `surface-container-low` | `#f2f4f6` |
| `surface-container` | `#eceef0` |
| `surface-container-high` | `#e6e8ea` |
| `surface-container-highest` | `#e0e3e5` |

### Chrome Tokens

| Token | Value | Role |
|-------|-------|------|
| `chrome-dark` | `#0f172a` | Sidebar, header background |
| `chrome-dark-hover` | `#1e293b` | Sidebar item hover |
| `chrome-light` | `#f8fafc` | Light chrome surfaces |

### Tinted Shadows

All shadows use a blue tint derived from `--color-primary` (`#1a6ce8`) via `color-mix` instead of pure gray. This keeps the interface feeling alive and connected to the primary brand color. Implemented as Tailwind v4 `@theme` tokens (`--shadow-*`) in `src/blazor/ArggonStores.Web/Styles/app.css`, so utilities are generated natively and support state variants (e.g., `hover:shadow-card-hover`).

```css
/* Scale (Styles/app.css @theme) */
--shadow-sm:         0  2px  8px  color-mix(in srgb, var(--color-primary)  6%, transparent);
--shadow-md:         0  8px 24px  color-mix(in srgb, var(--color-primary)  8%, transparent);
--shadow-lg:         0 16px 40px  color-mix(in srgb, var(--color-primary) 10%, transparent);
--shadow-xl:         0 24px 60px  color-mix(in srgb, var(--color-primary) 12%, transparent);
--shadow-card-soft:  0  4px 24px  color-mix(in srgb, var(--color-primary)  7%, transparent);
--shadow-card:       0 20px 40px  color-mix(in srgb, var(--color-primary)  6%, transparent);
--shadow-card-hover: 0 24px 60px  color-mix(in srgb, var(--color-primary) 12%, transparent);
--shadow-hero:       0 24px 60px  color-mix(in srgb, var(--color-primary) 16%, transparent);
--shadow-modal:      0 30px 60px  color-mix(in srgb, var(--color-primary) 15%, transparent);
--shadow-glow:       0  0px 30px  color-mix(in srgb, var(--color-primary) 20%, transparent);

/* Dark-surface elevation: tinted ambient layer + neutral dark occlusion layer */
--shadow-dark:       0  8px 32px  color-mix(in srgb, var(--color-primary)  8%, transparent),
                     0  2px  8px  rgba(0, 0, 0, 0.2);
```

**Dark surfaces (`chrome-dark`):** blue-tinted shadows alone have no contrast on dark chrome, so single-layer tinted utilities flatten there. Floating surfaces on dark backgrounds (login card, glass panels) MUST use `shadow-dark`, whose second occlusion layer (`rgba(0, 0, 0, 0.2)`) restores perceived depth.

**Reserved tokens:** `shadow-hero` is reserved for the storefront hero surface (dark hero banner on `/`). Its only usage was dropped when the storefront page rewrite replaced the hero card; re-apply it when that surface is restyled rather than reaching for `shadow-xl`/`shadow-modal`.

---

## 3. Typography

A dual-font strategy: **Manrope** for editorial headlines and numeric display, **Inter** for body text and data.

### Font Stack

```css
--font-family-headline: 'Manrope', sans-serif;
--font-family-body: 'Inter', sans-serif;
--font-family-label: 'Inter', sans-serif;
```

### Tracking

| Context | Letter-spacing |
|---------|---------------|
| Display XL (`text-display-xl`) | `-0.03em` |
| Display LG / MD (`text-display-lg`, `text-display-md`) | `-0.02em` |
| Display SM (`text-display-sm`) | `-0.01em` |
| Body text | `normal` (0) |
| Labels (e.g., "Tax", "Subtotal") | `0.05em` |

### Weight Rules

- Prices: always `font-weight: 700`.
- The entire price string (`$124.50`) uses uniform weight — never mix within a single value.
- Labels use `label-md` with expanded tracking to distinguish from dynamic data.

---

## 4. Texture & Surfaces

### Grain Overlay

A full-viewport noise texture adds tactile warmth. Applied via `body::before` with `pointer-events: none` so it never blocks interaction.

```css
body::before {
  content: '';
  position: fixed;
  inset: 0;
  pointer-events: none;
  z-index: 9999;
  opacity: var(--grain-opacity, 0.03);
  background-image: url("data:image/svg+xml,%3Csvg viewBox='0 0 400 400' xmlns='http://www.w3.org/2000/svg'%3E%3Cfilter id='noiseFilter'%3E%3CfeTurbulence type='fractalNoise' baseFrequency='0.9' numOctaves='4' stitchTiles='stitch'/%3E%3C/filter%3E%3Crect width='100%25' height='100%25' filter='url(%23noiseFilter)'/%3E%3C/svg%3E");
}
```

### Glass Effects

Used for floating search bars, modals, and the scrolled public header. Always combine `backdrop-filter: blur(20px)` with a semi-transparent background.

```css
/* Light glass (search, modals) */
.glass-search {
  backdrop-filter: blur(20px);
  background: color-mix(in srgb, var(--color-surface) 80%, transparent);
}

.glass-modal {
  backdrop-filter: blur(20px);
  background: color-mix(in srgb, var(--color-surface) 94%, transparent);
}

@supports not (backdrop-filter: blur(1px)) {
  .glass-modal {
    background: var(--color-surface);
  }
}

/* Dark glass (header on dark chrome) */
.glass-search-dark {
  backdrop-filter: blur(20px);
  background: color-mix(in srgb, var(--color-on-dark) 8%, transparent);
  border: 1px solid color-mix(in srgb, var(--color-on-dark) 10%, transparent);
}

/* Scrolled public header */
.public-header-scrolled {
  background-color: color-mix(in srgb, var(--color-chrome-dark) 80%, transparent) !important;
  backdrop-filter: blur(12px);
  border-bottom: 1px solid color-mix(in srgb, var(--color-on-dark) 8%, transparent);
}
```

Modal glass is deliberately near-opaque (0.94): at 20px blur a lighter panel still let busy tables read through and the modal stopped being a focus surface. The `@supports not (backdrop-filter)` branch is mandatory whenever this class is used — a renderer without backdrop-filter must get an opaque panel, never the translucent 0.94 alone.

---

## 5. Motion

Interactive UI transitions (modals, sheets, drawers, buttons, cards, focus rings) use spring-physics cubic-bezier curves to give every interaction a physical, tactile quality. Non-interactive ambient/feedback animations (fade-ins, backdrop fades, shimmer, scan flash, background drift) use standard CSS easing (`ease-out`, `ease-in-out`, `linear`) as defined in `Styles/app.css`.

### Spring Bezier Tokens

```css
--spring-bezier-enter: cubic-bezier(0.34, 1.56, 0.64, 1);  /* overshoot on appear */
--spring-bezier-exit:  cubic-bezier(0.16, 1, 0.3, 1);       /* fast-out, settle */
--spring-bezier-press: cubic-bezier(0.2, 0, 0, 1);          /* snap on press */
```

### When to Use Each

| Token | Use Case |
|-------|----------|
| `--spring-bezier-enter` | Elements appearing: modals, toasts, cards, spring-enter keyframes |
| `--spring-bezier-exit` | Elements sliding in from off-screen: drawers, cart sidebar, page transitions, bottom sheets (`animate-sheet-in`) |
| `--spring-bezier-press` | Active/pressed states: button `:active`, drawer close, toast dismiss |

### Duration Scale

```css
--anim-duration-fast: 150ms;
--anim-duration-normal: 200ms;
--anim-duration-slow: 300ms;
```

### Reduced Motion

All animations respect `prefers-reduced-motion: reduce` — durations collapse to `0.01ms` and the grain overlay animation is disabled.

---

## 6. Layout Patterns

### Dark Sidebar (All Layouts)

All three layouts (POS, Manager, Public) use `chrome-dark` (`#0f172a`) for the sidebar. Text and icons use `on-dark` (`#ffffff`). Hover states use `chrome-dark-hover` (`#1e293b`). Active nav states (filled pill `bg-primary/15`, role badges) use `primary-fixed` (`#d8e2ff`) for their text — never `primary`, whose luminance is capped for white CTA text and reads 3.46:1 on the pill (bug-contrast-failures); `primary-fixed` measures 11.88:1 there, and `primary-fixed` is already the primary-family text tone used on dark chrome (pending-orders sidebar).

### Mobile Patterns

| Layout | Mobile Pattern |
|--------|---------------|
| POS | Bottom tab bar with safe-area-inset padding |
| Manager | Slide-in drawer from right (`animate-drawer-in` / `animate-drawer-out`) |
| Public | Slide-in drawer from right + glassmorphic scrolled header |

### Glassmorphism on Scroll

The public header transitions from transparent to a dark glass effect when scrolled:

```css
.public-header-scrolled {
  background-color: color-mix(in srgb, var(--color-chrome-dark) 80%, transparent);
  backdrop-filter: blur(12px);
  border-bottom: 1px solid rgba(255, 255, 255, 0.08);
}
```

### PWA

A `manifest.json` in `wwwroot/` enables install-to-homescreen using `favicon.svg`, `icon-192.png`, and `icon-512.png` as app icons.

---

## 7. The "No-Line" Rule

**Do not use `1px solid` borders for sectioning content.** Boundaries are defined exclusively through background tonal shifts. A card (`surface-container-lowest`) sits on a background (`surface`) to create a natural edge.

**Fallback — Ghost Border:** If a border is absolutely required (e.g., high-glare environments), use `outline-variant` (`#c1c6d6`) at **15% opacity**.

---

## 8. Touch Targets

All interactive elements must be at least **48 x 48px** to accommodate the fast-paced retail environment. This applies to buttons, list items, nav links, and keypad keys.

---

## 9. Components

### Buttons

- **Primary:** `primary` background, `on-primary` text, `md` rounded corners. For "Pay", "Enter", "Checkout."
- **Secondary/Warning:** `secondary` background. Reserved for "Cancel", "Clear Transaction."
- **Tactile Keypad:** `surface-container-high` background, `title-lg` type. 2px inset shadow on `:active` to mimic a physical press.
- **Spring transitions:** Use `.btn-spring` — `0.2s` enter curve, `0.1s` press curve on `:active`.
- **Pointer affordance (global):** every enabled `<button>` shows the hand cursor via a single base-layer override (`button:not(:disabled) { cursor: pointer }` in `Styles/app.css`) — do not sprinkle `cursor-pointer` per component. Declared in `@layer base`, so explicit utilities still win: `disabled:cursor-not-allowed` keeps the not-allowed cursor on disabled buttons, and conditional `cursor-not-allowed` (pseudo-disabled states) overrides too.

### Input Fields

- **Scanning Bar:** Large, centered, borderless. `surface-container-highest` background. `headline-sm` type for distance readability.
- **Spring transitions:** Use `.input-spring` — focus ring animates with enter curve, blur settles with exit curve.

### Cards & Lists

- **No dividers:** Never use lines to separate cart items. Use 16px vertical whitespace or alternating tonal shifts.
- **Cart Items:** Grouped in `md` (0.75rem) rounded cards with `surface-container-lowest` background.
- **Spring transitions:** Use `.card-spring` for hover lift effects.

### Additional Components

- **Value Toggle:** Pill-shaped container with sliding `surface-container-lowest` indicator (Quantity / Weight modes).
- **Status Micro-badge:** Small `primary-fixed` circle in header + `label-sm` for "Online" status.

### Modals (ModalSheet)

One primitive, two presentations (`Components/UI/ModalSheet.razor`): a **bottom sheet** below `md` (thumb reach — the POS runs on phones) and a **centered dialog** at `md+` (desktop look unchanged). Decided on task-pos-shift-modals-decide-mobile-sheet-vs-centered-dialog.

- **Presentation:** slides up with `animate-sheet-in` (`--spring-bezier-exit`) on mobile, scales in with `animate-modal-in` (`--spring-bezier-enter`) centered; full-bleed width with top-rounded corners on mobile, `surface-container-lowest` + tinted `shadow-modal` everywhere. Respect the home-indicator area: bottom padding includes `env(safe-area-inset-bottom)`.
- **Dialog semantics** (ARIA APG dialog pattern): `role="dialog"`, `aria-modal="true"`, an accessible name (`aria-labelledby` on the title, `aria-label` when no title element exists), Esc to close, backdrop click and a labeled close button; focus moves into the dialog on open, Tab cycles inside it, focus returns to the trigger on close, and the background cannot scroll — all via `wwwroot/js/modalDialog.js`.
- **Custom presentations compose `Components/UI/ModalDialog.razor`**, the semantics-only half of the pattern: the same role/aria/label contract, Esc, focus trap, focus move-in/return and scroll lock, with the caller owning the panel markup/classes. Use it when the standard sheet/centered tree does not fit (two-column product cards, glass payment surfaces, forms with their own header) — never hand-roll `fixed inset-0` overlay semantics.
- **Adopted by:** the shift modals (OpenShift, CashMovement, AdjustShift, ShiftReport) through ModalSheet; the POS item modals (unit add, weight entry), the POS payment modal and the Manager product form through ModalDialog. New form modals should compose one of the two instead of hand-rolled `fixed inset-0` overlays.

### Centered-modal recipe (one palette app-wide, `bug-modal-style-incongruences`)

Every centered modal composes `ModalDialog`/`ModalSheet` with this recipe (per-modal `max-w-*`, responsive padding and internal layout stay):

- **Backdrop:** `fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in` (ModalSheet keeps `backdrop-blur-sm` on its backdrop — its sheet slides in).
- **Panel:** `glass-modal rounded-3xl shadow-modal animate-modal-in w-full max-w-<size> p-6 max-h-[90vh] overflow-y-auto`; no borders on glass panels (§7 No-Line). Exceptions, kept deliberately: the ModalSheet panel stays opaque `bg-surface-container-lowest` (bottom-sheet legibility), the receipt/checkout takeover surfaces keep their own presentation, and the order-attention callout buttons inside the Orders detail modal keep their neutral/pill styling — they sit on severity-tinted banners where the primary palette would fight the callout.
- **Primary CTA:** `bg-primary text-on-primary rounded-xl hover:bg-primary-container` (no per-modal gradients; the checkout-card `from-primary-fixed-dim to-primary-fixed text-on-primary-fixed` gradient is contrast-mandated and stays).
- **Ghost/cancel:** borderless `text-on-surface-variant rounded-lg hover:bg-surface-container-high` — never destructive-styled.
- **Destructive:** `bg-error text-on-error rounded-lg hover:bg-error/90`; soft-destructive callouts `bg-error-container text-error rounded-lg hover:bg-error/20`. Never raw `text-white`.
- **In-panel text:** explicit `text-on-surface` / `text-on-surface-variant`; positive amounts `text-on-success` (§2), negatives `text-error`, voids `text-on-warning-container` — never raw palette utilities (`green-500`/`red-500`/`orange-500`/`warn`). Spring beziers come from the §5 tokens, never inline `cubic-bezier(...)`.

---

## 10. Tonal Layering

Hierarchy is built through surface elevation, not shadows:

| Level | Token | Use |
|-------|-------|-----|
| 0 | `surface` | Floor / page background |
| 1 | `surface-container-low` | Sidebar sections, background panels |
| 2 | `surface-container-lowest` | Active cards, work areas |

Shadows are reserved for interactive floating elements (modals, popups, the cart sidebar).

---

## 11. Do's and Don'ts

### Do

- Use whitespace as structure — increase padding before adding a border.
- Use Manrope for numbers — it makes currency look premium.
- Ensure all touch targets are ≥ 48 x 48px.
- Use spring bezier curves for all transitions.
- Use blue-tinted shadows, never pure gray.

### Don't

- Use opaque 1px borders for sectioning.
- Use generic drop shadows — follow the tinted shadow scale.
- Mix weights within a single price string.
- Use linear or plain `ease` timing on interactive controls (modals, drawers, buttons, cards) — use spring beziers.
- Place the logo on busy backgrounds without a scrim.

---

*This design system is the single source of truth for the ArggonStores brand. It evolves with the product — every transaction should feel fast, clear, and crafted.*
