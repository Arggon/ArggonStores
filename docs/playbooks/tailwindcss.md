---
playbook_id: tailwindcss
version: 4.x (@tailwindcss/cli ^4.3.3)
researched: 2026-09-16
status: current
---

# tailwindcss playbook (tailwindcss)

Technology playbook: the chosen version and the current best practices for
Tailwind CSS in ArggonStores-am. Research date: **2026-09-16**. Sources are
dated inline; re-verify via `arggon playbook status` (stale after 90 days).

## Setup

- **Version**: Tailwind CSS **v4** line — repo pins
  `@tailwindcss/cli ^4.3.3` + `tailwindcss ^4.2.4` (dev dependencies of
  `src/blazor/ArggonStores.Web/package.json`). Upstream latest at research
  time: v4.2.x stable with v4.3 rolling out ([GitHub
  releases](https://github.com/tailwindlabs/tailwindcss/releases),
  [blog](https://tailwindcss.com/blog), both accessed 2026-09-16) — the
  caret ranges already cover it.
- **Build**: v4 CLI compiles `Styles/app.css` → `wwwroot/css/app.css`,
  scanning `*.razor`/`*.html`. From `src/blazor/ArggonStores.Web`:
  `npm run build:css` (one-shot) / `npm run watch:css` (dev). Requires
  Node.js 22+.
- **v4 model**: CSS-first configuration — design tokens live in
  `@theme` custom properties, **no `tailwind.config.js`**
  ([v4 announcement](https://tailwindcss.com/blog/tailwindcss-v4),
  [upgrade guide](https://tailwindcss.com/docs/upgrade-guide), accessed
  2026-09-16).

## Conventions

- **`DESIGN.md` is the token source of truth** ("Cart Arc" system: dark
  theme, grain texture, spring animations, tinted shadows); the `@theme`
  block in `Styles/app.css` mirrors those tokens.
- **Zero hardcoded hex colors** in components — always the `@theme` custom
  properties (e.g. `bg-surface`, `text-on-dark`), matching the rule in
  `docs/engineering.md`.
- Browser floor per upstream: Safari 16.4+, Chrome 111+, Firefox 128+
  ([upgrade guide](https://tailwindcss.com/docs/upgrade-guide), accessed
  2026-09-16).

## Testing

CSS has no unit tests here; visual verification happens through the bUnit
component tests (`tests/ArggonStores.Web.Tests`) asserting classes/tokens,
and manual smoke via playwright cli after token changes.

## Security

- No runtime JS shipped by Tailwind (compile-time only); supply-chain risk
  is the npm dev-dependency tree — keep `@tailwindcss/cli` within the
  pinned caret range and let Dependabot PRs drive bumps.

## Upgrade policy

Re-research when `arggon playbook status` flags this file stale (90 days)
or before a major (v5) announcement. Bump within v4.x via the package.json
caret ranges; after re-research run
`arggon playbook refresh tailwindcss --version <v>`.
