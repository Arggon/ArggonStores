---
type: task
status: in_progress
id: task-add-admin-ui-for-editing-store-details-footermessage
title: Add admin UI for editing store details (FooterMessage)
assignee: Arggon
branch: feat/task-add-admin-ui-for-editing-store-details-footermessage
parent: story-imported-issues
labels: [blazor, ux]
created: "2026-09-17"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:53:34.800Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-add-admin-ui-for-editing-store-details-footermessage
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-add-admin-ui-for-editing-store-details-footermessage.md
  Leaves live only under a story. id is the filename stem: task-add-admin-ui-for-editing-store-details-footermessage.
  CLI `arggon create task add-admin-ui-for-editing-store-details-footermessage` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Add admin UI for editing store details (FooterMessage)

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Admin edit form for the Store entity at `/inventory/store-details` (Pages/StoreDetails.razor + .razor.cs), ManagerLayout, following StoreSettings conventions.
- [x] Sidebar nav entry "Mi tienda" in ManagerLayout pointing to the new page.
- [x] Fields per API contract (UpdateStoreDto): Name, Address, Subdomain, FooterMessage; pre-filled from StoreDto via StoreCrudService.GetStoreAsync(AuthState.StoreId).
- [x] Visible labels (label + for/id) on all fields; footer textarea has 500-char hint with live counter `n/500`.
- [x] Client validation: required name/address/subdomain, footer ≤500 chars; errors rendered on field + toast.
- [x] Submit → StoreCrudService.UpdateStoreAsync; success toast + form refreshed from updated StoreDto; 400 problem-details mapped to footer/subdomain field errors, fallback banner.
- [x] bUnit tests (tests/ArggonStores.Web.Tests/Pages/StoreDetailsPageTest.cs, 6 tests): pre-fill + visible labels, PUT payload, server error on field, client validation blocks submit, success refresh, load failure state. Full Web suite green: 1004/1004.

## Notes

### 2026-09-17 @Arggon
Origen: review de PR #144 (task-wire-footermessage-update-path). FooterMessage ya es configurable vía API pero INALCANZABLE desde la UI: no existe formulario admin de edición del Store (CreateStore.razor solo crea; StoreSettings.razor edita StoreSettings, no la entidad). Agregar edición de detalles del store (nombre/dirección/footer message) en el admin, con label-wrapper visible y validaciones del dominio (500 chars footer).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #156: página /inventory/store-details (ManagerLayout + entrada Mi tienda) con Name/Address/Subdomain/FooterMessage, counter n/500, visible labels, mapping de errores 400 por campo, 6 tests bUnit; trabajo de sesión interrumpida verificado y corregido (4 bugs de test reales). 1004/1004. Follow-up anotado: el formulario cubre 4 de los campos del UpdateStoreDto (Phone/Email/Hours/Logo/Geo/IsActive quedan para extensión futura).

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #156: pagina /inventory/store-details (ManagerLayout + entrada Mi tienda) con Name/Address/Subdomain/FooterMessage, counter n/500, visible labels, mapping de errores 400 por campo, 6 tests bUnit; trabajo de sesion interrumpida verificado y corregido (4 bugs de test reales). 1004/1004. Follow-up anotado: el formulario cubre 4 de los campos del UpdateStoreDto (Phone/Email/Hours/Logo/Geo/IsActive para extension futura).
