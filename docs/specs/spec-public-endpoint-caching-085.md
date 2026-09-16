---
spec_id: public-endpoint-caching-085
title: Public Endpoint Caching
status: implemented
created: 2026-09-16
---

# Spec: Public Endpoint Caching (public-endpoint-caching-085)

## Purpose

# Public Endpoint Caching Specification

Cache the anonymous public catalog and store reads — with response cache headers for shared caches and a server-side output cache — so repeated reads are cheap, only successful responses are reused, and no store ever receives another store's data.

## Design

Migrated verbatim from `openspec/specs/public-endpoint-caching/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`public-endpoint-caching` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Public catalog reads carry cache headers
The anonymous public read endpoints (`GET /api/storefront/products`, `GET /api/storefront/categories`, `GET /api/public/stores`, `GET /api/public/stores/{subdomain}`) SHALL include cache headers on successful responses that allow shared caches to reuse them for a configurable duration, defaulting to 60 seconds.

#### Scenario: Successful categories read is cacheable
- **WHEN** `GET /api/storefront/categories` returns 200 for a valid store
- **THEN** the response includes a `Cache-Control` header that allows public caching with the configured max age

#### Scenario: Cache duration is configurable
- **WHEN** the application starts with a configured public-read cache duration
- **THEN** the cache headers of the public read endpoints SHALL reflect the configured duration
- **AND** they SHALL default to 60 seconds if not configured

### Requirement: Public catalog reads are served from a server-side cache
Repeated identical requests to the public read endpoints within the cache duration SHALL be served without re-executing the underlying catalog or store queries. Only successful (200) responses SHALL be cached, and different request targets (path or query string) SHALL be cached independently so no store receives another store's data.

#### Scenario: Repeated read within the cache duration
- **WHEN** the same categories request is made twice within the cache duration
- **THEN** the second response is served from the server-side cache without querying the catalog again

#### Scenario: Different stores are cached independently
- **WHEN** categories are requested for store A and then for store B
- **THEN** each store's response is cached and served independently
- **AND** store B never receives store A's categories

#### Scenario: Error responses are not cached
- **WHEN** the products list returns 404 for an unknown store
- **THEN** that response is not stored in the server-side cache
- **AND** a subsequent request for a valid store is processed normally

#### Scenario: Cached entries expire
- **WHEN** the cache duration elapses since a response was cached
- **THEN** the next request re-executes the underlying query and refreshes the cached response

### Verification checklist

- [ ] Public catalog reads carry cache headers — scenarios below stay green
- [ ] Public catalog reads are served from a server-side cache — scenarios below stay green

