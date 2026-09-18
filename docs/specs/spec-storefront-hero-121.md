---
spec_id: storefront-hero-121
title: Storefront Hero
status: implemented
created: 2026-09-16
---

# Spec: Storefront Hero (storefront-hero-121)

## Purpose

Each storefront is a tenant's public face, identified by its store subdomain. The hero is the first thing a shopper sees, so it must speak with the tenant's voice — a store-configured tagline and hours — while never rendering as broken or empty when a tenant has not configured them. This capability covers how the hero derives its copy from the public store data (`FooterMessage`, `Hours`), the generic fallbacks that keep the page presentable for unconfigured stores, and the API contract (`PublicStoreDto`) that carries that configuration anonymously.

## Synopsis

The hero shows the store's name as its heading and its `FooterMessage` as the tagline whenever that message is non-empty, falling back to the fixed generic copy ("Directo del campo a tu mesa...") when it is null, empty, or whitespace. The store's `Hours` are rendered below the tagline only when configured; no hours element exists otherwise. The public store data (including both fields) travels in the `PublicStoreDto` returned by `GET /api/public/stores/{subdomain}` and is loaded once per page visit by the storefront page initialization (fetch ownership in `storefront-catalog-pagination-119`). The tagline fallback applies whenever the store data is absent — including when the store fetch itself failed.

## Acceptance criteria

### Requirement: Hero tagline reflects store configuration
The storefront hero SHALL display the store's `FooterMessage` as the tagline when it is configured, and SHALL fall back to the generic default copy ("Directo del campo a tu mesa...") when it is null, empty, or whitespace.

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

### Requirement: Hero degrades when the store fetch fails
When the public store fetch fails or returns no data, the hero SHALL still render using the generic heading ("Productos Frescos") and default tagline copy, the catalog SHALL continue to load, and prices SHALL format with the default "$" currency symbol; the failure SHALL be logged but SHALL NOT block the page.

#### Scenario: Store fetch fails
- **WHEN** the public store request fails while the catalog still loads
- **THEN** the hero renders with the generic heading and default tagline and no hours element

### Verification checklist

- [ ] Hero tagline reflects store configuration — scenarios below stay green
- [ ] Public store endpoint returns footer message — scenarios below stay green
- [ ] Hero shows store hours when configured — scenarios below stay green
- [ ] Hero degrades when the store fetch fails — scenarios below stay green

