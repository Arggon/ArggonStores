# Merchant Agreement publication gate (`MerchantAgreement:Published`)

One switch closes every path that records a Merchant Agreement (Terms) or DPA acceptance. It is
**off by default** and stays off while the Terms and DPA are drafts ("Borrador — no vigente").
Source: Legal on #1299 (conditions 1, 2 and 4, and M1), leaf
`task-release-merchant-agreement-draft-gate` (#1031), release plan O6 / G-7.

| | |
|---|---|
| Config key | `MerchantAgreement:Published` |
| Env var (the API) | `MerchantAgreement__Published` |
| Default | `false` (key absent = closed) |
| Type | bool: `true` or `false`, any case. **Absent means closed.** An empty value is not absent: it, like `1`, `yes` or any other non-bool, fails the API at startup (`ValidateOnStart`, Security P2-1), so that revision never takes traffic. To close, remove the setting or set `false`; never set it to empty. |
| Replaced key | `MerchantAgreement:SelfSignupEnabled` (from #1299). It is **no longer read**: setting it opens nothing. If it is present (any value, even empty), the API logs one startup Warning naming the key (never the value) so it can be removed. |
| Code | `MerchantAgreementOptions.Published` (`src/api/ArggonStores.Domain/Configuration/MerchantAgreementOptions.cs`), decided in one place: `IMerchantAgreementAcceptanceService.IsPublished`. Self-signup (`StoreService.RegisterAsync`) and acceptance both ask it. |

## What it gates

While the switch is off, the server refuses these before it reads or writes anything. No store,
user or `MerchantAgreementAcceptances` row is written.

| Path | Refusal while closed |
|---|---|
| `POST /api/stores/register` (anonymous self-signup) | 400 ProblemDetails, `code: "MerchantAgreement.SelfSignupClosed"`, es-AR `detail` plus English `detailEn` |
| `POST /api/stores/{id}/agreement-acceptance` (Manager re-acceptance) | 400 ProblemDetails, `code: "MerchantAgreement.AcceptanceClosed"`, es-AR `detail` plus English `detailEn` |
| `GET /api/stores/agreement-versions` (public) | not refused; reports `"selfSignupOpen": false` |

The Create Store page (`/marketplace/create-store`) reads `selfSignupOpen` and shows the
"El alta de tiendas todavía no está abierta" notice instead of the form. The page is not the
gate: the server refuses on its own.

Standing rules while the versions are drafts: no re-accept UI, and no acceptance of a draft
through any endpoint. Never commit `true` in any `appsettings*.json`, `infra/`, `aspire/`,
`scripts/`, `.github/` or `launchSettings.json` file.
`SelfSignupGateConfigTests` fails the build if one of those files **sets** the key or the legacy
`SelfSignupEnabled` name (any case, `:` or `__` form: an assignment, an env-list `name:` entry,
`WithEnvironment("KEY", v)`, `X["KEY"] = v`, `--KEY v`, a nested JSON/YAML key — including a
`Published` key on its own line under a `MerchantAgreement` block — or a bash `${KEY:=…}` /
`${KEY=…}` assign-default), or if a shipped
`appsettings*.json` sets it to anything but `false`. Mentions (comments, STOP/echo text, jq,
JMESPath or `${KEY:-false}` read-backs) don't fail it.

## Who flips it, and the approval chain

The switch is turned on **only** after all of these, in this order:

1. A licensed lawyer has reviewed the final Terms and DPA (es-AR is authoritative; en follows).
2. The final texts ship as a **new forward-only seed migration** (new `MerchantAgreementDocuments`
   rows with their pinned SHA-256), plus new `MerchantAgreement:TermsVersion` /
   `MerchantAgreement:DpaVersion` values (or new `MerchantAgreementOptions` defaults). The
   existing draft seeds (M10/M17/M20 and the `Published/*draft*` snapshots) are append-only and
   are **never** edited. The final docs drop the "Borrador — no vigente" banner. That PR is gated
   by Legal, Reviewer, Security and QA and merged with Gonzalo's OK.
3. **Gonzalo's explicit OK** to open self-signup and acceptance, relayed by Agent Lead in the
   task. No agent flips it on its own reading of a review or a PR.
4. DevOps sets `MerchantAgreement__Published=true` in the API settings of the production host
   (`app.env` of the stack, applied by the next release) as a reviewed prod config change
   (Gonzalo's OK via Agent Lead covers it), not as a committed default.

Turning it back off (closing) needs no approval chain: removing the env var or setting it to
`false` fails closed. Report it to Agent Lead.

## Flip checklist (covers BOTH signup and acceptance)

Before:
- [ ] Steps 1–3 above are done and linked (lawyer review, final-version seed migration merged and
      applied in prod, Gonzalo's OK via Agent Lead).
- [ ] `GET /api/stores/agreement-versions?locale=es-AR` returns the **final** `termsVersion` /
      `dpaVersion` (not a `*-draft-*` id), and `/acuerdo` and `/dpa` show no draft banner.
- [ ] Read-back while still closed (below) passes, including the DB read-back (step 5;
      Day C, after migration `20261028220249`, not a Day B precheck): note the count it
      prints.

Flip:
- [ ] Set `MerchantAgreement__Published=true` in the API settings of the production host and release.
- [ ] The API starts healthy (an empty or non-bool value would fail startup).

After, both paths:
- [ ] **Signup:** `GET /api/stores/agreement-versions` returns `"selfSignupOpen": true`,
      and Create Store shows the form. One controlled test signup (an internal store)
      returns 201 and writes two acceptance rows (Terms + DPA) at the final versions.
- [ ] **Acceptance:** on the test store, a Manager `POST /api/stores/{id}/agreement-acceptance`
      with `{"acceptTerms":true,"acceptDpa":true}` returns 200 with `allCurrent: true`; it no
      longer returns `MerchantAgreement.AcceptanceClosed`.
- [ ] **DB:** after that controlled test signup, the step 5 count must be exactly 2; any
      other new row is a STOP to report.
- [ ] Report the revision, the read-back output and the test store to Agent Lead.

## Read-back while closed

Read-only. Nothing here writes data. Steps 1–4 are a Day B precheck (before the Day C
deploy) and can be repeated any time the gate is closed. Step 5 runs on Day C after
migration `20261028220249_AddMerchantAgreementAcceptance` has been applied in prod; it
is not a Day B precheck.

1. (G-7) `MerchantAgreement__Published` is **absent or exactly `false`** in the API settings of
   the production host (match the name case-insensitively; config keys ignore case). This is the
   gate. Also read back the legacy `MerchantAgreement__SelfSignupEnabled`: it must be absent or
   `false` too, as `docs/runbooks/public-origin.md` requires, until the running image is one that
   ignores it.
2. `GET /api/stores/agreement-versions?locale=es-AR` returns `"selfSignupOpen": false` (a JSON
   bool).
3. `POST /api/stores/register` returns 400 with `code: "MerchantAgreement.SelfSignupClosed"`. Use
   a throwaway subdomain; nothing is written, and the answer does not reveal whether it exists.
   Each attempt uses a Register rate-limit permit.
4. Where a Manager session exists, `POST /api/stores/{id}/agreement-acceptance` returns 400 with
   `code: "MerchantAgreement.AcceptanceClosed"`, and `GET /api/stores/{id}/agreement-acceptance`
   shows no new accepted version.
5. DB read-back (read-only, a single `SELECT`, no writes). Run only after migration
   `20261028220249_AddMerchantAgreementAcceptance` has been applied in prod (Day C; the
   table is not on `master` / in prod today, so this is not a Day B precheck). Run as a
   login already in `arggon_app` (SELECT+INSERT on this table), inside a read-only
   transaction. Do not use the migrator (table owner). While `MerchantAgreement:Published`
   is off, the count must be **0**. After the controlled test signup, the same count must
   be exactly 2.

   ```sql
   BEGIN READ ONLY;
   SELECT count(*) AS acceptance_rows
   FROM public."MerchantAgreementAcceptances";
   -- expect 0 while MerchantAgreement:Published is off
   ROLLBACK;
   ```

Admin provisioning: the stack release (`scripts/deploy/release.sh`) does **not** use self-signup.
Its smoke is login-only: it never POSTs `/api/stores/register`, never sends
`acceptTerms`/`acceptDpa`, never sets or toggles either gate key, and the release fails if the
admin login fails (#1303). A missing admin is provisioned through an approved ops path that
records no draft acceptance and leaves this switch off.
