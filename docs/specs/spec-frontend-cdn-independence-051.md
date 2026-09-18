---
spec_id: frontend-cdn-independence-051
title: Frontend CDN Independence
status: implemented
created: 2026-09-16
---

# Spec: Frontend CDN Independence (frontend-cdn-independence-051)

## Purpose

The POS frontend holds authentication tokens, so any script it loads is inside the trust boundary. Loading scripts, styles, or fonts from third-party CDNs would let a CDN compromise or outage inject code into clients or break the UI. This capability covers asset provenance for the Blazor WASM frontend: all JavaScript from the application origin, fonts vendored into `wwwroot/fonts` with a SHA-256 provenance manifest (`fonts/README.md`), and no third-party script origins or SRI attributes left to maintain — the precondition for a strict Content-Security-Policy later.

## Synopsis

The POS `index.html` loads every script from the application's own origin; no third-party script CDN is referenced or required, so no `integrity`/`crossorigin` attributes remain to maintain. Material Symbols Outlined, Inter, and Manrope render from self-hosted font files under `wwwroot/fonts`, and every vendored font file is recorded in the fonts manifest with its upstream family, exact version, source URL, and SHA-256 hash. Blocking all third-party origins therefore has no effect on the POS: it loads, renders icons as glyphs, and functions normally.

## Acceptance criteria

### Requirement: POS frontend loads scripts from its own origin
The POS frontend (`index.html`) SHALL load all JavaScript from the application's own origin. No third-party script origins (e.g., `cdn.jsdelivr.net`) SHALL be required for the POS to load and function.

#### Scenario: Normal load
- **WHEN** a user opens the POS in a browser
- **THEN** all executed scripts are served from the application origin and no requests are made to third-party script CDNs (the dead OpenTelemetry browser scripts are removed — they never loaded; permanent-removal decision recorded in `task-issue-24`; upstream design archived under `backup/2026-09-16/openspec/changes/archive/2026-09-11-add-sri-selfhost-cdn-assets/design.md`)

#### Scenario: Third-party origins blocked
- **WHEN** the browser blocks all requests to third-party CDNs
- **THEN** the POS still loads, renders, and functions without console errors caused by missing scripts

### Requirement: POS icons render without third-party font origins
The POS SHALL render Material Symbols Outlined icons from font assets served by the application's own origin.

#### Scenario: Icons render offline from third parties
- **WHEN** the browser blocks requests to `fonts.googleapis.com` and `fonts.gstatic.com`
- **THEN** Material Symbols icons render as glyphs (not ligature text such as `close` or `add`) across the UI

### Requirement: Vendored assets are traceable to upstream sources
Every third-party asset vendored into `wwwroot/` SHALL be recorded with its upstream package name and exact version.

#### Scenario: Audit of vendored assets
- **WHEN** a maintainer reviews the vendored asset directory
- **THEN** a manifest lists each file's source package, version, and origin URL

### Requirement: No CDN SRI left to maintain
After this change, the frontend SHALL NOT rely on Subresource Integrity attributes for third-party scripts, because no third-party script origins remain.

#### Scenario: index.html review
- **WHEN** `index.html` is inspected
- **THEN** no `<script>` tag references an external origin, and no `integrity`/`crossorigin` attributes are required

### Verification checklist

- [ ] POS frontend loads scripts from its own origin — scenarios below stay green
- [ ] POS icons render without third-party font origins — scenarios below stay green
- [ ] Vendored assets are traceable to upstream sources — scenarios below stay green
- [ ] No CDN SRI left to maintain — scenarios below stay green

