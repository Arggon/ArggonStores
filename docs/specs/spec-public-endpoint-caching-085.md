---
spec_id: public-endpoint-caching-085
title: Public Endpoint Caching
status: implemented
created: 2026-09-16
---

# Spec: Public Endpoint Caching (public-endpoint-caching-085)

## Purpose

Anonymous storefront catalog and public store reads are the hottest traffic in the system (every shopper page load, no authentication). Without caching, each of those reads re-executes catalog and store queries, and a traffic spike translates directly into database load. This capability puts two layers in front of the public reads — `Cache-Control` headers for shared caches (future CDN) and a server-side output cache — so repeated reads are cheap. Invariants: only successful (200) responses are reused, different request targets (path or query string) are cached independently, and no store ever receives another store's data.

_Migrated from `openspec/specs/public-endpoint-caching/spec.md` (2026-09-16)._

## Synopsis

The anonymous public read endpoints (`GET /api/storefront/products`, `GET /api/storefront/categories`, `GET /api/public/stores`, `GET /api/public/stores/{subdomain}`) SHALL emit `Cache-Control` headers on successful responses that allow shared caches to reuse them for a configurable duration, defaulting to 60 seconds (`Caching:PublicReadSeconds`). The same endpoints SHALL be served from a server-side output cache whose TTL and the header duration derive from that one configuration value, so the two layers never diverge. Only 200 responses SHALL be cached; error responses SHALL carry `no-store`. The server-side cache key SHALL include the full query string, so requests for different stores (different `subdomain`) are cached independently and store B never receives store A's data. Cached entries SHALL expire after the configured duration, after which the next request re-executes the underlying query.

## Acceptance criteria

### Requirement: Public catalog reads carry cache headers
The anonymous public read endpoints (`GET /api/storefront/products`, `GET /api/storefront/categories`, `GET /api/public/stores`, `GET /api/public/stores/{subdomain}`) SHALL include cache headers on successful responses that allow shared caches to reuse them for a configurable duration, defaulting to 60 seconds.

#### Scenario: Successful categories read is cacheable
- **WHEN** `GET /api/storefront/categories` returns 200 for a valid store
- **THEN** the response includes a `Cache-Control` header that allows public caching with the configured max age

#### Scenario: Cache duration is configurable
- **WHEN** the application starts with `Caching:PublicReadSeconds` configured
- **THEN** the cache headers of the public read endpoints SHALL reflect the configured duration
- **AND** they SHALL default to 60 seconds when the configuration value is absent

#### Scenario: Error responses carry no cache directive
- **WHEN** a public read endpoint responds 404 (unknown store) or 400 (missing subdomain)
- **THEN** the response `Cache-Control` header SHALL be rewritten to `no-store`
- **AND** shared caches SHALL NOT pin the error response for the profile duration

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
- **WHEN** the products list returns 404 for an unknown store (per the `storefront-unknown-store-contract-126` resolution contract)
- **THEN** that response is not stored in the server-side cache
- **AND** a subsequent request for a valid store is processed normally

#### Scenario: Cached entries expire
- **WHEN** the cache duration elapses since a response was cached
- **THEN** the next request re-executes the underlying query and refreshes the cached response

#### Scenario: Cached response varies by Origin
- **WHEN** the CORS-enabled API receives the same public read from two different origins
- **THEN** each origin is served its own cached response
- **AND** a cached response computed for one origin is never replayed with another origin's `Access-Control-Allow-Origin`

### Verification checklist

- [ ] Public catalog reads carry cache headers — scenarios below stay green
- [ ] Public catalog reads are served from a server-side cache — scenarios below stay green
