---
type: task
status: todo
id: task-issue-41
title: "issue #41: Contract test de PaymentPreferenceResponse debe usar las opciones reales del serializer"
parent: story-imported-issues
labels: [enhancement]
created: "2026-09-16"
updated: "2026-09-16"
issue: 41
---
Follow-up from the #287 code review (calidad de tests).

`PaymentPreferenceResponseContractTests` construye sus propias `JsonSerializerOptions` y round-tripea con las mismas: si las opciones reales de la API o del `ApiClient` cambian, el test sigue en verde mientras producción se rompe (exactamente la regresión que pretende guardar).

**Proposal:** resolver las opciones configuradas reales (WebApplicationFactory + `IOptions<JsonOptions>` de la API, y las opciones del `ApiClient` del frontend) en lugar de hardcodearlas.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #41
