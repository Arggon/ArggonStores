---
type: task
status: in_progress
id: task-clean-up-production-analyzer-warnings
title: "Limpiar 11 warnings de analizadores en src/ (CS0618 x9, SYSLIB0014, CS8601) + mismatch nullability ctor EcommerceOrder"
assignee: Arggon
branch: feat/task-clean-up-production-analyzer-warnings
parent: story-imported-issues
labels: [api, cleanup]
created: "2026-09-19"
updated: "2026-09-19"
claimed_at: "2026-09-19T17:37:40.771Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-clean-up-production-analyzer-warnings
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-clean-up-production-analyzer-warnings.md
  Leaves live only under a story. id is the filename stem: task-clean-up-production-analyzer-warnings.
  CLI `arggon create task clean-up-production-analyzer-warnings` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Limpiar 11 warnings de analizadores en src/ (CS0618 x9, SYSLIB0014, CS8601) + mismatch nullability ctor EcommerceOrder

## Context

Limpieza de analizadores (inventario del PR #468) sin cambios de comportamiento. Los usos de `PosSettings.MercadoPago` (deprecado) son deliberados: solo existen detrás del switch de rollback `FallbackEnabled` (design D6, ya documentado en el propio código y tests).

## Acceptance

- [x] `dotnet build` 0 errores; 0 warnings CS0618 / SYSLIB0014 / CS8601 en src/ y tests/ (verificado con rebuild `--no-incremental`).
- [x] CS0618 ×9 (antes → después: 9 → 0):
  - SalesController.cs:240 y :355 (2 cada uno, gates `FallbackEnabled && !Enabled`) → pragma acotado con justificación D6 (uso deliberado del bloque global solo como gate de rollback).
  - Program.cs:247/249 (feed de AccessToken/PublicKey al bloque global bajo `mercadopagoFallbackEnabled`) → pragma acotado con justificación D6.
  - Program.cs:258 (WebhookSecret — fallback application-level para stores sin secreto por-store) → pragma acotado con justificación D6.
  - MercadoPagoGateway.cs:39 (`GetPublicKey` lee el bloque global; rewire a per-store cambiaría comportamiento — fuera de alcance) → pragma acotado con justificación.
  - StoreMercadoPagoResolver.cs:51 (WebhookSecret global como fallback) → pragma acotado; el bloque existente 74–87 ya estaba pragma-do.
- [x] SYSLIB0014 ×1 (antes → después: 1 → 0): Program.cs:43 `ServicePointManager.SecurityProtocol` → línea eliminada (reemplazo estándar: en .NET 10 ServicePointManager no afecta SslStream/HttpClient, no hay HttpWebRequest/WebClient en el repo, TLS 1.2/1.3 vienen del default del OS); comentario explica la remoción.
- [x] CS8601 ×1 (antes → después: 1 → 0): StoreInventoryService.cs:54 `ProductName` → `GetValueOrDefault(...) ?? string.Empty` (mismo idiom que `GetInventoryItemAsync`; sin `null!` en producción).
- [x] Ctor `EcommerceOrder`: parámetro `string orderToken` → `string? orderToken`, alineado con la propiedad `string? OrderToken`. Sin cambios en call sites (`GenerateOrderToken()` devuelve `string`; los `null!` de tests siguen compilando — su relajamiento NO es parte de este ítem).
- [x] Sin cambios de comportamiento: solo pragmas acotados, remoción de línea muerta, `?? string.Empty` y nullability del ctor.

### Inventario

| Código | Antes | Después |
|---|---|---|
| CS0618 (src/) | 9 (SalesController 4, Program.cs 3, MercadoPagoGateway 1, StoreMercadoPagoResolver 1) | 0 |
| SYSLIB0014 (src/) | 1 (Program.cs) | 0 |
| CS8601 (src/) | 1 (StoreInventoryService) | 0 |

Fuera de alcance (no tocados, quedan como estaban): CS0618 en aspire/AppHost (`ParameterResource.Value`) y warnings preexistentes de otros códigos en src/blazor y tests (CS8524/CS8629/CS8602/CS0067/CS8620/NU1603/ASPIRE*).

### Verificación

- `dotnet build --no-incremental`: Build succeeded, 0 errores, 0 CS0618/SYSLIB0014/CS8601 en src/ y tests/.
- Filtros dirigidos Api.Tests (SalesController/MercadoPago/Inventory/Order/Payment): 311/311 passed.
- Suite completa Api.Tests: 1088/1088 passed.

## Notes

### 2026-09-19 @Arggon
Implementado en rama feat/task-clean-up-production-analyzer-warnings (commit 45620656). Inventario antes -> despues (dotnet build --no-incremental): CS0618 src/ 9 -> 0; SYSLIB0014 src/ 1 -> 0; CS8601 src/ 1 -> 0. Decisiones: (1) CS0618 x9 son usos DELIBERADOS del bloque global deprecado PosSettings.MercadoPago detras del switch de rollback FallbackEnabled (design D6) -> pragma acotado con justificacion en SalesController (gates :240/:355), Program.cs (feeds :247/:249/:258), MercadoPagoGateway.GetPublicKey (rewire a per-store cambiaria comportamiento, fuera de alcance) y StoreMercadoPagoResolver (:51, mismo idiom que el bloque 74-87 ya pragma-do). (2) SYSLIB0014 Program.cs:43 ServicePointManager.SecurityProtocol -> linea eliminada: muerta en .NET 10 (no afecta HttpClient/SslStream, no hay HttpWebRequest/WebClient en el repo, TLS 1.2/1.3 vienen del OS default); reemplazo estandar. (3) CS8601 StoreInventoryService:54 -> GetValueOrDefault(...) ?? string.Empty (mismo idiom que GetInventoryItemAsync; sin null! en produccion). (4) Ctor EcommerceOrder orderToken alineado a string? (propiedad ya era string?); sin cambios en call sites (GenerateOrderToken devuelve string; los null! de tests compilan igual - su relajamiento queda fuera de este item). Sin cambios de comportamiento. Verificacion: 0 errores / 0 warnings objetivo en src/ y tests/; filtros dirigidos Api.Tests (SalesController/MercadoPago/Inventory/Order/Payment) 311/311; suite completa Api.Tests 1088/1088. Fuera de alcance, sin tocar: CS0618 aspire/AppHost (ParameterResource.Value) y warnings preexistentes de otros codigos (src/blazor, Web.Tests, NU1603, ASPIRE*).

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #474 — decisiones correctas por clase: pragmas acotados solo para el bloque D6 de rollback (uso deliberado, idiom del archivo), remocion real de la linea muerta ServicePointManager (SYSLIB0014, sin efecto en .NET 10), guard con idiom del archivo para CS8601 (sin null! en produccion), ctor EcommerceOrder alineado a string? sin tocar call sites. Filtros 311/311 + suite completa 1088/1088. Remanentes (AppHost CS0618, otros codigos) documentados como fuera de alcance. Mergeado en dev.
