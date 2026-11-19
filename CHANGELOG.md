<!-- arggon:generated template="CHANGELOG.md" -->

# Changelog

All notable changes to ArggonStores-am are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- Governance migrated from OpenSpec to ArggonManager: capability specs moved
  to `ArggonManager/docs/specs/`, GitHub issues imported into the in-tree `ArggonManager/` tracker
  (with issue round-trip), agent workflow docs regenerated. The former
  `openspec/` and `.opencode/` trees are archived under `backup/2026-09-16/`.
- Tracker and product docs moved to the `ArggonManager/` v5 layout
  (`arggon migrate --layout`); path references swept across docs, templates and
  contributor guides. Bundled skills refreshed from ArggonManager 0.4.0
  (umbrella + references).
- Vendored OpenCode V2 plugin committed (`.opencode/plugins/arggon/`, ~339 KB):
  clones and worktrees load it without a local `arggon init`; that command
  still refreshes it after ArggonManager CLI upgrades.

### Added

- Product images: sellers can attach an ordered set of 1–8 images (PNG/JPEG/WebP, up to
  2 MiB each) when creating or editing a product. The storefront listing shows each
  product's primary image, the storefront product detail renders a carousel, and the POS
  product-detail modal renders the same carousel. Image bytes are stored in PostgreSQL and
  served anonymously from an immutable API URL (spec `product-images-147`, ADR-0014).
- Native OpenCode V2 integration (`arggon init`): vendored plugin (native
  `arggon` tools + TUI board), coordinator/worker/reviewer agents, `/arggon-*`
  commands, and the `.github/workflows/arggon.yml` validation gate.

### Changed

- <!-- for changes in existing functionality -->

### Deprecated

- <!-- for soon-to-be removed features -->

### Removed

- <!-- for now removed features -->

### Fixed

- Product images were blocked in deployed environments: the SWA Content-Security-Policy only
  allowed `img-src 'self' data:` plus MercadoPago's asset CDN, so the cross-origin `<img>`
  requests to the API's immutable `/api/product-images/{id}` endpoint were refused — console
  CSP errors and no image in the storefront catalog/detail or the POS modal. `img-src` now
  allows the same API origins as `connect-src`, guarded by a `StaticWebAppConfigTests` fact
  (`bug-product-images-blocked-by-csp-in-production`).

### Security

- <!-- in case of vulnerabilities -->

<!--
[1.0.0] - 2026-MM-DD — example release stub; replace dates and versions as you tag releases.
-->
