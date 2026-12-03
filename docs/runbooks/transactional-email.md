# Transactional email (#1005)

Provider-agnostic outbound mail for trial reminders, purge warnings, and other
merchant notices. Callers depend on `IEmailSender` only; the concrete sink is
selected by `Email:Provider`.

## Providers

| Value | Implementation | When to use |
|---|---|---|
| `Off` (default) | `NoOpEmailSender` | CI, tests, and any environment until a real relay is configured. Returns `Failed(provider-off)` (not Delivered). With `Billing:AcuseEmailDeliveryEnabled=true` or `Billing:ConstanciaEmailDeliveryEnabled=true`, Production/Staging **reject** Off at startup (`ValidateOnStart`). |
| `Log` | `LoggingEmailSender` | Local API without Aspire/Docker only. Logs masked recipient + MessageType + body byte lengths; returns `Failed(provider-log)` (not Delivered). **Rejected** outside Development/Testing (`ValidateOnStart`); also rejected in Production/Staging when acuse or constancia email delivery is enabled. |
| `Smtp` | `SmtpEmailSender` | Real SMTP relay (SendGrid recommended) or the Aspire Mailpit container in local AppHost. |

Config section: `Email` (`Email__*` env vars). Secrets (`Email__Smtp__Password`)
come from env / Key Vault — never commit real credentials.

## Local development

### Standalone API (`dotnet run` on the API project)

`appsettings.Development.json` sets `Email:Provider=Log` with
`FromAddress=dev@localhost`. Watch the API console for
`Email Provider=Log: sink …` lines (masked `To`, `MessageType`, body sizes — never raw Subject).
Setting `Log` in Staging/Production fails host startup.

### Aspire AppHost (Mailpit)

When the AppHost runs in Development (non-publish), it starts a **Mailpit**
container (`axllent/mailpit`) and points the API at it:

- SMTP: container endpoint `smtp` (host port 1025)
- UI: http://localhost:8025 (capture inbox)
- Env overrides: `Email__Provider=Smtp`, `Email__Smtp__Host` /
  `Email__Smtp__Port` from the container endpoint, `UseStartTls=false`,
  no username/password (Mailpit accepts anonymous SMTP)

Mailpit is **dev-only**: gated on `!IsPublishMode` + Development and
`ExcludeFromManifest`, so it never ships to ACA.

## Plugging in SendGrid later (recommended production path)

Do **not** create the account or spend money from this prep PR. When Gonzalo
approves a paid provider:

1. Create a Twilio SendGrid account; verify a sending domain
   (`mail.arggonstores.com` or similar) with SPF + DKIM; publish DMARC.
2. Create an API key with **Mail Send** only. Store it in Key Vault as the SMTP
   password (SendGrid SMTP username is the literal `apikey`).
3. Set the staging / production env (no repo values):

   ```text
   Email__Provider=Smtp
   Email__FromAddress=noreply@mail.arggonstores.com
   Email__FromDisplayName=ArggonStores
   Email__Smtp__Host=smtp.sendgrid.net
   Email__Smtp__Port=587
   Email__Smtp__UseStartTls=true
   Email__Smtp__Username=apikey
   Email__Smtp__Password=<Key Vault reference>
   ```

4. Update DPA §A.6 (sub-processor) and Privacy From-address with merchant prior
   notice before sending production traffic.
5. Smoke: trigger a trial reminder in staging; confirm delivery + SendGrid
   activity. Keep `Email:Provider=Off` (or unset) on any environment that must
   not send.

### Alternatives via the same Smtp provider

Amazon SES SMTP, Brevo, or any STARTTLS SMTP relay works with the same
`Email:Provider=Smtp` shape — only Host/Port/Username/Password change. Prefer
SendGrid unless cost or Azure-billing constraints force SES/Brevo.

**Update (Gonzalo decision, 2026-11-04): ACS Email chosen for prod** despite the 2028-09-30 retirement. See [acs-email-setup.md](acs-email-setup.md); `Email:Provider=Acs` arrives in a separate app PR.

## Billing delivery flags (#1206)

Two independent flags (both default `false` in `appsettings.json`; no prod override):

| Flag | Gates | Prod enablement |
|---|---|---|
| `Billing:AcuseEmailDeliveryEnabled` | Cancel acuse send (`EmailConstanciaDelivery`), 24h `EmailAcuseReconcileTracker` / `EmailAcuseReconcileService` | May turn on once ACS is live and the [#1204](https://github.com/Arggon/ArggonStores/issues/1204) checklist for acuse is met (domain verified, `Email__Provider=Acs` + managed identity, Legal/counsel + Gonzalo OK, EmailMetrics monitoring). Does **not** require the art. 10 ter constancia sender. |
| `Billing:ConstanciaEmailDeliveryEnabled` | Future art. 10 ter constancia email path (`ConstanciaArt10TerEmailGate`) | Stays **off** until #1184 + counsel and the remaining #1204 items that apply to constancia (nullable DecidedAt/EffectiveAt, refund-decided from ledger, etc.). |

Startup (`ConstanciaEmailDeliveryProviderValidator`): either flag `true` with `Email:Provider` Off/Log outside Development/Testing aborts the host. Off/Log adapters still return non-Delivered outcomes, so a local flag-on run cannot record a false Delivered.

## Out of scope (follow-ups)

- Templates / Hangfire workers for 14/7/1 trial and purge warnings (#975+)
- Real SendGrid account, Key Vault secret, staging smoke
- DPA §A.6 row until a provider is contracted
