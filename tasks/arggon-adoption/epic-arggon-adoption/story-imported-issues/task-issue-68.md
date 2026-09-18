---
type: task
status: in_progress
id: task-issue-68
title: "issue #68: Nit: single-source storefront hero default tagline into a const"
assignee: Arggon
branch: feat/task-issue-68
parent: story-imported-issues
labels: []
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T23:12:14.727Z"
issue: 68
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-68
---
Found during #275.

The fallback copy "Directo del campo a tu mesa..." is an inline string literal in `Storefront.razor:34`. A `const string DefaultTagline` would keep it greppable and prevent drift with the bUnit substring assertions. Cosmetic.

Also optional: consolidate the duplicate `GetPublicStoreAsync` mock setup in `StorefrontPageTest` constructor vs the new `SetupStore` helper.

Labels suggested: tech-debt, priority-low

## Context

GitHub issue #330 (imported here from the original repo's issue #68), found during #275. The storefront hero tagline fallback ("Directo del campo a tu mesa. Cada pieza seleccionada con cuidado para garantizar la mejor calidad y sabor.") lived as an inline string literal in `Storefront.razor:34`, while the bUnit hero tests asserted only on the "Directo del campo" substring — two copies of the same copy that could drift silently. Verified no other hero shares this default (`StoreDetails.razor` only hosts the admin FooterMessage textarea).

## Acceptance

- [x] `internal const string DefaultHeroTagline` single-sources the fallback in the `Storefront` code-behind (`Storefront.razor.cs`), following the page's existing const idiom (`activeChipClass`/`idleChipClass`); `internal` + the existing `InternalsVisibleTo ArggonStores.Web.Tests` lets tests assert on it. `AppRoutes` was rejected as home — it is scoped to route definitions.
- [x] `Storefront.razor` renders `DefaultHeroTagline` instead of the inline literal (only the tagline line touched).
- [x] bUnit tests `Hero_ShowsStoreFooterMessage_WhenSet` and `Hero_ShowsFallbackMessage_WhenFooterMessageMissing` assert on `Storefront.DefaultHeroTagline` — no magic strings; the old substring assertion is upgraded to the exact const, which is now drift-proof by construction.
- [x] `dotnet build` clean (0 errors) and `dotnet test tests/ArggonStores.Web.Tests` green: 1384/1384 passed.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #68

### 2026-09-18 @Arggon
Implemented on feat/task-issue-68. Extracted internal const string DefaultHeroTagline into the Storefront code-behind (Storefront.razor.cs) — the page's existing const idiom (activeChipClass/idleChipClass); AppRoutes was rejected since it is scoped to route definitions. The .razor markup now renders the const and both bUnit hero tests (Hero_ShowsStoreFooterMessage_WhenSet, Hero_ShowsFallbackMessage_WhenFooterMessageMissing) assert on Storefront.DefaultHeroTagline via the existing InternalsVisibleTo ArggonStores.Web.Tests, eliminating the 'Directo del campo' magic substring — the old substring assert was upgraded to the exact const, drift-proof by construction. Verified StoreDetails.razor does not share the default (admin FooterMessage textarea only). Suite: dotnet build clean, dotnet test tests/ArggonStores.Web.Tests 1384/1384 green. The optional GetPublicStoreAsync mock-setup consolidation (constructor vs SetupStore) was left untouched: that file region is being edited in parallel by another agent. PR opened against dev.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #449 — const en el code-behind siguiendo el idiom de la pagina (activeChipClass/idleChipClass), internal + InternalsVisibleTo para los asserts; 3 duplicados → 1; asserts ahora contra la const exacta (mas estrictos); scope disciplinado (mock duplicado de GetPublicStoreAsync dejado como out-of-scope documentado por colision con el agente de fixtures). Suite 1384/1384. Mergeado en dev. Issue GH #330 cerrado.
