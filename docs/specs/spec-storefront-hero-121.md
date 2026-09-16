---
spec_id: storefront-hero-121
title: Storefront Hero
status: implemented
created: 2026-09-16
---

# Spec: Storefront Hero (storefront-hero-121)

## Purpose

# storefront-hero Specification

TBD — created by syncing change `storefront-hero-store-copy`. Covers the public storefront hero: tenant-configured tagline with generic fallback and conditional store hours display.

## Design

Migrated verbatim from `openspec/specs/storefront-hero/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`storefront-hero` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Hero tagline reflects store configuration
The storefront hero SHALL display the store's `FooterMessage` as the tagline when it is configured, and SHALL fall back to the generic default copy ("Directo del campo a tu mesa...") when it is absent or empty.

#### Scenario: Store with configured tagline
- **WHEN** the public store for the visited subdomain has a non-empty `FooterMessage`
- **THEN** the hero tagline shows that message instead of the generic copy

#### Scenario: Store without configured tagline
- **WHEN** the public store has no `FooterMessage` (null or empty)
- **THEN** the hero tagline shows the generic default copy

### Requirement: Public store endpoint returns footer message
The public store endpoint (`GET /api/public/stores/{subdomain}`) SHALL include the store's `FooterMessage` in the `PublicStoreDto` response.

#### Scenario: Footer message mapped in API response
- **WHEN** a store with a non-empty `FooterMessage` is requested by subdomain
- **THEN** the response DTO contains that value in `footerMessage`

#### Scenario: Footer message null in API response
- **WHEN** a store without `FooterMessage` is requested by subdomain
- **THEN** the response DTO contains `null` in `footerMessage` and the request succeeds

### Requirement: Hero shows store hours when configured
The storefront hero SHALL display the store's `Hours` when configured and SHALL NOT render an hours element when they are absent.

#### Scenario: Store with hours
- **WHEN** the public store has a non-empty `Hours` value
- **THEN** the hero shows the hours text

#### Scenario: Store without hours
- **WHEN** the public store has no `Hours` value
- **THEN** no hours element is rendered in the hero

### Verification checklist

- [ ] Hero tagline reflects store configuration — scenarios below stay green
- [ ] Public store endpoint returns footer message — scenarios below stay green
- [ ] Hero shows store hours when configured — scenarios below stay green

