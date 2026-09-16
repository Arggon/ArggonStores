---
type: bug
status: in_progress
id: bug-managerlayout-crashes-on-getstoreasync-failure
title: ManagerLayout crashes on GetStoreAsync failure
assignee: Arggon
branch: fix/bug-managerlayout-crashes-on-getstoreasync-failure
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T20:25:54.084Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-managerlayout-crashes-on-getstoreasync-failure
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-managerlayout-crashes-on-getstoreasync-failure.md
  Leaves live only under a story. id is the filename stem: bug-managerlayout-crashes-on-getstoreasync-failure.
  CLI `arggon create bug managerlayout-crashes-on-getstoreasync-failure` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# ManagerLayout crashes on GetStoreAsync failure

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [x] `ManagerLayout.OnInitializedAsync` wraps store subdomain resolution in try/catch; a thrown `GetStoreAsync` error no longer crashes the layout (extracted `LoadStoreSubdomainAsync`, reused by retry).
- [x] On failure the "Ver Ecommerce" link stays hidden (spec-inventory-ecommerce-link-057 invariant) and a non-blocking retry chip ("Ecommerce no disponible", `data-testid=store-subdomain-retry`) renders in the header; error logged via `ILogger`.
- [x] Retry re-invokes the same load path and recovers on success (chip disappears, link renders).
- [x] bUnit tests: throw -> layout still renders with retry chip and no link; retry click -> recovers and shows link, `GetStoreAsync` called exactly twice (`ManagerLayoutTest`).
- [x] `dotnet build` root solution green; full `ArggonStores.Web.Tests` suite green (826 passed).

## Notes

### 2026-09-16 @Arggon
Origen: ola W09 (PR #97). `ManagerLayout` no tiene try/catch alrededor de `GetStoreAsync` (`ApiClient` lanza en fallo): un error de API al cargar el layout del manager tumba la página completa. `spec-inventory-ecommerce-link-057` documenta el gap. Manejar el error con estado de UI (retry/empty).

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #107: LoadStoreSubdomainAsync con try/catch, invariant de spec-inventory-ecommerce-link-057 preservada (link oculto) + chip de retry no bloqueante, log Error. 826/826. Datapoint del flake observado (StorefrontCartStateTest.UndoRemoveAsync, 1 fallo en corrida completa, verde aislado y en 4 corridas) registrado en task-issue-26.
