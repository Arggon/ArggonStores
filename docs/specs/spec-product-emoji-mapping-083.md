---
spec_id: product-emoji-mapping-083
title: Product Emoji Mapping
status: implemented
created: 2026-09-16
---

# Spec: Product Emoji Mapping (product-emoji-mapping-083)

## Purpose

The storefront has no product photography; emojis are its product imagery, on product cards and cart line items alike. Each store's catalog uses free-text Spanish names and categories, so the mapping must resolve an emoji from those strings alone, with a deterministic priority (name rule, then category, then a neutral default) and a single canonical implementation so every surface renders the same glyph for the same product. Invariant: adding a surface never forks the mapping — components call the one shared mapper (`ProductEmoji.GetEmoji(name, category)`).

## Synopsis

A single shared mapper (`ProductEmoji.GetEmoji`) resolves the emoji for every storefront surface — product cards and cart line items — from the product name and category name, matched case-insensitively at word boundaries: a keyword matches whole words only (tolerating a trailing plural "s"), so "pan" matches "pan" and "panes" but never "panceta". Name rules are evaluated first, in a fixed order; when no name rule matches, an exact category table (carnicería, verduras, frutas, lácteos, bebidas, panadería, snacks/golosinas, congelados, limpieza, higiene) — applied to the trimmed category name — supplies the emoji; anything else falls back to the shopping-cart emoji 🛒. Some name rules also consult the category (e.g. the fruit rule), and the category name may be null, in which case only the name rules apply.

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

### Requirement: Missing category degrades to name-only matching
When the category name is null or empty (for example a cart line whose product is not on the currently loaded catalog page, so no category lookup is available), the mapping SHALL still resolve from the name rules alone and SHALL never fail or return an empty glyph.

#### Scenario: Cart line without a resolvable category
- **WHEN** a cart line item's category lookup yields no match for the product id
- **THEN** the emoji is resolved from the product name alone, falling back to 🛒 when no name rule matches

### Requirement: Name keywords match at word boundaries
Name and category keywords SHALL match whole words only, case-insensitively, tolerating a trailing plural "s". A keyword embedded inside a larger word SHALL NOT trigger its rule. The category name SHALL be trimmed before the exact category fallback applies.

#### Scenario: Keyword inside a larger word does not match
- **WHEN** a product named "Panceta Ahumada" in category "Carnicería" is displayed (the name contains "pan")
- **THEN** the bread emoji is not shown; the category's meat emoji is shown instead

#### Scenario: Plural product name still matches
- **WHEN** a product named "Manzanas Rojas" is displayed
- **THEN** the apple emoji is shown (whole-word match tolerates the plural "s")

#### Scenario: Category with surrounding whitespace still matches
- **WHEN** a product with no name-rule match has category "  Limpieza  "
- **THEN** the cleaning emoji is shown (category is trimmed before the fallback)

### Verification checklist

- [ ] Single canonical product emoji mapping — scenarios below stay green
- [ ] Name match takes priority over category — scenarios below stay green
- [ ] Category-based fallback applies consistently — scenarios below stay green
- [ ] Missing category degrades to name-only matching — scenarios below stay green
- [ ] Name keywords match at word boundaries — scenarios below stay green

