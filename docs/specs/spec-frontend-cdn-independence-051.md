---
spec_id: frontend-cdn-independence-051
title: Frontend CDN Independence
status: implemented
created: 2026-09-16
---

# Spec: Frontend CDN Independence (frontend-cdn-independence-051)

## Purpose

# Frontend CDN Independence Specification

The POS frontend must load all scripts, styles, and fonts from its own origin so that compromise or outage of third-party CDNs cannot inject code into clients (including the POS, which holds auth tokens) or degrade the UI. This capability covers asset provenance (vendored fonts with manifests) and the absence of third-party script origins, enabling strict Content-Security-Policy in the future.

## Design

Migrated verbatim from `openspec/specs/frontend-cdn-independence/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`frontend-cdn-independence` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: POS frontend loads scripts from its own origin
The POS frontend (`index.html`) SHALL load all JavaScript from the application's own origin. No third-party script origins (e.g., `cdn.jsdelivr.net`) SHALL be required for the POS to load and function.

#### Scenario: Normal load
- **WHEN** a user opens the POS in a browser
- **THEN** all executed scripts are served from the application origin and no requests are made to third-party script CDNs (the OpenTelemetry browser scripts are removed — they never loaded; see design.md)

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

