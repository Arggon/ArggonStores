# Constancia en Mi suscripción (#1207)

Durable art. 10 ter constancia view/download under **Mi suscripción → Tus constancias**.
Does **not** send email. `Billing:ConstanciaEmailDeliveryEnabled` stays untouched.

## Flag

| Key | Default | Prod |
|---|---|---|
| `Billing:ConstanciaViewEnabled` | `false` | stays **off** until Legal re-check + counsel OK |

## Sticky rule (never turn off)

**Once `ConstanciaViewEnabled` is turned on in an environment, it must never be turned off again.**

Why: when the flag is on, create/list/get record a `Delivered` delivery with
`Channel=Mi suscripción` / `MessageType=Constancia`, which clears the 72h overdue
sweep. If the flag is later set to `false`, those constancias stay marked Delivered
while list/get/download return 404 — the consumer can no longer reach a document
the system already treated as delivered.

Ops checklist before enabling in any non-dev environment:

1. Legal + counsel sign-off that the Mi suscripción channel counts as durable delivery.
2. Confirm no pipeline / bicep / ACA env will flip the flag back to false.
3. Set `Billing__ConstanciaViewEnabled=true` only via the durable config store for that env.
4. Record the enablement date in the release notes; do not add a “disable” runbook step.

There is no supported disable path. A mistaken disable requires an incident with Legal.

## GET list/get write side-effect

`List` and `Get` call `ConstanciaViewDelivery.MarkAvailableAsync`, which may INSERT an
idempotent Delivered row. Treat these as write-tolerant under a write-sensitive WAF;
they are store-scoped and gated by the flag.

## Download

`GET .../constancias/{id}/download` returns `application/pdf` (QuestPDF Community),
with emission date/time stamped in `America/Argentina/Buenos_Aires`.
