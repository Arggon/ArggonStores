---
spec_id: infrastructure-react-removal-054
title: Infrastructure React Removal
status: implemented
created: 2026-09-16
---

# Spec: Infrastructure React Removal (infrastructure-react-removal-054)

## Purpose

This is a completed-refactor record: the deprecated React e-commerce frontend at `src/web/` was removed so the project has a single frontend (Blazor WASM), eliminating a dead code path that still consumed maintenance and confused tooling. Today the spec is the invariant guard that no React source, no dangling reference to `src/web/`, and no resulting build break ever returns.

## Synopsis

`src/web/` does not exist and no `.tsx`/`.jsx` files remain anywhere in the repository. No active source file (`.cs`, `.csproj`, `.razor`, `.ts`, `.yaml`) references the deleted `src/web/` directory. The .NET API solution and the Blazor WASM project build successfully — a reintroduced reference to the deleted directory fails the build and therefore CI.

## Acceptance criteria

### Requirement: src/web/ directory deleted

The entire `src/web/` directory SHALL be deleted — all source files, configuration, build artifacts, and infrastructure files.

#### Scenario: src/web/ directory does not exist
- **GIVEN** the repository
- **WHEN** I check for `src/web/`
- **THEN** the directory does not exist

#### Scenario: No React source files remain
- **GIVEN** the repository
- **WHEN** I search for `.tsx` or `.jsx` files
- **THEN** zero matches are found anywhere in the repository

### Requirement: No orphaned React references in active source code

After deletion, no active source file (`.cs`, `.csproj`, `.razor`, `.ts`, `.yaml`) SHALL contain import/require statements or path references pointing to the deleted `src/web/` directory.

#### Scenario: No broken imports in .NET projects
- **GIVEN** any `.cs` or `.csproj` file in `src/api/`
- **WHEN** I search for `src/web`
- **THEN** zero matches are found

#### Scenario: No broken references in Blazor project
- **GIVEN** any file in `src/blazor/`
- **WHEN** I search for `src/web`
- **THEN** zero matches are found

### Requirement: Active projects remain buildable

The deletion of `src/web/` SHALL NOT break the build of any remaining project. Both the .NET API solution and the Blazor WASM project MUST compile successfully; any change that reintroduces a reference to the deleted directory fails the build and is rejected by CI.

#### Scenario: .NET API solution builds
- **GIVEN** `src/web/` has been deleted
- **WHEN** I run `dotnet build`
- **THEN** the build succeeds with zero errors

#### Scenario: Blazor WASM project builds
- **GIVEN** `src/web/` has been deleted
- **WHEN** I run `dotnet build` on `src/blazor/ArggonStores.Web/`
- **THEN** the build succeeds with zero errors

#### Scenario: Dangling reference fails the build
- **WHEN** an active project file references the deleted `src/web/` path
- **THEN** the build (and therefore CI) fails, preventing the regression from merging

### Verification checklist

- [ ] src/web/ directory deleted — `test ! -d src/web` passes; `find . -name "*.tsx" -o -name "*.jsx"` (excluding `node_modules`) returns nothing
- [ ] No orphaned React references in active source code — `grep -r "src/web" src/ --include="*.cs" --include="*.csproj" --include="*.razor"` returns nothing
- [ ] Active projects remain buildable — `dotnet build` (root `ArggonStores.slnx`) succeeds with zero errors

*Migrated from `openspec/specs/infrastructure/react-removal.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`. Historical refactor-completion record (React removal, pre-2026); retained as an invariant guard.*
