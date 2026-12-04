# MercadoPago order reconcile job

Background reconciliation job (`src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs`) that checks pending Mercado Pago orders against the Mercado Pago API when webhooks are delayed or missed.

- **Feature flag:** `Reconcile:Enabled` defaults to **`false`** across environments until explicitly enabled for production by the platform owner.
- **Monitoring & alerts:** the Application Insights alert rules that were checked in under `infra/monitoring/` were never applied and were removed with the Azure retirement; alerting on the job needs a new home for the Compose stack (tracked as an issue). Until then, watch the `mp.reconcile.*` metrics the service exports.
- **Webhook recovery:** for failed webhook inbox items, see [`requeue-failed-webhook-event.md`](requeue-failed-webhook-event.md).
