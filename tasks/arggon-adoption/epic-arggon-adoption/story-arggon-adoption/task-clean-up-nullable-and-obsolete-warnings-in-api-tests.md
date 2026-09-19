---
type: task
status: in_progress
id: task-clean-up-nullable-and-obsolete-warnings-in-api-tests
title: Clean up nullable and obsolete warnings in Api tests
assignee: Arggon
branch: feat/task-clean-up-nullable-and-obsolete-warnings-in-api-tests
parent: story-arggon-adoption
labels: [tests, cleanup]
created: "2026-09-17"
updated: "2026-09-19"
claimed_at: "2026-09-19T17:03:28.379Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-clean-up-nullable-and-obsolete-warnings-in-api-tests
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-clean-up-nullable-and-obsolete-warnings-in-api-tests.md
  Leaves live only under a story. id is the filename stem: task-clean-up-nullable-and-obsolete-warnings-in-api-tests.
  CLI `arggon create task clean-up-nullable-and-obsolete-warnings-in-api-tests` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Clean up nullable and obsolete warnings in Api tests

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Inventario capturado antes del trabajo: 40 warnings únicos en `dotnet build tests/ArggonStores.Api.Tests` — 29 en el proyecto de tests (11× CS8625, 11× CS8602, 5× CS8604, 2× CS0618) y 11 en `src/` (9× CS0618, 1× CS8601, 1× SYSLIB0014).
- [x] Tests en 0 warnings de esos códigos: los 29 warnings del proyecto de tests corregidos en 6 commits incrementales, sin cambios de comportamiento (idioms: `null!` del estándar de la suite para CS8625/CS8602/CS8604; `#pragma warning disable/restore CS0618` acotado, mismo idiom ya existente en el archivo).
- [x] `dotnet build tests/ArggonStores.Api.Tests` emite 0 warnings desde `tests/`; `dotnet build --no-dependencies -p:TreatWarningsAsErrors=true` del proyecto de tests compila limpio (0 warnings / 0 errores), demostrando que warnings-como-errores es viable para Api.Tests.
- [x] Verificación sin regresiones: filtros dirigidos de las 11 clases tocadas → 144/144 passed; suite completa Api.Tests una vez al final → 1088/1088 passed, 0 failed.
- [x] Los 11 warnings restantes están en `src/` (producción, fuera del alcance de este ítem "solo tests") y quedan documentados en el comentario del ítem como hallazgo para un ítem de seguimiento.

## Notes

### 2026-09-17 @Arggon
Origen: hallazgo de PR #130. Warnings preexistentes CS8618/CS0618 (y similares) en OrderServiceTests, CustomerAccountServiceUnitTests, SaleServiceReceiptNumberUnitTests, StoreMercadoPagoResolverTests y otros de Api.Tests. Limpieza para que build -warnaslevel limpio sea viable; tocar solo tests, sin cambios de comportamiento.

### 2026-09-19 @Arggon
Limpieza completa: Api.Tests pasa de 29 warnings únicos a 0, sin cambios de comportamiento (solo tests tocados).

Inventario (dotnet build tests/ArggonStores.Api.Tests):
- ANTES: 40 únicos en total — 29 en tests/ (11x CS8625, 11x CS8602, 5x CS8604, 2x CS0618) + 11 en src/ (9x CS0618, 1x CS8601, 1x SYSLIB0014).
- DESPUÉS: 0 desde tests/; persisten los 11 de src/ (fuera de alcance de este ítem).

Idioms por clase: CS8625 = null! en el parámetro orderToken de EcommerceOrder (la propiedad es string? pero el ctor declara string; null! preserva el valor runtime null, idiom ya establecido en la suite, 69 usos previos). CS8602 = null! en la primera desreferencia por flujo (result!.Created de CreateSaleResult?, roundTrip!/deserialized! de JsonSerializer.Deserialize, Metadata![...] por Error.Metadata Dictionary<string,object>? de ErrorOr 2.1.1, list![0], Failures! de ValidateOptionsResult). CS0618 = #pragma warning disable/restore CS0618 acotado con justificación (rollback fallback, design D6), mismo idiom ya presente en StoreMercadoPagoResolverTests para las 2 semillas globales de webhook-secret.

Nota: no había warnings CS8618/CS0169/CS0649/CS0067 en el inventario actual (CustomerAccountServiceUnitTests ya está limpia).

Verificación: build del proyecto de tests con --no-dependencies -p:TreatWarningsAsErrors=true compila 0 warnings/0 errores (warnings-como-errores viable para Api.Tests). Filtros dirigidos de las 11 clases tocadas: 144/144 passed. Suite completa Api.Tests una vez al final: 1088/1088 passed, 0 failed.

Hallazgo para seguimiento (NO tocado, fuera de alcance): los 11 warnings restantes son de producción — SalesController.cs 4x CS0618 (PosSettings.MercadoPago), Program.cs 3x CS0618 + 1x SYSLIB0014 (ServicePointManager), MercadoPagoGateway.cs 1x CS0618, StoreMercadoPagoResolver.cs 1x CS0618, StoreInventoryService.cs 1x CS8601. Además el ctor de EcommerceOrder declara 'string orderToken' mientras la propiedad es 'string?' — si se corrige a 'string?' en Domain, los null! de tests podrían relajarse. Sugerencia: arggon create para limpieza de warnings en src/.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #468 — inventario 29→0 en tests con idioms establecidos de la suite (null! ya era el patron con 69 usos; pragma CS0618 acotado con justificacion del design D6 siguiendo el precedente in-file); TreatWarningsAsErrors del proyecto de tests verificado viable; filtros 144/144 + suite completa 1088/1088 (Testcontainers). Hallazgos colaterales fileados: task-clean-up-production-analyzer-warnings (11 warnings en src/ + mismatch de nullability del ctor de EcommerceOrder). Mergeado en dev.
