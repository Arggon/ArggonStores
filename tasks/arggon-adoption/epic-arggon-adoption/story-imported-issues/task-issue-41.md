---
type: task
status: in_progress
id: task-issue-41
title: "issue #41: Contract test de PaymentPreferenceResponse debe usar las opciones reales del serializer"
assignee: Arggon
branch: feat/task-issue-41
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T02:21:40.936Z"
issue: 41
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-41
---
Follow-up from the #287 code review (calidad de tests).

`PaymentPreferenceResponseContractTests` construye sus propias `JsonSerializerOptions` y round-tripea con las mismas: si las opciones reales de la API o del `ApiClient` cambian, el test sigue en verde mientras producción se rompe (exactamente la regresión que pretende guardar).

**Proposal:** resolver las opciones configuradas reales (WebApplicationFactory + `IOptions<JsonOptions>` de la API, y las opciones del `ApiClient` del frontend) en lugar de hardcodearlas.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #41

## Acceptance

- [x] API side: `PaymentPreferenceResponseContractTests` no construye opciones propias — resuelve las opciones reales de `AddJsonOptions` (Mvc `IOptions<JsonOptions>`) desde un `WebApplicationFactory<Program>` en entorno `Testing`.
- [x] Client side: las opciones reales del `ApiClient` se exponen como `ArggonStores.Web.Serialization.ClientJsonSerializerOptions.Default` (usada por `Program.cs`); nuevo test en `ArggonStores.Web.Tests` que round-tripea el payload camelCase real de la API con esas opciones.
- [x] Se fija la configuración (camelCase + `JsonStringEnumConverter` en API; camelCase + `Skip` en cliente) para que un cambio silencioso falle el test.
- [x] `dotnet build` OK; `dotnet test tests/ArggonStores.Api.Tests` 1032/1032 verde; `tests/ArggonStores.Web.Tests` 977+3 verde (1 flake pre-existente de timing, `DebouncedSearch_RapidKeystrokes_FiresSingleLoadAfterQuietPeriod`, pasa en aislamiento — hallazgo reportado, no relacionado).
- [x] Sin mismatch real en el wire encontrado: API y cliente ya coinciden en camelCase para `PaymentPreferenceResponse`.
