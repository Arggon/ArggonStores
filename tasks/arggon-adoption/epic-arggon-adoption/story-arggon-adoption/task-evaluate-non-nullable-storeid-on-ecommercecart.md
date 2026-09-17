---
type: task
status: in_progress
id: task-evaluate-non-nullable-storeid-on-ecommercecart
title: Evaluate non-nullable StoreId on EcommerceCart
assignee: Arggon
branch: feat/task-evaluate-non-nullable-storeid-on-ecommercecart
parent: story-arggon-adoption
labels: [api, architectural-debt]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:23.484Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-evaluate-non-nullable-storeid-on-ecommercecart
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-evaluate-non-nullable-storeid-on-ecommercecart.md
  Leaves live only under a story. id is the filename stem: task-evaluate-non-nullable-storeid-on-ecommercecart.
  CLI `arggon create task evaluate-non-nullable-storeid-on-ecommercecart` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Evaluate non-nullable StoreId on EcommerceCart

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Analyzed whether a cart without a store can exist (creation paths, entity history, data shape) — conclusion: no (evidence in Notes).
- [x] Decision recorded: option (a) — `EcommerceCart.StoreId` migrated to non-nullable.
- [x] Migration `20260917182724_MakeEcommerceCartStoreIdRequired`: deletes unreachable NULL-StoreId dead rows (items cascade via FK), then sets the column NOT NULL.
- [x] `!.Value` pattern removed (`CartService.GetUnitTypesByProductIdAsync`); compile-driven solution sweep found no other cart-StoreId null-handling sites.
- [x] Wire contract unchanged: `EcommerceCartDto` / `PublicCartDto` / shared DTOs never exposed StoreId; no cart spec mentions StoreId nullability.
- [x] `dotnet build` (root `ArggonStores.slnx`) green; Api.Tests 1062/1062 (Testcontainers PostgreSQL — applies the migration chain) and Web.Tests 1253/1253 green; E2E timeouts investigated and ruled out as load flake (see Notes).

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #136 (task-issue-51). EcommerceCart.StoreId es Guid? y el código termina haciendo !.Value tras checks manuales — nullabilidad recurrente incómoda. Evaluar (con migración si aplica) hacerla non-nullable, o documentar por qué es nullable (carritos sin tienda?). Impacto: entity config, repos y tests.

### 2026-09-17 @Arggon — analysis and decision (implementation)

**Decision: option (a).** `EcommerceCart.StoreId` is now `Guid` (non-nullable). Evidence that NULL-StoreId carts cannot legitimately exist:

1. **Single creation path, always store-scoped.** The only production code constructing `EcommerceCart` is `CartService.UpsertCartAsync` (`new EcommerceCart(Guid.NewGuid(), storeId, now)`); the domain constructor takes a non-nullable `Guid storeId`. That `storeId` comes from `StorefrontController.ResolveRequiredStoreAsync`, which rejects the request (400/404) unless the subdomain resolves to an active store. The data seeder never writes carts and no raw SQL touches `"EcommerceCarts"`.
2. **NULL carts are unreachable, i.e. dead data.** Every read/update/delete/order path (`CartService.GetCartByIdAsync/UpsertCartAsync/DeleteCartAsync`, `OrderService.CreateOrderAsync`, `CartRepository.GetByStoreIdAsync`) matches `cart.StoreId != storeId` against a required store id — a NULL-StoreId cart surfaces as "not found" everywhere and can never re-enter circulation.
3. **History closes the data question.** The entity was born 2026-04-15 (a84fbfa7) *without* StoreId; `Guid? StoreId` was added 2026-04-27 (a3eecf24) while cart creation was not yet store-scoped; store-scoped creation landed 2026-04-28 (31a19c78); `InitialCreate` (2026-04-29) already carried the nullable column. Every database managed by migrations starts at InitialCreate — after the fix — so no NULL rows can exist in any migrations-managed DB. The only theoretical NULLs are dev-era carts from the 2026-04-27..28 window on a database that predates migrations; such a database cannot apply InitialCreate over existing tables, and guest carts are ephemeral besides.

**Migration** (`20260917182724_MakeEcommerceCartStoreIdRequired`): deletes any NULL-StoreId rows before `ALTER COLUMN "StoreId" SET NOT NULL` (documented in the migration; items cascade via FK). No `Guid.Empty` backfill — a fake store id would silently corrupt ownership semantics, whereas the delete only removes rows no API path can reach.

**Code sweep**: removed the single `cart.StoreId!.Value` (`CartService.GetUnitTypesByProductIdAsync` — reached only after the `StoreId != storeId` guard). A compile-driven sweep found no other cart-StoreId null-handling patterns. `EcommerceOrder.StoreId` nullability (orders carry their own nullable store handling) is a separate concern, out of scope here.

**Test evidence**: Api.Tests 1062/1062 (Testcontainers PostgreSQL applies the migration chain, exercising the new migration) and Web.Tests 1253/1253 green. The root solution also carries `ArggonStores.E2E.Tests` (Playwright against an Aspire-hosted stack): whole-solution runs show intermittent E2E timeouts waiting for Blazor WASM boot (4/8 when E2E overlaps the Testcontainers suite; 6/8 on a suite-only run). Ruled out as a regression of this change: the failing tests differ between runs; both previously-failing `PosOrderJourneyTests` pass in isolation on this branch (2/2, 9 s); the Aspire-hosted API boots, migrates and seeds with the new schema (sign-in, storefront cart and checkout journeys pass); and the same suite passed 8/8 on an idle dev checkout — machine-load flake in headless WASM boot under concurrent suites, not related to the schema change.

### handoff 2026-09-17 @Arggon — next: Draft PR #201 (base dev) awaits coordinator code review. Analysis + decision + evidence recorded in Acceptance/Notes. EcommerceOrder.StoreId nullability is a separate, unfollowed concern — candidate …
- branch: feat/task-evaluate-non-nullable-storeid-on-ecommercecart

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED - opcion (a) implementada. PR #201: investigacion rigurosa (unico path de creacion siempre store-scoped; NULLs inalcanzables como dead data; analisis historico: la nullable nacio UN DIA antes de que existiera creacion store-scoped, y las DB manejadas por migraciones arrancan en InitialCreate ya con el fix). Migracion MakeEcommerceCartStoreIdRequired con borrado de filas NULL inalcanzables + SET NOT NULL, sin el backfill falso Guid.Empty que EF sugeria (habria corrompido la semantica de ownership); !.Value barrido. 1062 Api + 1253 Web. Hallazgos archivados: E2E tests ausentes del listado de AGENTS.md + flakeys bajo suites concurrentes; EcommerceOrder.StoreId tiene el mismo smell nullable (follow-up aparte).
