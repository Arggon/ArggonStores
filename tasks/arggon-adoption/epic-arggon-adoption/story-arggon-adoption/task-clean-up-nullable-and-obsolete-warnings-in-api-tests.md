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
