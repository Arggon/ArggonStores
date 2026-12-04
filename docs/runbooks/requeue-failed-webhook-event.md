# Runbook: requeue a failed (dead-lettered) Mercado Pago webhook event (#864)

## When

A Mercado Pago payment's inbox event ran out of retries and is **Failed**. Later notifications for the same payment id (a refund, chargeback, mediation or partial refund) are **not** requeued automatically: the API logs one Warning, `Duplicate MercadoPago webhook delivery for <payment id> of store <store id>: the stored event was not requeued ...`, and the order stays as it was. The operator has to requeue it.

Symptoms: the Manager sees a refund in Mercado Pago but the order in ArggonStores doesn't change, or support escalates per `docs/en/support/playbook.md`.

## Steps

You need a Manager token for **the store that owns the event** (since #837 the admin endpoints are store-scoped).

1. List failed events and find the one whose `providerReference` is the payment id:

   ```bash
   curl -sS -H "Authorization: Bearer $TOKEN" "https://<api-host>/api/webhooks/events/failed?take=200"
   ```

   Read `lastError` to see why it failed. If the cause is still there (for example, the store's Mercado Pago access token is invalid), fix that first or the event will fail again.

2. Requeue it by id:

   ```bash
   curl -sS -X POST -H "Authorization: Bearer $TOKEN" "https://<api-host>/api/webhooks/events/<event id>/requeue"
   ```

   `200` means it's Pending again. `409` means it isn't Failed anymore (nothing to do). `404` means a wrong id, or (since #837) the event belongs to another store or has no store: use that store's Manager token.

3. The worker picks it up within seconds. It re-reads the payment from Mercado Pago, so it applies the **current** state (for example, approved then refunded ends as Refunded with stock restored once). Check the order in the Orders page.

## Notes

- A card payment of the point of sale is not an order. When Mercado Pago notifies it, the event ends as processed, so it never reaches this list. When its `lastError` starts with `Review required`, Mercado Pago reported a refund, a chargeback, a mediation or a partial refund of that sale's payment, and the webhook left the sale as it was: review the sale with the store and decide what to do with it. Requeuing the event only fails again.
- Requeuing is safe to repeat: order transitions are idempotent under the order row lock, and stock is restored at most once.
- On prod, run it only with the Manager's (or Gonzalo's) OK for that store.
