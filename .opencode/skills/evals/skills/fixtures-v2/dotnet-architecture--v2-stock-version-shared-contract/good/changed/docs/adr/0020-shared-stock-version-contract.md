# ADR-0020: A single shared StockVersionResponse contract

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

The stock-version endpoint returned an anonymous object server-side while the Blazor client deserialized into its own local StockVersionResponse in Web Models, so the two wire shapes could drift silently.

## Decision

StockVersionResponse is defined once as a sealed record in ArggonStores.Shared (Store or Inventory feature folder) with a single string StockVersion member. StoresController.GetStockVersion returns that typed contract and StockVersionService deserializes the same shared type; the Blazor-local duplicate is removed and the api/stores/{storeId}/version route is unchanged.

## Consequences

One definition to evolve for both sides. Any future contract change is made in Shared and picked up by Api and Blazor together.
