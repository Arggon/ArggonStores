---
type: task
status: in_progress
id: task-password-reset-tokens-are-never-delivered-no-email-layer
title: Password reset tokens are never delivered (no email layer)
assignee: Arggon
branch: feat/task-password-reset-tokens-are-never-delivered-no-email-layer
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T18:18:04.169Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-password-reset-tokens-are-never-delivered-no-email-layer
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-password-reset-tokens-are-never-delivered-no-email-layer.md
  Leaves live only under a story. id is the filename stem: task-password-reset-tokens-are-never-delivered-no-email-layer.
  CLI `arggon create task password-reset-tokens-are-never-delivered-no-email-layer` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Password reset tokens are never delivered (no email layer)

## Context

<!-- Why this task exists. -->

## Acceptance

- [x] Self-service password-reset REQUEST/CONFIRM flow retired: `POST /api/account/password-reset/request` and `POST /api/account/password-reset/confirm` endpoints removed — no handler is registered for POST on those routes (routing answers `405`, the app-wide unmatched-POST response, because the SPA file fallback serves only GET/HEAD); no 501 shim — comeback path is git history
- [x] Service methods `RequestPasswordResetAsync` / `ConfirmPasswordResetAsync` removed from `ICustomerAccountService` / `CustomerAccountService`; wire DTOs `CustomerPasswordResetRequestRequest` / `CustomerPasswordResetConfirmRequest` removed from `ArggonStores.Shared`
- [x] Token entity/hash infra KEPT per decision: `Customer.PasswordResetTokenHash` / `PasswordResetTokenExpiresAt` + `SetPasswordResetToken` / `ClearPasswordResetToken` / `IsPasswordResetTokenValid`, the `AddCustomerPasswordReset` migration and `PosDbContext` column config, and `CustomerAccountService.PasswordResetTokenLifetime` (historical data + future reuse)
- [x] No client/UI calls removed because none existed (no "forgot password" surface in Blazor); rate-limit policies untouched (reset shared `LoginPolicy`, which stays for login/refresh)
- [x] Spec `spec-customer-accounts-041` Password reset requirement rewritten as DEFERRED with recorded decision; `spec-customer-session-044` cross-reference updated
- [x] Tests: reset-flow tests removed (`PasswordResetRateLimitTests.cs` deleted; reset tests removed from `AccountControllerTests` / `CustomerAccountServiceUnitTests`); new `PasswordResetRoutes_AreRetired_ReturnNotFound` asserts both routes answer 404; root build green; `dotnet test tests/ArggonStores.Api.Tests` green

## Notes

### 2026-09-16 @Arggon
Origen: ola W01 (PR #90). `spec-customer-accounts-041`: los tokens de reset se generan y persisten pero nunca se entregan al usuario — no existe capa de envío de email. El self-service de reset está incompleto end-to-end. Decidir producto: implementar delivery (provider de email) o retirar el flujo de la spec hasta que exista.

### 2026-09-17 @Arggon
DECISION (producto, via coordinator): opcion (b) - retirar/deshabilitar el flujo de reset self-service hasta que exista capa de email (los tokens generados y nunca entregados son UX rota). Implementar la capa de email (provider externo) como feature separada cuando se prioricen notificaciones. No borrar tokens historicos ni infra de hash - solo el flujo de solicitude/entrega.

### 2026-09-17 @Arggon (implementation)
Implemented option (b). Removed: both reset endpoints (`AccountController`), the two service methods + interface members, the private SHA-256 `HashToken` helper (only used by the removed flow), and the two reset wire DTOs. Kept: Customer reset-token persistence (columns/migration/entity methods), `PasswordResetTokenLifetime` (documented for the comeback), `RevokeAllForCustomerAsync` (still used by refresh reuse detection). Rate limiting unchanged — reset endpoints shared `LoginPolicy`, which remains in use by login/refresh/logout. No Blazor UI ever called the endpoints (verified by grep). Spec `customer-accounts-041` now records the DEFERRED requirement with the decision; new integration test pins both retired routes to "no POST handler" (`405 Method Not Allowed` — the SPA file fallback matches only GET/HEAD, so 405 is the shipped response for any unmatched POST path in this app; verified empirically, first test draft expected 404 and failed, spec/test corrected to the actual behavior). Comeback path: restore flow from git history of this branch and reuse the retained token infra once an email/notification layer ships.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #200: flujo retirado por completo (2 endpoints, 2 metodos de servicio + interface, DTOs wire, tests) SIN shim 501 - el comeback path es git; infra de tokens conservada (entidad/columnas/migracion/lifetime documentado para el comeback; RevokeAll se queda por reuse-detection). Hallazgo verificado: rutas POST retiradas responden 405 (el fallback SPA es GET/HEAD-only) - documentado en test y spec 041 como DEFERRED con decision grabada. 1050 Api + 1253 Web. Nota de producto: el reset operador-asistido es ahora el unico camino de recovery hasta la capa de email.
