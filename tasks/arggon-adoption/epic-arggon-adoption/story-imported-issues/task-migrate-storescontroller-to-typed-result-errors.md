---
type: task
status: in_progress
id: task-migrate-storescontroller-to-typed-result-errors
title: Migrate StoresController to typed Result errors
assignee: Arggon
branch: feat/task-migrate-storescontroller-to-typed-result-errors
parent: story-imported-issues
labels: [api, security]
created: "2026-09-17"
updated: "2026-09-18"
claimed_at: "2026-09-18T17:22:06.259Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-migrate-storescontroller-to-typed-result-errors
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-migrate-storescontroller-to-typed-result-errors.md
  Leaves live only under a story. id is the filename stem: task-migrate-storescontroller-to-typed-result-errors.
  CLI `arggon create task migrate-storescontroller-to-typed-result-errors` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Migrate StoresController to typed Result errors

## Context

Follow-up from the review of PR #208 (task-api-endurecer-register-con-errores-tipados): after Register was hardened, six StoresController endpoints still caught `DomainValidationException` and echoed `ex.Message` — Create, Update, GetProducts, SelectProducts, UpdateInventory, UpdateStoreProductPrice. All sit behind Authorize/Manager (lower risk than the anonymous Register), but they carried the same future-leak pattern. This task migrates the whole controller to the coded-Result pattern with `ErrorHttpMapper`.

## Acceptance

- [x] No `catch (DomainValidationException) return BadRequest(ex.Message)` remains in `StoresController`: the six endpoints consume typed results and map `result.FirstError` via `this.ToActionResult(...)` after a server-side Warning log (detail never echoed).
- [x] Service contracts migrated to coded `ErrorOr<T>` results with unchanged HTTP semantics and business copy: `IStoreService.CreateAsync/UpdateAsync` (`Store.Name`, `Store.Address`, `Store.Subdomain`, `Store.OwnerUsername`, `Store.OwnerPassword`, `Store.FooterMessage`, `Store.NotFound` → 404), `IStoreProductService.GetProductsAsync/SelectProductsAsync` (`Store.NotFound`, `Store.ProductIds`), `IStoreInventoryService.UpdateInventoryAsync` (`Store.NotFound`, `Product.NotFound`, `Store.ProductNotLinked`), `IStoreProductPriceService.UpdateStoreProductPriceAsync` (`StoreProductPrice.Invalid`, `Store.NotFound`, `Product.NotFound`, `Store.ProductNotLinked`). "not found" codes on the product/inventory/price endpoints deliberately stay `Error.Validation` (400) to preserve each endpoint's previous contract; happy paths untouched.
- [x] `Store.Update`'s footer >500-char guard is pre-checked in `StoreService.UpdateAsync` so the known failure stays a coded 400 instead of a generic 500.
- [x] Regression tests: new `StoresControllerTypedErrorTests` (8 HTTP tests — business 400 copy preserved per endpoint, missing-store 404 ProblemDetails shape, stubbed service throw behind Create → generic sanitized 500 with no internal detail); existing unit/integration suites updated to assert error type/code/description instead of `DomainValidationException` throws.
- [x] `dotnet build` green; full `dotnet test tests/ArggonStores.Api.Tests` green; `arggon validate` green.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #208 (task-api-endurecer-register). Quedan sitios de echo ex.Message en StoresController (Create, Update, GetProducts, SelectProducts, UpdateInventory, UpdateStoreProductPrice) - todos tras Authorize/Manager (riesgo menor que el Register anonimo), pero el mismo patron de future-leak. Migrar el controlador completo al patron Result codificado con ErrorHttpMapper, como se hizo para Register.

### 2026-09-18 @Arggon
Migrado StoresController completo al patron Result codificado con ErrorHttpMapper (patron Register de task-api-endurecer-register-con-errores-tipados). Los 6 sitios de echo ex.Message (Create, Update, GetProducts, SelectProducts, UpdateInventory, UpdateStoreProductPrice) ya no tienen catch: consumen ErrorOr<T> tipado y mapean result.FirstError via ToActionResult tras log Warning server-side (el detalle nunca llega al cliente); excepciones inesperadas caen al handler global (500 saneado).

Codigos por servicio (semantica HTTP y copy de negocio intactas; happy-paths sin cambios):
- StoreService.CreateAsync/UpdateAsync: Store.Name, Store.Address, Store.Subdomain, Store.OwnerUsername, Store.OwnerPassword, Store.FooterMessage (pre-check del guard de 500 chars de Store.Update para que siga siendo 400 y no 500), Store.NotFound (Error.NotFound -> 404, mismo shape ProblemDetails de antes).
- StoreProductService.GetProducts/SelectProducts: Store.NotFound, Store.ProductIds (Validation 400, contrato previo).
- StoreInventoryService.UpdateInventory: Store.NotFound, Product.NotFound, Store.ProductNotLinked (Validation 400, contrato previo).
- StoreProductPriceService.UpdateStoreProductPrice: StoreProductPrice.Invalid, Store.NotFound, Product.NotFound, Store.ProductNotLinked (Validation 400, contrato previo).

Tests: nuevos StoresControllerTypedErrorTests (8 HTTP: copy 400 de negocio por endpoint, 404 ProblemDetails para store inexistente en Update, throw plantado de IStoreService detras de Create -> 500 generico sin detalle interno); suites unitarias/integracion actualizadas a asserts de type/code/description en vez de DomainValidationException. Suite completa Api.Tests: 1088/1088 verde. arggon validate verde. PR: referencia al id del item; NO merged, NO status done (queda para review del coordinador).

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #442 — patrón Register fiel (ErrorOr + ErrorHttpMapper + Warning log estructurado server-side); cero catches en el controlador (verificado: los 2 matches de grep son comentarios); firmas ErrorOr<T> consistentes en las 4 interfaces de servicio; desviaciones deliberadas bien documentadas (NotFound-as-Validation preserva contratos HTTP previos por endpoint; pre-check de footer evita 500); tests HTTP nuevos cubren 400s de negocio + 404 + throw→500 sin detalle; suite completa Api.Tests 1088/1088 (Testcontainers). Mergeado en dev.
