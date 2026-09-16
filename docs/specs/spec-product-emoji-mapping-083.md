---
spec_id: product-emoji-mapping-083
title: Product Emoji Mapping
status: implemented
created: 2026-09-16
---

# Spec: Product Emoji Mapping (product-emoji-mapping-083)

## Purpose

# product-emoji-mapping Specification

TBD - created by archiving change consolidate-product-emoji. Update Purpose after archive.

## Design

Migrated verbatim from `openspec/specs/product-emoji-mapping/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`product-emoji-mapping` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Single canonical product emoji mapping
The storefront SHALL use one canonical mapping from product to emoji for all product representations (product cards and cart line items). Duplicate per-component mappings SHALL NOT exist.

#### Scenario: Mapping is shared across product surfaces
- **WHEN** the storefront renders a product card or a cart line item
- **THEN** the emoji shown is produced by the same canonical mapping

### Requirement: Name match takes priority over category
The mapping SHALL determine the emoji by matching the product name first; if no name rule matches, it SHALL fall back to the product category; if neither matches, it SHALL use a default shopping-cart emoji.

#### Scenario: Product name matches a rule
- **WHEN** a product named "Manzana Roja" is displayed regardless of its category
- **THEN** the apple emoji is shown (name match wins over any category rule)

#### Scenario: Only the category matches
- **WHEN** a product with no name-rule match belongs to the "Carnicería" category
- **THEN** the category's emoji (meat) is shown

#### Scenario: Neither name nor category matches
- **WHEN** a product matches no rule at all
- **THEN** the default shopping-cart emoji is shown

### Requirement: Category-based fallback applies consistently
The category fallback SHALL apply to every storefront surface, including cart line items, which previously used a name-only mapping.

#### Scenario: Cart line item benefits from category fallback
- **WHEN** the cart contains a product whose name matches no rule but whose category does
- **THEN** the category emoji is shown instead of the default

### Verification checklist

- [ ] Single canonical product emoji mapping — scenarios below stay green
- [ ] Name match takes priority over category — scenarios below stay green
- [ ] Category-based fallback applies consistently — scenarios below stay green

