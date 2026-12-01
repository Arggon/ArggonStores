# MercadoPago order reconcile job

Background reconciliation job (`src/api/ArggonStores.Api/Services/MercadoPagoOrderReconcileService.cs`) that checks pending Mercado Pago orders against the Mercado Pago API when webhooks are delayed or missed.

- **Feature flag:** `Reconcile:Enabled` defaults to **`false`** across environments until explicitly enabled for production by the platform owner.
- **Monitoring & alerts:** see [`infra/monitoring/mp-reconcile-alerts.bicep`](../../infra/monitoring/mp-reconcile-alerts.bicep) and [`infra/monitoring/README.md`](../../infra/monitoring/README.md).
- **Webhook recovery:** for failed webhook inbox items, see [`requeue-failed-webhook-event.md`](requeue-failed-webhook-event.md).
