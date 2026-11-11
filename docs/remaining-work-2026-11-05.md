# ArggonStores D2: remaining work (Nov 9, 2026 — parallel mode)

> File path kept as `docs/remaining-work-2026-11-05.md` so existing links do not break. Latest board refresh: **refresh-28** (2026-11-11, release-day prep — see the last status update).

**Work now runs in PARALLEL** (Gonzalo's direction, relayed by Agent Lead on 2026-11-09): independent leaves run at the same time, and this doc is refreshed on a board-only PR after **each** completed task (two merges that land close together may share one refresh). All four R3 code blockers are merged (#1210 core via #1218, flags off), the #973 Slice 2 read-only UX series is on `dev`, and the money-path / #1184 / #1103 / #1104 / #1189 items and the #974 invoice outbox worker (#1248) are merged. **Merges still need Gonzalo's OK.** All flags stay **off**. Flag-on items stay **deferred** (Legal C1–C4, the #1219 follow-on residuals, ARCA NC, sandbox E2E) and the R3 Legal re-check and QA 976c re-run stay held on them. Current assignments are below; nothing else starts until Agent Lead assigns it.

## Current assignments (parallel mode, Agent Lead 2026-11-09)

- **Refresh-24 (2026-11-10):** `task-973-access-invalidate-on-403` **done** (#1253), `task-974-monotributo-tripwire` **done** (#1255), `task-1165-followup-lows` **done** (#1257), `task-1204-deferred-lows` **done** (#1258), `task-arggonstores-com-public-origin` **done** (#1267). Still in review: see **In review** below.
- **Engineer (in parallel):** `task-974-pdf-qr-persistence` (p0, in review (#1256)), ~~`task-973-access-invalidate-on-403`~~ (done #1253), ~~`task-974-monotributo-tripwire`~~ (done #1255), ~~`task-974-receptor-doc-required`~~ (done #1266; Q1 / 2026-12-01 readiness → `task-1266-condition-seed-or-feparam`), ~~`task-974-followup-outbox-hardening`~~ (done #1259). ~~#1276 (`task-1257-sum-refunds-fail-closed`)~~ (done #1276 `e7dc7abb` / `02a90084`; refund flags stay off; flag-on conditions remain on the leaf). ~~#1260 (`task-974-worker-issue-sla`)~~ (done #1260). After those: `task-1255-nc-same-window-netting` (p2, #1285).
- **Data:** `task-1188-drop-redundant-attempts-invoiceid-index` (#1188) **DONE** via [#1252](https://github.com/Arggon/ArggonStores/pull/1252) (`f5280522` / `3fe5cfa2`); issue **CLOSED** (completed, verified with `gh`). Follow-up `task-1188-followup-down-invalid-test` (p3, todo) is on the board.
- **Externally blocked:** `task-974-worker-unknown-reconcile` (p0 → `task-974-rece-wsfe-adapter`), `task-1186`, `task-974-manual-record-cae-admin` (on adapter; Security design PASS 2026-11-09), and **receptor save** until contador Q1 (signed CondicionIVAReceptorId table).
- **Flag-on gates (not coding tasks):** `task-1103-followup-trial-start-gates`, money-path residuals, ARCA/MP sandbox, ACS step-1, Legal.
- Merges need Gonzalo's OK; flags stay off.

## In review (refresh-27, 2026-11-10)

Leaf status stays `in_progress` while its PR gates (`in_review` is not a valid board status); "in review (#N)" below is display text only. Heads as read with `gh` this refresh.

| Leaf | PR | Head | Notes |
|---|---|---|---|
| `task-974-pdf-qr-persistence` | in review (#1256) | `78a5e305` | Reviewer PASS at `78a5e305`; Legal: QR **PASS**, PDF archive **CHANGES** before production invoicing, contador items 12/13/17 open (see Decisions) |
| ~~`task-974-worker-issue-sla`~~ | **done** (#1260) | `2685f91d` / `90957f98` | Merged 2026-11-10 13:14 ART. Posted at `2685f91d`: Architect + Data re-gate PASS (review 5842182681), Data PASS (review 5842229237), Reviewer PASS (review 5842234600, ADO 1415), DevOps PASS (comment 6767955430), Security PASS (comment 6768025411), QA PASS (comment 6769451510, ADO 1415). Legal (FYI) has no verdict. Follow-ups → `task-1260-sweep-lows-followup`, `task-1260-cbtefch-art-date`, `task-1260-sla-alert-iac`. |
| ~~`task-1257-sum-refunds-fail-closed`~~ | **done** (#1276) | `e7dc7abb` / `02a90084` | Merged 2026-11-10 14:32 ART. Posted at `e7dc7abb`: Reviewer PASS (review 5846227147), Architect PASS (review 5846250958), Security PASS carries (comment 6774127453), QA PASS (comment 6774205912, ADO 1451), Finance PASS with nits (comment 6774183689). Legal is a flag-on gate, not a merge gate (PASS with conditions at `c175a6ba`, comment 6768134679; no verdict at the merged head). Flag-on items stay open on the leaf (Legal 1–6, Finance N3, Reviewer items, #1284). Refund flags stay **off**. |
| ~~`task-release-migrate-only-pipeline`~~ | **done** (#1278) | `f8fa4ed4` / `d04733e9` | Reviewer, Security, Architect, QA posted at `f8fa4ed4` (ADO 1421). Dropped from in-review. |
| ~~`task-release-apphost-zero-percent-revision`~~ | **done** (#1280) | `11748738` / `89eb04b9` | Merged 2026-11-10 13:15 ART at head `1174873846b33569149b18cb1f1321206a78239d` (not `05347a77`). Posted at `11748738`: Architect PASS (review 5844705896), Reviewer PASS (review 5844727548), Security PASS (comment 6771863137; S7 fixed), QA PASS (comment 6771929109, ADO 1444). **Unverified:** DevOps (S7/S8/S9 fixed comments 6771387100 / 6771388564 / 6771389727; no formal PASS). Dev ACA rehearsal planned, not run, needs Gonzalo's OK. Follow-ups **done** [#1295](https://github.com/Arggon/ArggonStores/pull/1295) `ee582815` / `41eebf3f` (leaf `task-api-zero-percent-revision-rollout`). Posted at `ee582815`: Architect PASS (review 5846220485), Reviewer PASS (review 5846233383, ADO 1449), Security PASS (comment 6774166106). **Unverified:** QA (no verdict at `ee582815`; Lead to confirm). |
| `task-check-app-role-definer-execute-strict` (leaf on #1290 / #1294 only; not on `dev` or this board PR) | fully gated (#1290) | `42bb5908` | Data is the author, not an independent gate. Posted at `42bb5908`: Reviewer PASS (review 5842875639, conditional on ADO 1434), Security PASS (comment 6769135155), QA PASS (comment 6770402880, ADO 1434 SUCCESS). **Order:** M57 on prod, then #1290, then #1294. |
| ~~`task-revoke-definer-execute-1291-m57`~~ | **done** (#1292) | `9fe89f2c` / `a07867e7` | Merged 2026-11-10 14:31 ART. Leaf is now on `dev` and in the promotion `depends_on`. **M57 must still run on prod** (merged on `dev` is not deployed). Posted at `9fe89f2c`: Reviewer PASS (review 5845409398, conditional on ADO 1450, which QA confirmed green), Security PASS carries (comment 6772748578), QA PASS (comment 6773909167, ADO 1450). **Unverified:** Architect (PASS at `d7ff4268`, review 5842051537, not at the merged head; Lead to confirm). Data is the author, not an independent gate. |
| `task-check-app-role-definer-execute-strict` follow-up (leaf on #1294 / #1290 only) | fully gated (#1294) | `a00f6a76` | Data is the author, not an independent gate. Follow-up to #1290. Posted at `a00f6a76`: Reviewer PASS (review 5842952648, conditional on ADO 1439), Security PASS (comment 6769136886), QA PASS (comment 6770544951, ADO 1439 SUCCESS). **Order:** M57 on prod, then #1290, then #1294. |

Merged in refresh-24: #1253, #1257, #1258, #1267, #1255. Merged in refresh-25: #1254, #1274. Merged in refresh-26: #1275, #1266, #1268, #1279, #1259, #1286, #1278. Merged in refresh-27: #1293, #1260, #1280, #1292, #1295, #1276. Other open PRs (not leaf-gating): #1199 (held for prod), #945 (rollout/identity-gated). #1290 (`42bb5908`) and #1294 (`a00f6a76`) stay fully gated but **OPEN**, waiting for M57 on prod (order: M57 on prod, then #1290, then #1294).

**Merge-order notes after #1266** (Reviewer / Architect on #1266 at `cb936325`; **#1266 landed first**): **#1259 did the allowlist drop and the one-shot NeedsReceptor backfill** (migration `20261110013000`, merged `0a540167`). **#1260 has now merged** (`2685f91d` / `90957f98`) and switched to `PlatformCbteFchWindow` and NeedsReceptor parking; remaining ART-boundary tests stay on `task-1260-cbtefch-art-date`.

**Merge-order note (#1277 / #1293 / #1276):** the #1293 conflict in `story-operational-purge/story-operational-purge.md` is resolved (kept both sides: the ticked `task-1143-export-completed-hardening` entry and the real `task-export-mark-purge-flag-gate` link). The #1276 conflict in `task-1257-sum-refunds-fail-closed.md` is also resolved: this board PR merged `origin/dev` (took #1276's leaf, which that PR owns) and then restamped it done at `e7dc7abb` / `02a90084`, keeping the #1277 flag-on section (Legal 1–6, Finance N3, Reviewer items, #1284).

## Parallel-ready (PM codeability check, 2026-11-09)

Checked against leaf/issue text and file areas on `dev` @ `22915e81` (post-#1250). "Overlap" means shared files with the assignments above.

| Item | Codeable now? | Missing input | Owner | Overlap with in-flight |
|---|---|---|---|---|
| `task-1168-followup-lows` (#1168 PR lows) | **Done** (#1254 `552f781f` / `30472e59`) | none | Engineer (Reviewer + Security + Architect gates) | **None**: band job files (`BandEvaluationProcessor`, `BandGmvMath`, `SaleStoreVolumeSnapshotSource`, their tests) |
| `task-974-monotributo-tripwire` | **Done** (#1255 `daf8a291` / `d00d14b6`) | none for code; **resolved:** services ceiling = **K**, Gonzalo starts at **A** (default recategorization cap); goods-only unit-price reading stays `[NO VERIFICADO]` | Engineer (+ Finance FYI) | Low: new metric/alert code; reads issued invoices/NCs; shares DI/options registration only |
| [`task-1165-followup-lows`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1165-followup-lows.md) (#1165 residual lows, p2) | **Done** (#1257 `39c17394` / `4e09d5cc`) | none | Engineer | **None**: `RequestSelfServiceCancel.cs`, `design-745-boton-de-baja.md` |
| [`task-1204-deferred-lows`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1204-deferred-lows.md) (#1204 code/test lows, p3) | **Done** (#1258 `9dd733d2` / `135b0755`) | none for the leaf; enabling delivery stays on #1204 (ACS + Legal/counsel + Gonzalo OK) | Engineer | **None**: email send-record / acuse files |
| `task-974-receptor-doc-required` | **Next after** access-invalidate (**deadline-critical 2026-12-01**); UI codeable from SPEC rev 3 | **Contador Q1** (signed `CondicionIVAReceptorId` table from live `FEParamGetCondicionIvaReceptor(ClaseCmp="C")`) **blocks saving** receptor profiles until signed. Designer SPEC **rev 3 done** — [`docs/billing/receptor-doc-spec-summary.md`](billing/receptor-doc-spec-summary.md); full box `/workspace/arggonstores-ux/task974-receptor-doc/`. Worker fail-closed already (#1248) | Engineer + Designer | Low: Mi suscripción / access-invalidate page overlap |
| `task-1188-followup-down-invalid-test` (#1252 Down-path INVALID leftover index test, p3) | **Yes** (test-only) | none | Data | **None**: migration Down-path tests only |
| [`task-1259-mark-issued-guard`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1259-mark-issued-guard.md) (#1259 Architect H1 Authorized bind, p1) | **Yes** (#1259 merged) | none for the guard itself; **ordering:** before Failed→Issued reconcile caller | Engineer (Reviewer + Security + Data + QA) | Outbox / invoice files shared with #1259 / unknown-reconcile |
| [`task-1259-outbox-lease-hardening`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1259-outbox-lease-hardening.md) (#1259 Architect M1 + H2/H3/H4 + residual lease/tests, p2) | M1 shipped in #1259; residuals and H2 are codeable now. H3 resolved (hatch is `task-1259-failed-hook-ops-hatch` / #1283) | none | Engineer (Reviewer + Security + Data + QA) | Same outbox worker files as #1259 |
| [`task-1259-hook-concurrency-token`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1259-hook-concurrency-token.md) (#1259 hook concurrency token, p3) | **Yes** after design accept (migration) | Architect/Engineer accept of `xmin`/rowversion approach post-M1 | Data | Migration — serialize with other snapshot work |
| [`task-1258-acuse-email-followups`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1258-acuse-email-followups.md) (#1258 email lows, p3; Data LOWs before #1204 flag-on) | **Yes** (#1258 merged; covers tracker-clear after 23505, racing-sweep loser, 'alert once' = 24h window) | none for code; **fix tracker-clear / loser-delivery / alert-once before #1204 flag-on** | Engineer (Reviewer + Data + QA) | Acuse/constancia email files (same as #1258 / #1204) |
| [`task-1260-cbtefch-art-date`](../ArggonManager/seller-billing/epic-seller-subscription-billing/story-seller-subscription/task-1260-cbtefch-art-date.md) (#1260 CbteFch ART, p1) | **After** #1256 processor ownership clear / #1260 | none; **blocks** `Billing:PlatformInvoicingEnabled` flag-on | Engineer (Reviewer + QA) | `PlatformSubscriptionInvoiceProcessor` (overlaps #1256 pdf-qr) |
| #1203 send-record retention | **No** | Legal-agreed retention period for `EmailSendRecords` and delivery metadata (AC 1); none documented in the personal-data inventory | Data + Engineer | Would add a migration (`PosDbContextModelSnapshot.cs`, same as #1188) |

**Recommended next parallel task:** *(superseded in refresh-24: `task-1168-followup-lows` is in review (#1254); `task-1165-followup-lows` and `task-1204-deferred-lows` are done; next picks are Agent Lead's from the refresh-24 leaves.)* Keep migrations serialized (shared model snapshot; #1188 closed, follow-up `task-1188-followup-down-invalid-test` is test-only).

## D2 deployment readiness (code side, as of 2026-11-09 ~16:55 ART)

- **Ready on `dev` (flags off):** R3 code blockers (#1206/#1207/#1208/#1210), the #973 Slice 2 access UX series (S2a/S2b/S2c + both follow-ups), #1219 post-insert refund-attempt hardening (#1231), #1184 blockers 7 (#1233) and 8 (#1235), the remaining money-path flag-on blocker (#1237), #1103 Finance N1 (#1239), #1104 hostile `returnUrl` matrix (#1241) and #1189 store-GUC guard on DEFINER attempt purges (#1243); dev is deployable to a non-money environment with all billing/refund flags off.
- **Code still needed before flag-on / money movement:** `task-974-pdf-qr-persistence` (p0, in review (#1256)), ~~`task-973-access-invalidate-on-403`~~ (done #1253), ~~`task-974-monotributo-tripwire`~~ (done #1255), the refresh-24 flag-on blockers (#1266 Legal blockers, #1269, Factura C renderer, #1270, WSFE parser hardening), `task-1188` (**done** #1252; issue **CLOSED**), ~~`task-974-followup-outbox-hardening`~~ (done #1259) / ~~`task-974-worker-issue-sla`~~ (done #1260), `task-1169`/`task-1168` (p2), other #974 leaves (partly gated), `task-1186` (p2, blocked on the unknown-reconcile worker), cash-shift deep-link polish (optional). **Flag-on residual app-state authority** (documented on `task-1219-followup-charge-update-freeze` Notes): the app remains the refund-state authority (charge INSERT + attempt state UPDATE); needs a flag-on app-side control (attestation/outbox) or explicit risk acceptance — not a DB fix. Plus the concurrent-sweep `42501` race follow-up (`AddOrGetByIdempotencyKeyAsync`). **Trial-start flag-on gates** (`task-1103-followup-trial-start-gates`): C4 early-charge detector + MP next-payment-date exposure, audited MP sandbox matrix, legacy Trial+preapproval data check, spec/Terms/UI copy reconcile + Legal sign-off, trial-end conversion path/409 UI mapping, Finance sign-offs on the unbilled grace gap and resubscribe forfeiture.
- **Blocked on external input (cannot be closed by code):** Legal C1–C4 conditions + B3 re-check (Legal/Gonzalo), ARCA NC (contador [NO VERIFICADO]), sandbox refund E2E (MP sandbox credentials), #1005 ACS step-1 deploy (Gonzalo), #971/#748/#741/#1074/#757 prod gates (Gonzalo/prod), plus the **prod deploy itself** (master→Azure, approval on `production`).
- **Deployment itself** (master → Azure, approval on `production`) stays with Gonzalo/DevOps; this board only guarantees the code side is gated and flag-safe.

## #973 Slice 2 follow-ups (post-#1222 … #1229)

- `task-973-s2a-pos-redirect`: **DONE** via [#1222](https://github.com/Arggon/ArggonStores/pull/1222) — `/pos` deny redirect to Facturación, scoped to the POS home; Designer/QA PASS.
- `task-973-s2b-nav-mutate-hide`: **DONE** via [#1224](https://github.com/Arggon/ArggonStores/pull/1224) — Inventory mutate controls gated; Reviewer/QA/Designer PASS.
- `task-973-s2c-bunit-access-ui`: **DONE** via [#1226](https://github.com/Arggon/ArggonStores/pull/1226) — T-ui matrix + design wording aligned; Reviewer/QA/Designer PASS.
- `task-973-s2b-followup-mutate-surfaces`: **DONE** via [#1227](https://github.com/Arggon/ArggonStores/pull/1227) — settings/details inert forms, Dashboard restock links, Inventory copy; 2 Design-gate rounds.
- `task-973-s2b-followup-ops-mutate-surfaces`: **DONE** via [#1229](https://github.com/Arggon/ArggonStores/pull/1229) — Customers/Orders/SalesHistory + attention resolve gated, capability-aware partial-refund banner; 2 Design-gate rounds; ADO 1263 green.
- `task-973-access-invalidate-on-403` (p2): **open** follow-up — wire `Invalidate` + reload caps on 403 `store_access_denied`.
- `task-973-pd4-pastdue-reminders`: still blocked on #1005 ACS sends.
- Slice 2 read-only UX class is now **closed** on `dev` (flags off).

## R3 blockers (from Legal's B3 FAIL at dev ce60793d, #745 comment 6647544795)
`Billing:SelfServiceCancelEnabled` and `Billing:AcuseEmailDeliveryEnabled` stay **OFF** (as do the new `ArrepentimientoAutoRefundEnabled` / `ArrepentimientoLiveRefundsEnabled`). R3 and the QA 976c re-run stay on hold until the deferred flag-on items below clear.
- #1206 (B3 blocker 1 — shared acuse/constancia flag split): **done** via [#1213](https://github.com/Arggon/ArggonStores/pull/1213) head `2c5e90de`, merge `356916f3`. New flag `Billing:AcuseEmailDeliveryEnabled` ships **default false** with **no prod override**.
- #1207 (B3 blocker 2 — constancia delivery/view): **done** via [#1215](https://github.com/Arggon/ArggonStores/pull/1215) head `31f4b77c`, merge `fb706524`. Issue [#1207](https://github.com/Arggon/ArggonStores/issues/1207) **CLOSED** (verified with `gh issue view`).
- #1208 (B3 blocker 3 — pending copy): **CLOSED** / completed (`gh` 2026-11-05 ~13:02 ART). Closing note: AC1/AC3 (Version A copy + tests) landed in [#1215](https://github.com/Arggon/ArggonStores/pull/1215) (`fb706524`); **AC2** (DecidedAt/EffectiveAt + new constancia version on refund settle) **moved under #1210**.
- #1210 (B3 blocker 4 — arrepentimiento refund, option (a) automatic MP refund): **core done** via [#1218](https://github.com/Arggon/ArggonStores/pull/1218) head `6365f2a2`, merge `0b7db21f`. Issue [#1210](https://github.com/Arggon/ArggonStores/issues/1210) **CLOSED** (completed). Delivered: refund-attempt data model + migrations, MP refund client with idempotency key and live-refund latch, worker with retry cap / overdue alert, decided constancia + new version on settle (former #1208 AC2). #1218 closes [#1220](https://github.com/Arggon/ArggonStores/issues/1220) (**CLOSED**). Leaves: data-model and api-client **done**; worker **blocked** (webhook reconcile deferred); security-review, arca-nc, sandbox-e2e **deferred**. #1209 closed as a duplicate.

## Flag-on: DEFERRED (not the next coding task)
- Legal C1–C4 (conditions from Legal provisional re-gate on #1218).
- [#1219](https://github.com/Arggon/ArggonStores/issues/1219) column-scoped UPDATE freeze on `SubscriptionChargeRefundAttempts` — **CLOSED** via [#1231](https://github.com/Arggon/ArggonStores/pull/1231) (`e26b0506`). Residual money-path work is tracked in `task-1219-followup-charge-update-freeze` (p1).
- [#1184](https://github.com/Arggon/ArggonStores/issues/1184) blocker 7 — done #1233; blocker 8 — done #1235. [#1219](https://github.com/Arggon/ArggonStores/issues/1219) is post-insert hardening only; the remaining money-path flag-on blocker `task-1219-followup-charge-update-freeze` is **done** via [#1237](https://github.com/Arggon/ArggonStores/pull/1237) (`e83a0265`). #1184 stays **OPEN** for its other purge/legal items.
- [#1103](https://github.com/Arggon/ArggonStores/issues/1103) Finance N1 (preapproval start vs trial end) — **done** via [#1239](https://github.com/Arggon/ArggonStores/pull/1239) (`c7041358`): active-trial start blocked `409 trial_active`; flag-on conditions in `task-1103-followup-trial-start-gates`.
- ARCA NC: `task-1210-mp-refund-arca-nc` (contador question, [NO VERIFICADO]).
- Sandbox E2E: `task-1210-mp-refund-sandbox-e2e`.
- Also on the board: dedicated MP refund webhook reconcile (`task-1210-mp-refund-worker`) and `task-1210-mp-refund-security-review`.

## #1184 flag-on blockers
- Blocker 7: the decided-at fix, leaf task-745-constancia-decided-at-nullable (Data, p0). **Done** via #1233 (`d4fff1ab`).
- Blocker 8: the retry-query bound, leaf task-745-acuse-retry-query-bound (Data, p1). **Done** via #1235 (`400c77a6`).

## PRs
- #1205 (board): **merged** into `dev` at `88eaf16e` (head `5ac8b348`). Brought this doc and the #1210 MP auto-refund leaves onto `dev`.
- #1211 (#1186): **done** — merged into `dev` at `20f64391`.
- #1212 (board remaining-work refresh-1): **merged** into `dev` at `0ff40827`.
- #1213 (#1206): **done** — merged into `dev` at `356916f3` (head `2c5e90de`).
- #1214 (board remaining-work refresh-2): **merged** into `dev` at `df30f306`.
- #1215 (#1207 delivery + #1216 XSS + #1208 AC1/AC3): **merged** into `dev` at `fb706524` (head `31f4b77c`). Fixed [#1216](https://github.com/Arggon/ArggonStores/issues/1216) stored XSS (`Closes #1216`; issue **CLOSED** / completed). Refs #1207 but did **not** auto-close it. Also delivered #1208 AC1/AC3 (Version A).
- #1217 (board remaining-work refresh-3): **merged** into `dev` at `4d1dff2c` (head `6052ebb3`).
- #1218 (#1210 auto MP refund): **merged** into `dev` at `0b7db21f` (head `6365f2a2`). Closes #1220; #1219 stays open. *(superseded: #1219 later CLOSED via #1231)*
- #1221 (board remaining-work refresh-4): **merged** into `dev` at `099278db` (head `4d430e30`).
- #1222 (#973 S2a POS deny redirect): **merged** into `dev` at `a1e65759` (head `cff90ffb`). Flags untouched — no code flags, ACS or prod changes.
- #1224 (#973 S2b catalog mutate-hide): **merged** into `dev` at `5c81bc09` (head `a3e01d19`). Reviewer + QA + Designer PASS; ADO 1248 green (ci + css-bundle + e2e). Flags untouched.
- #1226 (#973 S2c T-ui suite + design wording): **merged** into `dev` at `2126f5de` (head `ebd4362a`). Reviewer + QA + Designer PASS; ADO 1253 green (ci + css-bundle + e2e). Tests/docs only.
- #1227 (#973 S2b follow-up mutate surfaces): **merged** into `dev` at `8ba9a3ec` (head `7dd61bb3`). Reviewer + QA + Designer PASS (Design gate two rounds: inert forms + recovery copy); ADO 1257 green. Flags untouched.
- #1228 (board remaining-work refresh-7): **merged** into `dev` at `88cbe053` (head `c891d969`).
- #1229 (#973 S2b follow-up op surfaces): **merged** into `dev` at `7cb8428a` (head `5a3665b1`). Reviewer + QA + Designer PASS (two Design-gate rounds: attention-resolve gating + capability-aware banner copy); ADO 1263 green (`ci` 5m12s + `css-bundle` + `e2e` 5m38s). Flags untouched.
- #1230 (board remaining-work refresh-8): **merged** into `dev` at `e37db929` (head `7c92df75`).
- #1231 (#1219 refund-attempt column freeze): **merged** into `dev` at `e26b0506` (head `8e1ef53b`). Reviewer + Security/Data + QA PASS; ADO 1266 green (`ci` 5m15s + `e2e` 6m1s). Flags untouched.
- #1232 (board remaining-work refresh-9): **merged** into `dev` at `9a6fcd7e` (head `c5b81809`).
- #1233 (#745 constancia decision dates): **merged** into `dev` at `d4fff1ab` (head `edd0f851`). Reviewer + Data/Security + QA PASS after a Data-gate P0 fix (INSERT fill trigger neutralized); CI build 1270 was queued on the backed-up self-hosted pool at merge — QA verified the migration chain and `has-pending-model-changes` clean locally. Flags untouched.
- #1235 (#745 acuse retry window bound + index): **merged** into `dev` at `400c77a6` (head `a6f3efa4`). Reviewer + Data (3 rounds) + QA PASS; Data confirmed the concurrent self-heal SQL and measured the range index on 200k rows (6.4 ms vs 221 ms unbounded). CI build 1276 was queued at merge; local targeted/full runs are the execution evidence. Flags untouched.
- #1236 (board refresh-11): **merged** into `dev` at `39674dd9`.
- #1237 (#1219 follow-up money-path hardening): **merged** into `dev` at `e83a0265` (head `e6556f28`). Reviewer + Security/Data + QA PASS after fixing the gates' High (attempt insert guard now pins the initial Pending state + strict amount equality). CI `ci` passed (7m4s) with `e2e` still running at merge; full local Api suite 2891/2891. Flags untouched; flag-on residuals recorded on the leaf.
- #1238 (board refresh-12): **merged** into `dev` at `b28b631b`.
- #1239 (#1103 preapproval start vs trial end): **merged** into `dev` at `c7041358` (head `9cb68cc7`). Reviewer + Finance + QA PASS on the revised strategy (block active-trial start instead of MP `start_date`); Billing 367/367, full Api 2894/2894, format green. Finance PASS covers the code only — flag-on conditions tracked in `task-1103-followup-trial-start-gates`. Flags untouched.
- #1240 (board refresh-13): **merged** into `dev` at `248e968b`.
- #1241 (#1104 hostile returnUrl matrix): **merged** into `dev` at `376396da` (head `9c6a857e`). **Test-only** (no `src/` change): 23 hostile cases rejected with `return_url_forbidden` + zero MP calls, 5 normalization cases, 3 omitted-returnUrl cases. Reviewer + QA PASS (StartPreapprovalTests 40/40, Billing 398/398, full Api 2925/2925, format green).
- #1242 (board refresh-14): **merged** into `dev` at `4f875e94`.
- #1243 (#1189 store-GUC guard on attempt purges): **merged** into `dev` at `f45d505c` (head `f2e6fdd1`). Reviewer + Data + QA PASS after the gates' ART-date flake fix; **CI build 1289 green** (`ci` 7m7s, `e2e` 5m15s) before merge. Migration `20261106180058` (raw SQL, no model change); `Down` restores pre-guard bodies; EXECUTE still withheld (guard is mistake-proofing, not authz).
- #1244 (board refresh-15): **merged** into `dev` at `bde466f3`.
- #930 / #838 / #843: **merged** into `dev` at `e15ce441` / `07d0cb52` / `67ade7b5`.
- #1245 (board refresh-16): **merged** into `dev` at `32acde02`.
- #1246 (board refresh-17): **merged** into `dev` at `d90fbe4e`.
- #1247 (board refresh-18): **merged** into `dev` at `91e88e41`.
- #1248 (#974 invoice outbox worker): **merged** into `dev` at `48bd0d5e` (head `ef24411b`). Flags untouched.
- #1249 (board refresh-19): **merged** into `dev` at `b09d9388`.
- #1250 (board remaining-work refresh-20): **merged** into `dev` at `22915e81` (head `e3eb6ae0`). Parallel-mode top section, monotributo tripwire in progress, new leaves `task-1165-followup-lows` / `task-1204-deferred-lows`; #1221 Reviewer nits folded.
- #1251 (board remaining-work refresh-21): **merged** into `dev` at `2bd86b36` (head `a7054b3d`). Manual-cae ARCA-verify revise; receptor deadline + SPEC path; monotributo A+K; issuer CUIT decision (no number).
- #1252 (#1188 drop redundant attempts InvoiceId index): **merged** into `dev` at `3fe5cfa2` (head `f5280522`). Data leaf done; issue #1188 later **CLOSED** (completed).
- #1261 (board remaining-work refresh-22): **merged** into `dev` at `f2baac77` (head `27abeeba`).
- #1262 (board refresh-23): **merged** into `dev` at `1e30523c` (head `919647ee`).
- #1253 (#973 access invalidate on 403): **merged** into `dev` at `1e27bfcb` (head `f20e34f2`). Leaf `task-973-access-invalidate-on-403` done.
- #1265 (board leaves for #1258/#1259/#1260): **merged** into `dev` at `37dc7c1c` (head `d2fcc8f0`).
- #1258 (#1204 deferred lows): **merged** into `dev` at `135b0755` (head `9dd733d2`). Leaf `task-1204-deferred-lows` done; residual lows on `task-1258-acuse-email-followups`. #1204 stays **OPEN**. Flags untouched.
- #1267 (arggonstores.com step 1, PUBLIC_ORIGIN): **merged** into `dev` at `4791e04b` (head `0fd924e7`). Merge is code only; deploying with `PUBLIC_ORIGIN` still needs Gonzalo's OK.
- #1257 (#1165 follow-up lows): **merged** into `dev` at `4e09d5cc` (head `39c17394`). SelfServiceCancel stays off.
- #1255 (#974 monotributo tripwire A+K): **merged** into `dev` at `d00d14b6` (head `daf8a291`). #974 stays **OPEN**.
- #1254 (#1168 follow-up lows, band eval): **merged** into `dev` at `30472e59` (head `552f781f`). Leaf `task-1168-followup-lows` done; ADO 1370 green. Flags untouched.
- #1274 (board refresh-24): **merged** into `dev` at `01e7619c` (head `5f80c0ba`).
- #1275 (board refresh-25): **merged** into `dev` at `1383dd5e` (head `c1b355af`).
- #1268 (`api.arggonstores.com` custom domain): **merged** into `dev` at `7f3f0d3e` (head `e7e92428`, 2026-11-10 05:59 ART). Leaf `task-arggonstores-com-api-domain` done. Gates verified: Architect (review 5837732269), Security carry-over (comment 6760848164), and QA (comment 6762924052, ADO 1376) on GitHub; Reviewer per the release plan §17.2 (not on GitHub); DevOps PASS at `e7e92428` (author; ADO 1376 green; comment 6763792100). `task-csp-drop-azurecontainerapps-wildcard` stays todo (needs 2 weeks stable on api.*). Nothing in prod changed.
- #1266 (#974 receptor CUIT/DNI + IVA condition, `CondicionIVAReceptorId` on CAE): **merged** into `dev` at `498754ab` (head `233ff529`, a dev merge-in on the same code as `cb936325`). Leaf `task-974-receptor-doc-required` done. Flags untouched (`SubscriptionsEnabled` / `PlatformInvoicingEnabled` stay off).
- #1279 (check-app-role R-D1 / G-1): **merged** into `dev` at `dc46e952` (head `e0dd19e6`, 2026-11-10 07:34 ART). Leaves `task-release-check-app-role-pr` and `task-check-app-role-admin-only-1279` done. Posted at `e0dd19e6`: Security PASS (comment 6763886624), QA PASS (comment 6765082642, ADO 1395), Reviewer PASS (comment 6771785699; post-merge record at the exact merged head, ADO 1395 green). Data is the author, not an independent gate.
- #1259 (#974 outbox hardening, NeedsReceptor backfill `20261110013000`): **merged** into `dev` at `0a540167` (head `4d1c5bb8`, 2026-11-10 07:56 ART). Leaf `task-974-followup-outbox-hardening` done. Posted at `4d1c5bb8`: Architect + Data re-gate PASS (review 5840599333), Data PASS (review 5840614424), Security PASS (comment 6765352531), QA PASS (comment 6765493694, ADO 1398), Reviewer PASS (comment 6771784710; post-merge record at the exact merged head, ADO 1398 green). Flags untouched.
- #1286 (check-app-role R-D2 exception): **merged** into `dev` at `e67e1657` (head `4eb33704`, 2026-11-10 10:31 ART). Leaf `task-check-app-role-definer-owner-rd2` done. Posted at `4eb33704`: Reviewer PASS (review 5842236367), Security PASS (comment 6766404481), QA PASS (comment 6767179008, ADO 1408). No Data gate (Data is the author). Flags untouched.
- #1278 (migrateOnly / migrationTarget / migrationCommandTimeout): **merged** into `dev` at `d04733e9` (head `f8fa4ed4`, 2026-11-10 10:46 ART). Leaf `task-release-migrate-only-pipeline` done. Posted at `f8fa4ed4`: Reviewer PASS (review 5842235741), Security PASS (comment 6767232160), Architect PASS (review 5841732900), QA PASS (comment 6768219507, ADO 1421). Flags untouched.
- #1293 (export best-effort purge marker): **merged** into `dev` at `7ea53454` (head `104176e18eff04342dc8ba404088f002bda15f54`, 2026-11-10 13:14 ART). Leaf `task-export-mark-purge-flag-gate` done. Posted at `104176e1`: Reviewer PASS (review 5842785250, conditional on ADO 1435), Security PASS carries (comment 6768961214), QA PASS (comment 6770213862, ADO 1435). **Unverified:** Data (M2 confirmed in comment 6768674184; no PASS at the merged head; Lead to confirm). Flags untouched.
- #1260 (#974 worker issue SLA): **merged** into `dev` at `90957f98` (head `2685f91da98a621b9936356cb361422fa0961ba0`, 2026-11-10 13:14 ART). Leaf `task-974-worker-issue-sla` done. Posted at `2685f91d`: Architect + Data re-gate PASS (review 5842182681), Data PASS (review 5842229237), Reviewer PASS (review 5842234600, ADO 1415), DevOps PASS (comment 6767955430), Security PASS (comment 6768025411), QA PASS (comment 6769451510, ADO 1415). Legal (FYI) has no verdict. Flags untouched.
- #1280 (zero-percent labeled API rollout): **merged** into `dev` at `89eb04b9` (head `1174873846b33569149b18cb1f1321206a78239d`, 2026-11-10 13:15 ART). Leaves `task-release-apphost-zero-percent-revision` and `task-api-zero-percent-revision-rollout` done. Posted at `11748738`: Architect PASS (review 5844705896), Reviewer PASS (review 5844727548), Security PASS (comment 6771863137; S7 fixed — pipeline `cutover` mode, `api-cutover.sh` deleted), QA PASS (comment 6771929109, ADO 1444). **Unverified:** DevOps (S7/S8/S9 fixed comments at this head; no formal PASS; Lead to confirm). Dev ACA rehearsal planned, not run, needs Gonzalo's OK. Flags untouched.
- #1292 (#1291 step 1, M57 `RevokeNonAppDefinerExecute1291`): **merged** into `dev` at `a07867e7` (head `9fe89f2c1c16656537eaafda7862d5edfc77c442`, 2026-11-10 14:31 ART). Leaf `task-revoke-definer-execute-1291-m57` done and now in the promotion `depends_on`. **M57 must still run on prod** (merged on `dev` is not deployed). Posted at `9fe89f2c`: Reviewer PASS (review 5845409398, conditional on ADO 1450, which QA confirmed green), Security PASS carries (comment 6772748578), QA PASS (comment 6773909167, ADO 1450). **Unverified:** Architect (PASS at `d7ff4268`, review 5842051537, not at the merged head; Lead to confirm). Data is the author, not an independent gate. Flags untouched.
- #1295 (#1280 follow-ups H3–H5, N1–N3): **merged** into `dev` at `41eebf3f` (head `ee5828153e0b5678542593defe337ae0f18e8f70`, 2026-11-10 14:32 ART). Leaf `task-api-zero-percent-revision-rollout` (same leaf as #1280). Posted at `ee582815`: Architect PASS (review 5846220485), Reviewer PASS (review 5846233383, ADO 1449), Security PASS (comment 6774166106). **Unverified:** QA (no verdict at the merged head; Lead to confirm). Flags untouched.
- #1276 (list-refunds fail closed / #1257 follow-up): **merged** into `dev` at `02a90084` (head `e7dc7abb6caa182946a4742b9fe3e7ba41e0ea11`, 2026-11-10 14:32 ART). Leaf `task-1257-sum-refunds-fail-closed` done. Posted at `e7dc7abb`: Reviewer PASS (review 5846227147), Architect PASS (review 5846250958), Security PASS carries (comment 6774127453), QA PASS (comment 6774205912, ADO 1451), Finance PASS with nits (comment 6774183689). Legal is a flag-on gate (PASS with conditions at `c175a6ba`, comment 6768134679; no verdict at the merged head). Flag-on conditions stay open on the leaf. Refund flags stay **off**.
- #1199: held for prod.

## Decisions recorded (2026-11-09)

- **Issuer identity:** Gonzalo confirmed Nov 9, 2026 ~17:16 ART (via Agent Lead): ArggonStores invoices (Factura C) are issued under Gonzalo's personal CUIT as a monotributista, not a company CUIT. (Do not record the CUIT number.) Also noted on `task-974-arca-factura-c-impl`, `task-974-rece-wsfe-adapter`, and `docs/billing/monotributo-tripwire.md`.
- **Trial → paid:** 2-step flow — invoice (receptor) data first, then payment (~17:11 ART).
- **Monotributo tripwire:** starts at categoría **A**; services ceiling **K**; H-default retired.
- **Receptor Designer SPEC rev 3:** done (two-step, Legal answers, Engineer Q8/Q9). Summary in-repo: [`docs/billing/receptor-doc-spec-summary.md`](billing/receptor-doc-spec-summary.md); full source box `/workspace/arggonstores-ux/task974-receptor-doc/`.

## Decisions recorded (2026-11-10)

- **#1267 residual risk ACCEPTED by PM** (not a merge or deploy OK): at cutover to the canonical apex, guest order tokens / sessions stored on the SWA origin are lost. Conditions, both confirmed by DevOps: cutover in a low-traffic window, **weekdays 07:30–09:00 ART**; **no emailed link uses the old host** (emailed links use `PUBLIC_ORIGIN`). Recorded on `task-arggonstores-com-public-origin`.
- **#1270 OPEN** (Azure Blob platform-invoice PDF adapter + null `PdfBlobUri` backfill, Architect H1–H5); Legal requirements and the Legal gate added Nov 10. Board leaf `task-1270-pdf-blob-adapter` (`issue: 1270`); H4 is ticked once #1256 merges.
- **Legal on #1256** (team-box memo, 2026-11-10): QR encoding **PASS**; PDF / archive **CHANGES** before production invoicing (durable store + real renderer missing; flags off); contador items **12** (QR host), **13** (PDF fields) and **17** (archive the PDF vs. the data) open. Legal also noted the PR body's "Legal verified" wording overstated earlier host research.
- **Factura C QR host:** Legal verified the official spec host `https://www.arca.gob.ar/fe/qr/` (repo default), **pending the contador**.

- **Release plan defaults (master..dev): accepted by Gonzalo (relayed by Agent Lead, 2026-11-10)**, quote: *"Accept all eight release-plan defaults"*. Per the plan's §18 record, the eight are the defaults that needed his decision: **G-4, G-5, G-8, G-9, G-10** (the clone, approved separately), **G-11, G-13, G-14**. The record also covers the items Security, Legal and the Architect had already settled (**G-1, G-2, G-3, G-6, G-7, G-12**) and the Legal self-signup gate (§5). Plan at box `/workspace/release-plan-master-dev/RELEASE-PLAN.md`. Each default as written in §18:
  - **G-1** check-app-role: a Data PR accepts exactly one `arggon_app` member (`admin=t, inherit=f, set=f`), and only the `-v migrator`; harness pass/fail tests; don't pre-create `arggon_app` → `task-release-check-app-role-pr`.
  - **G-2** SECURITY DEFINER owner: the LOGIN migrator stays owner until PR-B, with an exception for the 10 named functions only (#1286). NOLOGIN owner + `ALTER FUNCTION OWNER` ship as their own later D3 release, gated by Security → `task-1286-d3-definer-owner-retirement` (`issue: 1287`). **Blocks PR-B only;** it does not block the current promotion (Days A, B and C), which ships with the R-D2 exception.
  - **G-3** purge/invoicing flags: keep both off; Day B/C precondition reads false; no ad hoc `GRANT arggon_app TO api`.
  - **G-4** M05 payment-id backfill: no-go for W3 until C14/C14b/C14c are clean and Gonzalo signs off.
  - **G-5** policy exceptions: consecutive weekdays (D-1 dry run + Day A + B + C) and more than one risky migration per morning.
  - **G-6** #1036: a NULL-only fill-trigger migration before M27, dropped after cutover; no payment pause. Emergency CHECK-drop pre-approval default **no**, ask live → `task-1036-storeid-fill-trigger` / `-drop`.
  - **G-7** Legal seeds M10/M17/M20: ship as-is, forward-only; rollback below M10 = PITR. **Prod self-signup stays CLOSED** (via a default-off acceptance gate) until a lawyer reviews the Terms and DPA → `task-release-merchant-agreement-draft-gate`.
  - **G-8** catalog rows created between Day A and Day B: a read-only preview at Day B start; if > 0, re-run `AddCatalogOwnership.BackfillSql` as the migrator.
  - **G-9** owner re-verification: tables done (G6, build 803); re-verify sequences/functions/types/schema on Day A; fix only with Gonzalo's OK.
  - **G-10** Step B-0: **one PITR clone before Day A**, within the 7-day retention: real-data prechecks, W1→W4 timed, check-app-role re-baseline; deleted the same day. NOT RUN; DevOps confirms Gonzalo's OK for creating the server.
  - **G-11** `MIGRATION_COMMAND_TIMEOUT`: Day A W1 = 0; W2, Day B, Day C = 900; 0 only if the clone shows a >300 s command.
  - **G-12** Day C split: Day B = W3; Day C = fill trigger + W4 + app; merge into one morning only if B-0 shows <35 min; accept M07's one-night `QuantityRestored` gap.
  - **G-13** Plan A migrate-only PR (DevOps); manual `efbundle <target>` as the migrator SP only with Gonzalo's OK; never Plan B → `task-release-migrate-only-pipeline`.
  - **G-14** merges/promotion and domain steps: merge after their gates; promote once; freeze master until Day C. **Note:** plan §17.2 step 5 still says "Freeze master until Day B is done"; that is being corrected to Day C (G-14 governs; PM, 2026-11-10). Each merge, DNS change, MercadoPago panel step, promotion and deploy still needs Gonzalo's own explicit OK.

## Waiting on Gonzalo
- **Open question (refresh-26): which lawyer reviews the Terms and DPA, and when?** That review blocks reopening prod self-signup (`task-release-merchant-agreement-draft-gate`). Self-signup stays closed until then.
- ACS step 1: waiting on his what-if OK.
- #757, #1074, #971: prod gates and decisions.
- ~~**#1188 ready to close**~~ **CLOSED** (completed via #1252; verified with `gh` 2026-11-09). *(superseded)*
- The contador pack stays **DRAFT and unsent** until he decides. Legal's draft is at box path `/workspace/compliance/counsel-brief-974-factura-c.md` §6 (not in the repo — name only here).
- ACS: an open decision.
- Also open: closing #972, and moving #989 out of D2.

## External blockers (receptor / contador)

- **Contador Q1 — signed `CondicionIVAReceptorId` table** for Factura C (live homologation `FEParamGetCondicionIvaReceptor(ClaseCmp="C")`, re-check before prod). Until signed, `ConditionSeed` stays empty and the receptor UI fails closed — **blocks saving receptor data**, and therefore automated issuing readiness before **2026-12-01**. Tracked on `task-974-receptor-doc-required` and SPEC §12 Q1.

## Flag-on blockers added in refresh-24

- **Legal #1266 prod blockers** (each blocks flag-on): `task-1266-condition-seed-or-feparam` (p0, before **2026-12-01**), `task-1266-nc-c-condicion-iva`, `task-1266-record-cae-admin-condicion-id`, and #1269 → `task-1269-startpreapproval-receptor-check` (`issue: 1269`, blocks `SubscriptionsEnabled`). Plus `task-1266-needsreceptor-out-of-window-ops` (**flag-on blocker on Legal's authority**; now titled as such, labels `legal` + `ship-blocker`: ops visibility — alert, list or metric — and an audited resolution path before flag-on). Optional: `task-1266-fecompconsultar-last-authorized`.
- **MonotributoTripwireEnabled flag-on:** `task-1255-tripwire-flag-on-conditions` (Legal PASS-with-conditions items C1–C3 + doc nits).
- **Release master..dev → `story-release-master-dev`** (refresh-26; plan at box `/workspace/release-plan-master-dev/RELEASE-PLAN.md`). Blockers: `task-release-merchant-agreement-draft-gate` (Engineer), `task-1036-storeid-fill-trigger` (Engineer), `task-release-migrate-only-pipeline` (DevOps; **done** #1278 `f8fa4ed4` / `d04733e9`), `task-release-apphost-zero-percent-revision` (DevOps: AppHost PR; **done** #1280 `11748738` / `89eb04b9`), `task-release-check-app-role-pr` (Data; **done** #1279). Plus `task-export-mark-purge-flag-gate` (**done** #1293 `104176e1` / `7ea53454`) and `task-revoke-definer-execute-1291-m57` (**done** #1292 `9fe89f2c` / `a07867e7`; both now in the promotion leaf `depends_on`). **M57 must still run on prod** (merged on `dev` is not deployed). Then `task-release-promote-dev-to-master` (single promotion; master frozen until Day C), then `task-1036-storeid-fill-trigger-drop`. Schedule (Data; Gonzalo accepted the defaults; checked against the plan §7/§18):
  - Step B-0 PITR-clone rehearsal **before Day A** (G-10; NOT RUN).
  - **Day A** = W1 (the D2 migrations) + W2 (`AddAppDbRole`).
  - **Day B** = W3, with the master app still serving.
  - **Day C** = the #1036 fill trigger, then W4, then the deploy at 0% with a smoke, then the cutover.
  - Days B and C merge into one only if the PITR-clone rehearsal fits in 35 minutes.
  - M05 waits on the payment-id checks (C14/C14b/C14c) plus Gonzalo's sign-off.
  - The purge and invoicing flags must read false.
  - Every merge, DNS change, MercadoPago panel step, promotion and deploy needs Gonzalo's own explicit OK.
  - **Migration count:** **57** on `dev` @ `02a90084` (M01–M57, ending `20261110140000_RevokeNonAppDefinerExecute1291`, from #1292). **M57 is on `dev` only; it must still run on prod.** Counted as the master..dev migration-file delta. Regenerate the manifest and G5 lists.
- **Engineer order (refresh-27 continued):** ~~#1276 (`task-1257-sum-refunds-fail-closed`)~~ (done #1276 `e7dc7abb` / `02a90084`; refund flags stay off; flag-on conditions remain on the leaf), ~~#1260 (`task-974-worker-issue-sla`)~~ (done #1260 `2685f91d` / `90957f98`), then `task-1255-nc-same-window-netting` (p2, #1285). The Engineer also authors the #1036 fill-trigger PR (`task-1036-storeid-fill-trigger`), with **Architect** and **Data** gating it.
- **Release blocker (master..dev, Legal):** `task-release-merchant-agreement-draft-gate` (p1). On `dev`, `StoreService.RegisterAsync` requires Merchant Agreement acceptance against draft Terms `2026-11-02-draft-3` / DPA `2026-10-31-draft-2` (`MerchantAgreementOptions` defaults), and no flag turns it off. Accepted: prod self-signup stays **closed** via a default-off acceptance gate until a lawyer reviews the Terms and DPA. Final texts ship as a new forward-only seed + `MerchantAgreement:TermsVersion`/`DpaVersion` config. Release plan: `/workspace/release-plan-master-dev/RELEASE-PLAN.md`.
- **Release blocker (master..dev Day B, Architect):** `task-1036-storeid-fill-trigger` (p1). It adds a new migration between `20261103140000` and `20261103183115` (M27) with a BEFORE INSERT OR UPDATE fill trigger on `PaymentTransactions."StoreId"`, so the master app's payment INSERTs don't fail on the #1036 CHECK. Per the plan (Architect memo §1), it first runs `ADD COLUMN IF NOT EXISTS "StoreId"` (the column is otherwise added by M27). Drop later via `task-1036-storeid-fill-trigger-drop` (p2, after cutover + green prod smoke).
- **Release blocker (Plan A, DevOps):** DevOps owes a migrate-only / `MIGRATION_TARGET` pipeline PR → `task-release-migrate-only-pipeline` (p1).
- **Release blocker (master..dev, Engineer / Data):** `task-export-mark-purge-flag-gate` **done** via [#1293](https://github.com/Arggon/ArggonStores/pull/1293) (`104176e1` / `7ea53454`). `task-revoke-definer-execute-1291-m57` **done** via [#1292](https://github.com/Arggon/ArggonStores/pull/1292) (`9fe89f2c` / `a07867e7`). Both leaf ids are now in the promotion leaf `depends_on`. **M57 must still run on prod** (merged on `dev` is not deployed). #1290 and #1294 stay open until then.
- **PlatformInvoicing flag-on (refresh-26):** `task-1259-failed-hook-ops-hatch` (p1, `issue: 1283`; Architect #1259 M2, review 5839734993). It is an ops-only Failed→Pending hatch for `ISSUER_NOT_CONFIGURED` / `CHARGE_NOT_FOUND` / `GATEWAY_NOT_CONFIGURED`, needed because #1259 removed `RequeueFailedAsync`. #1259 has merged.
- **Arrepentimiento refund flag-on:** `task-1257-sum-refunds-fail-closed` is **done** (#1276 `e7dc7abb` / `02a90084`); the refund flags stay **off**. Flag-on conditions stay open on the leaf: Legal 1–6, Finance's N3-superseded remainder top-up (Warning log + `topped_up` meter), the Reviewer's must-land items, and #1284 / `task-1276-mp-null-body-unknown`.
- **PlatformInvoicing flag-on:** `task-974-factura-c-pdf-renderer` (p1), `task-1270-pdf-blob-adapter` (#1270), `task-1256-wsfe-parser-hardening` (p1, must-fix Resultado/CantReg/Errors), `task-1260-sla-alert-iac` (DevOps, p2; default-off, unapplied; applying in prod needs Gonzalo's OK).

## Engineer backlog (do not start until Agent Lead assigns; current assignments at top)

- **New in refresh-24:** `task-974-factura-c-pdf-renderer` (p1), `task-1270-pdf-blob-adapter` (p1, #1270), `task-1256-wsfe-parser-hardening` (p1), `task-1256-data-security-followups` (p2, incl. #1263 fix 2), the #1266 leaves above, `task-1266-apiclient-401-retry-store-bind` (p2, Security), `task-1266-followup-lows` (p3), `task-1255-tripwire-followups` (p3), `task-1257-cancel-followup-p3s` (p3), `task-1257-sum-refunds-fail-closed` (p1, blocks refund flag-on; + #1254 Reviewer re-read catch), `task-release-merchant-agreement-draft-gate` (p1, **release blocker** for master..dev Day B; Legal), `task-1036-storeid-fill-trigger` (p1, **release blocker**; Architect), `task-1036-storeid-fill-trigger-drop` (p2, after cutover), `task-release-check-app-role-pr` (Data, p1), `task-release-migrate-only-pipeline` / `task-release-apphost-zero-percent-revision` (DevOps, p1), `task-release-promote-dev-to-master` (DevOps, p1, last), `task-1254-security-p3s` (p3), `task-mp-offline-date-of-expiration` (p2, #1268 Architect H1). DevOps: `task-1255-tripwire-alert-routing` (p2), `task-1267-1268-domain-lows` (p3; + #1268 Security P3s on `deploy-prod.sh`), `task-cors-remove-legacy-swa-origin` (p3). PM/Finance: `task-1255-contador-nc-window-questions` (p2; pack stays draft/unsent), `task-1255-tripwire-flag-on-conditions` (Finance, p1; Legal C1–C3; blocks `MonotributoTripwireEnabled`, which stays false). **Added in refresh-26:** `task-1259-failed-hook-ops-hatch` (p1, #1283, blocks PlatformInvoicing flag-on), `task-1276-mp-null-body-unknown` (p2, #1284, #1276 Reviewer LOW), `task-1255-nc-same-window-netting` (p2, #1285, Finance + Legal spec; after #1276 and #1260), `task-1286-d3-definer-owner-retirement` (p1, #1287, Data; **blocks PR-B only**, post-release; the current promotion ships with the R-D2 exception and does not depend on this leaf), `task-1260-sla-alert-iac` (DevOps, p2; #1260 DevOps non-blocking item; default-off unapplied alert IaC; **blocks** PlatformInvoicing flag-on; after the clone rehearsal and the #1278/#1280 fixes), `task-1286-check-app-role-hardening` (Data, p2, #1288; Reviewer findings on #1286; **not a release blocker**), `task-1260-sweep-lows-followup` (Engineer, p2; #1260 L1/L2/L3; no-live-invoice breach is DevOps item 5 on #1260, comment 6766503704; H2 MarkIssued/MarkFailed lease check stays on `task-1259-outbox-lease-hardening`; Data INFO #3 deferred, accepted as is), `task-pipeline-secrets-off-cmdline` (DevOps, p2; no issue; Security + DevOps + Reviewer; pre-existing Security finding, not part of #1280: pass `ADMIN_PASSWORD` and the SWA deploy token through env/stdin/0600 file, not argv; grep other pipeline secrets and add a CI check), Security P3 from #1293 on `task-1003-operational-purge` (any ops/manual export-marker path needs a Security gate and must never be a raw SQL runbook step; audited, role-gated app path only). **#1280** is **done** at head `11748738` / merge `89eb04b9` (see refresh-27). The strict api EXECUTE / P07 scope from `task-1286-check-app-role-hardening` is tracked in fully gated #1290 (`42bb5908`, leaf `task-check-app-role-definer-execute-strict` on that PR only) and fully gated follow-up #1294 (`a00f6a76`); **order:** M57 on prod, then #1290, then #1294. **#1292** (M57, leaf `task-revoke-definer-execute-1291-m57`) is **done** (`9fe89f2c` / `a07867e7`); **M57 must still run on prod**. `task-export-mark-purge-flag-gate` is back on the board (done #1293).

- task-1186-reconcile-sanitize-keep-previous — **blocked** on `task-974-worker-unknown-reconcile` (guard side already on dev)
- ~~task-974-worker-invoice-outbox~~ **done** #1248
- ~~task-1189-cn-attempts-purge-store-guard~~ **done** #1243
- ~~task-1104-hostile-returnurl-tests~~ **done** #1241
- task-1103-followup-trial-start-gates (p1 — flag-on gates: C4 detector, MP sandbox matrix, copy/spec reconcile)
- ~~task-1103-preapproval-start-date-trial-end~~ **done** #1239
- ~~task-1219-followup-charge-update-freeze~~ **done** #1237
- ~~task-745-constancia-decided-at-nullable~~ **done** #1233
- ~~task-1219-refund-attempt-column-freeze~~ **done** #1231
- ~~task-973-s2c~~ **done** #1226; ~~task-973-s2b-followup-mutate-surfaces~~ **done** #1227; ~~task-973-s2b-followup-ops-mutate-surfaces~~ **done** #1229
- ~~#1191 gating (head e7534e2d, build 1171 green)~~ **done** — PR #1191 merged `4e8ed794` (2026-11-04); no gate needed.
- ~~#1188 drop redundant index~~ **done** #1252 (`f5280522` / `3fe5cfa2`); issue **CLOSED**; follow-up `task-1188-followup-down-invalid-test` (p3, todo)
- #1203 send-record retention — needs Legal retention period (see Parallel-ready)
- ~~#1204 deferred lows — leaf `task-1204-deferred-lows`~~ **done** #1258 (`135b0755`)
- #1258/#1259/#1260 review follow-ups — leaves `task-1259-mark-issued-guard` (p1), `task-1259-outbox-lease-hardening` (p2; Architect M1 blocking on #1259), `task-1259-hook-concurrency-token` (Data p3), `task-1258-acuse-email-followups` (p3), `task-1260-cbtefch-art-date` (p1, blocks PlatformInvoicing flag-on)
- #1168 Security P3 leaf (`task-1168-followup-lows`, p2)
- ~~#1165 follow-ups — leaf `task-1165-followup-lows`~~ **done** #1257 (`4e09d5cc`)
- #1045 verified-email claim — issue #1045 **CLOSED** (completed)
- ~~#930/#838 stale e2e tests~~ **merged** 2026-11-06 (`e15ce441`, `07d0cb52`)
- 974 reconcile worker must call `UnknownReconcileXmlGuard.RecordConsult` (API landed in #1211 / `20f64391`)

## Status update (2026-11-05 ~15:10 ART)

- Dev @ `0b7db21f` (includes #1218). #1217 merged as `4d1dff2c`.
- Issue states verified with `gh issue view`: #1206, #1207, #1208, #1210, #1220 **CLOSED**; #1219 **OPEN**. *(superseded: #1219 CLOSED via #1231 — see Flag-on section / later status updates)*
- All flags stay OFF. Flag-on deferred items: Legal C1–C4, #1219, ARCA NC, sandbox E2E.

## Status update (2026-11-05 ~18:15 ART)

- Dev @ `a1e65759` (includes #1222, #973 S2a POS deny redirect; #1221 merged as `099278db`).
- #973 S2a **DONE**: QA PASS @ `cff90ffb` / ADO 1243 (ci + e2e + css-bundle), Designer PASS @ `8f7c6ced`; Reviewer blocking fixed @ `973d3888`/`cff90ffb`.
- Issue states verified with `gh issue view`: #1210, #1220, #1206, #1207, #1208 **CLOSED**; #1219, #973, #745, #1184 **OPEN**. *(superseded for #1219: CLOSED via #1231)*
- All flags stay **OFF**. Flag-on items deferred (Legal C1–C4, #1219, ARCA NC, sandbox E2E, webhook reconcile, security leaf).
- **Next coding task: `task-973-s2b-nav-mutate-hide`** (see top); follow-on `task-973-s2c-bunit-access-ui`.

## Status update (2026-11-05 ~18:55 ART)

- Dev @ `5c81bc09` (includes #1224 #973 S2b catalog mutate-hide; #1223 board refresh-5 merged as `f161964a`).
- #973 S2b **DONE**: Reviewer PASS, QA PASS (Web suite 2614/2614; targeted 39/39 + 44/44; format green for touched files), Designer PASS (hide endorsed, follow-up leaf required), CI ADO 1248 green (`ci` 6m06s + `css-bundle` + `e2e` 6m09s).
- **Next coding task: `task-973-s2c-bunit-access-ui`** (above); parallel p0 `task-973-s2b-followup-mutate-surfaces`.
- Issue states: #973, #745, #1184, #1219 **OPEN**; #1210, #1220, #1206, #1207, #1208 **CLOSED** (verified earlier today). *(superseded for #1219: CLOSED via #1231)*
- All flags stay **OFF**; flag-on items remain deferred.
- **Tracker hazard:** `arggon update` on a leaf carrying `issue: 973` auto-closes the umbrella GitHub issue (#973) via `x-github.issue-roundtrip: true`; it happened on the S2b flip (reopened by hand, roundtrip comment deleted) and will happen again on the S2c flip. Filed `bug-arg-issue-roundtrip-closes-umbrella` (p2) — apply the reopen/delete workaround until fixed.

## Status update (2026-11-05 ~20:05 ART)

- Dev @ `8ba9a3ec` (includes #1226 S2c and #1227 S2b follow-up; #1223 refresh-5 and #1225 refresh-6 merged earlier as `f161964a` / `dd2b05a5`).
- #973 S2c **DONE**: Reviewer PASS, QA PASS (Web 2620/2620 at #1227 head; 2617 at S2c head), Designer PASS (after §9.3/§10 fix); ADO 1253 green.
- #973 S2b follow-up **DONE**: forms inert in read-only, settings/details/dashboard/inventory surfaces covered; Reviewer PASS, QA PASS (build 0 errors, 2620/2620, targeted 103/103, format green), Designer PASS (final at `7dd61bb3`).
- **Next coding task: `task-973-s2b-followup-ops-mutate-surfaces`** (above) — Customers/Orders/SalesHistory + `Invalidate` decision.
- Issue states: #973, #745, #1184, #1219 **OPEN**; #1210, #1220, #1206, #1207, #1208 **CLOSED**. *(superseded for #1219: CLOSED via #1231)*
- All flags stay **OFF**; flag-on items remain deferred.
- **Tracker hazard recurred and was reverted:** flipping `task-973-s2c` done auto-closed umbrella **#973** again (roundtrip comment “Resolved via tracker item …”), reopened + comment deleted. Workaround documented in `bug-arg-issue-roundtrip-closes-umbrella`; apply on the next #973 leaf flip.
- Design docs aligned: `design-973-slice-plan.md` (inert nav + hidden POS shortcut), `design-973-slice-2-access-enforcement.md` (§9.2 Invalidate-unwired note, §9.3 inert nav + PastDue, §10 rows).

## Status update (2026-11-05 ~21:15 ART)

- Dev @ `7cb8428a` (includes #1228 refresh-7 `88cbe053` and #1229 S2b op surfaces).
- #973 S2b op follow-up **DONE**: Customers/Orders/SalesHistory + attention-resolve gated, capability-aware partial-refund banner, 7 new/strengthened tests; Reviewer/QA/Designer PASS at `5a3665b1` after two Design-gate rounds; ADO 1263 green.
- **Next coding task: `task-1219-refund-attempt-column-freeze`** (#1219 P2 money-path hardening) — no external input needed; required before live-refund flag-on.
- #973 Slice 2 read-only UX class closed on `dev`; `task-973-access-invalidate-on-403` (p2) remains open.
- Issue states: #973, #745, #1184, #1219 **OPEN**; #1210, #1220, #1206, #1207, #1208 **CLOSED**. *(superseded for #1219: CLOSED via #1231)*
- All flags stay **OFF**; flag-on items deferred; deployment itself stays with Gonzalo/DevOps (see “D2 deployment readiness”).

## Status update (2026-11-05 ~21:55 ART)

- Dev @ `e26b0506` (includes #1230 refresh-8 `e37db929` and #1231 #1219 refund-attempt hardening).
- **#1219 DONE** (post-insert layer): column-scoped UPDATE + BEFORE UPDATE freeze trigger + check-script asserts + two PostgreSQL test suites; issue #1219 **CLOSED**; Reviewer/Security-Data/QA PASS at `8e1ef53b`; ADO 1266 green.
- **Security residual filed:** `task-1219-followup-charge-update-freeze` (p1) — `SubscriptionCharges` table-level UPDATE + attempts insert-time forgery means #1219 alone is not sufficient for live-refund flag-on; includes drift-gate hardening (fail-closed allowlist, trigger-exists assert, tamper-regression tests).
- **Next coding task: `task-745-constancia-decided-at-nullable`** (p0 #1184 flag-on blocker); then `task-745-acuse-retry-query-bound`, `task-1103`, `task-1104`, the p1 money follow-up, #974 leaves.
- Issue states: #1219 **CLOSED** now; #973, #745, #1184 **OPEN**; #1210/#1220/#1206/#1207/#1208 CLOSED.
- All flags stay **OFF**; deployment itself stays with Gonzalo/DevOps (see “D2 deployment readiness”).

## Status update (2026-11-05 ~22:35 ART)

- Dev @ `d4fff1ab` (includes #1232 refresh-9 `9a6fcd7e` and #1233 #745 constancia decision dates).
- **#745 constancia nullable DONE** (#1184 flag-on blocker 7): nullable `DecidedAt`/`EffectiveAt`, no placeholder for pending rows, **INSERT fill trigger fixed** (the P0 the Data gate caught), migration backfill for pending-refund rows, gate blocks NULL/default; issue #745 stays **OPEN** (roundtrip closed it on the flip; reopened + comment deleted — same `bug-arg-issue-roundtrip-closes-umbrella` hazard).
- Gates: Reviewer/Data-Security/QA PASS at `edd0f851` (round-1 QA empirically proved the pre-fix P0 at `4f23a1e4`; fixed in `edd0f851`). CI build 1270 was still queued on the saturated self-hosted pool; merged on gate PASS + local full verification.
- **Next coding task: `task-745-acuse-retry-query-bound`** (#1184 blocker 8); then the p1 money-path follow-up `task-1219-followup-charge-update-freeze`, `task-1103`, `task-1104`, #974 leaves.
- All flags stay **OFF**. Dev is deployable with flags off; the **prod deploy itself needs Gonzalo/DevOps** (master→Azure, `production` approval) and the external flag-on gates listed above.

## Status update (2026-11-06 ~11:50 ART)

- Dev @ `400c77a6` (includes #1235 #1184 blocker 8). PR #1234 (refresh-10) merged as `6d0de1c6`.
- **#1184 blocker 8 DONE**: `ListFailedForRetryAsync` inner `DISTINCT ON` bounded by the 24h retry window; concurrent range index `IX_EmailSendRecords_RetryWindow ("MessageType","CreatedAt" DESC,"Id" DESC)` with INVALID-leftover self-heal; EXPLAIN pinned in tests; Data gate independently measured 6.4 ms vs 221 ms unbounded on 200k rows. Gates: Reviewer PASS (2 rounds), Data PASS (3 rounds), QA PASS (22/22 targeted, 364/364 Billing). Issue #1184 stays **OPEN** (auto-closed by the tracker roundtrip on the leaf flip; reopened + comment deleted — `bug-arg-issue-roundtrip-closes-umbrella`).
- **Next coding task: `task-1219-followup-charge-update-freeze`** (p1, remaining money-path blocker).
- Note: #1232's post-merge `ci` job failed (13 s) on the saturated self-hosted pool; its content is docs/board-only (4 files) and `arggon validate` is green on the merged tree — no action, but the red check remains historical.
- All flags stay **OFF**; deployment itself stays with Gonzalo/DevOps (see “D2 deployment readiness”).

## Status update (2026-11-06 ~12:35 ART)

- Dev @ `e83a0265` (includes #1237; refresh-11 `39674dd9`).
- **Money-path flag-on blocker DONE** (`task-1219-followup-charge-update-freeze`, #1237): `SubscriptionCharges` column-scoped UPDATE + freeze trigger, refund attempts constrained at INSERT (parent match, strict amount, initial Pending state), fail-closed `check-app-role.sql` with bound trigger asserts, tamper + migration tests. Gates: Reviewer PASS, Security/Data PASS (High closed empirically; Down/Up grant round-trip probed), QA PASS (97/97 targeted, 364/364 Billing, 2891/2891 full, format green). CI `ci` pass 7m4s; `e2e` was still running at merge.
- **Flag-on checklist now carries the residual app-state authority** (app is refund-state authority: charge INSERT + attempt state UPDATE), the concurrent-sweep `42501` race follow-up, and drift-gate completeness Lows (strict tgtype, namespace-qualified matches, rebinding tamper test, Down-grant assertion) — all documented on the leaf, flags stay **OFF**.
- **Next coding task: `task-1103-preapproval-start-date-trial-end`** (p0, blocks `Billing:SubscriptionsEnabled` prod).
- Deployment itself (master → Azure, `production` approval) stays with Gonzalo/DevOps; external flag-on gates unchanged (Legal C1–C4/B3, ARCA NC, MP sandbox, ACS step-1, prod gates).

## Status update (2026-11-06 ~13:40 ART)

- Dev @ `c7041358` (includes #1239 and refresh-12 `b28b631b`).
- **#1103 Finance N1 DONE** (`task-1103-preapproval-start-date-trial-end`, #1239): the hosted MP preapproval start during an **active trial** is blocked with `409 trial_active` and a clear date-bearing message, **no MP call**, so no preapproval/authorization/charge can happen mid-trial; all other startable statuses start immediately (past/stale trial, Awaiting, PastDue, ReadOnly) and a cancelled-mid-trial resubscribe is no longer deferred to the former trial end. A first `start_date`-based iteration was reverted on the Finance review (MP only honours `auto_recurring.start_date` with `end_date`; past-trial `now` would be past by authorization). Gates: Reviewer PASS, Finance PASS on code (**not** a flag-on approval), QA PASS (Billing 367/367, full Api 2894/2894, exact CI format command green). CI build 1283 was still running at merge.
- **New flag-on gate task: `task-1103-followup-trial-start-gates`** (p1) — C4 early-charge detector + MP next-payment-date exposure; audited MP sandbox matrix (no preapproval/charge before trial end; authorize at trial end/+5d/+13d; no back-billing; ART boundaries); legacy Trial+preapproval data check; spec-146/Terms/Subscription-banner/design-973-slice-3/task-seller-mp-preapproval copy reconcile + Legal sign-off + UI mapping of `409 trial_active`; trial-end reminder/CTA conversion path; Finance sign-offs on the unbilled grace gap and resubscribe forfeiture. Docs reconciled in this refresh (design §5.2 rule 3, spec-146 GIVEN, task-seller-mp-preapproval).
- **Next coding task: `task-1104-hostile-returnurl-tests`** (p1).
- All flags stay **OFF**; deployment itself (master → Azure, `production` approval) and the external gates stay with Gonzalo/DevOps.

## Status update (2026-11-06 ~14:20 ART)

- Dev @ `376396da` (includes #1241; refresh-13 `248e968b`).
- **#1104 hostile returnUrl matrix DONE** (`task-1104-hostile-returnurl-tests`, #1241): test-only — 23 hostile inputs (protocol-relative/scheme tricks, userinfo/authority confusion, lookalike hosts, trailing dot, non-default ports, http-when-https-only, percent-encoding, whitespace, non-URLs) each assert `400 return_url_forbidden` + **zero MP calls**; 5 canonicalization cases prove the raw client string is never echoed (`BackUrl` = normalized allowlisted origin, default port dropped, fragment stripped); 3 omitted/empty cases. Existing validator already rejected every hostile input (no `src/` change). Gates: Reviewer PASS, QA PASS (StartPreapprovalTests 40/40, Billing 398/398, full Api 2925/2925, format green).
- **Next coding task: `task-1189-cn-attempts-purge-store-guard`** (p2, #974 follow-up: tenant-GUC store guard on the NC attempt-table purge; Data gate).
- All flags stay **OFF**; deployment itself (master → Azure, `production` approval) and the external gates stay with Gonzalo/DevOps. Flag-on gates unchanged (`task-1103-followup-trial-start-gates`, money-path app-state authority, ARCA/MP sandbox, ACS step-1, Legal).

## Status update (2026-11-06 ~15:45 ART)

- Dev @ `f45d505c` (includes #1243; refresh-14 `4f875e94`).
- **#1189 DONE** (`task-1189-cn-attempts-purge-store-guard`, #1243): both SECURITY DEFINER attempt purge functions now require the transaction-local `app.store_id` == `p_store_id` (missing/wrong/zero/non-UUID → `22023`), hardened #1170 bodies preserved, `Down` restores pre-guard bodies, no model change. Gates: Reviewer/Data/QA PASS after the requested ART-date determinism fix; **merged only after full CI green** (`ci` 7m7s, `e2e` 5m15s). Residuals documented: guard is mistake-proofing **not** tenant authz (EXECUTE stays withheld), CN deletion seeding, tx-locality harness nit, "RunAs" wording.
- **Open-PR review done** (no merges): #1199 held by design until #1181 rollout; #945 still relevant to app-db-role rollout but needs rebase/re-gate; #930/#843 likely superseded by current UI/Orders work; #838 still unmerged (pipeline has no `ARGGON_HEAVY`) and needs rebase + CI-owner review.
- **Next coding task: `task-1186-reconcile-sanitize-keep-previous`** (p2).
- All flags stay **OFF**; deployment itself (master → Azure, `production` approval) and the external gates stay with Gonzalo/DevOps. Note: CI flake/failure earlier on #1241 was a post-merge merge-ref artifact (PR merged before CI), not Docker — the desktop Docker restore is healthy.

## Status update (2026-11-06 ~18:10 ART) — pending-PR completion

- **Merged while completing the open-PR backlog:** #930 (`e15ce441`, QuantityStepper 200% fix), #838 (`07d0cb52`, heavy CI jobs routed by `ARGGON_HEAVY` capability; the PR build itself proved the routing), #843 (`67ade7b5`, Pedidos cosmetics: Estado column widened, mobile pills wrap, E2E overflow coverage, DESIGN.md glass-modal 0.94 + `@supports` fallback). All three merged only after full CI green (`ci`+`css-bundle`+`e2e`).
- **Leaves completed:** `bug-quantity-stepper-value-clipped-200-percent`, `bug-orders-pedidos-200-percent-text`, `task-ci-heavy-jobs-on-pc`.
- **Still blocked (not completable by rebase):** #1199 must not merge until the #1181 build is fully rolled out to prod; #945 (AppHost non-admin DB identity P-5) is rollout/identity-gated and needs Azure verification plus `task-app-db-role-853`.
- Dev after these merges: `67ade7b5`; next coding task unchanged (`task-1186-reconcile-sanitize-keep-previous`). All flags remain **off**.

## Status update (2026-11-06 ~18:30 ART) — task-1186 triage

- Ran `task-1186-reconcile-sanitize-keep-previous`: its **guard-side work is already on `dev`** (`UnknownReconcileXmlGuard.SanitizeOrKeepPrevious` keeps previous XML on malformed/DTD with `WsfeUnparseable`; `RecordConsult` for invoices and credit notes; `SanitizeOrRecordFailure` removed and asserted removed; `UnknownReconcileXmlGuardTests` covers valid/malformed/DTD/ProcessingInstruction for both entities).
- The remaining acceptance item (worker calls `RecordConsult` for every FECompConsultar response) has **no call site**: the WSFE Unknown-reconcile worker (`task-974-worker-unknown-reconcile`, p0) does not exist. Leaf set **blocked** with a dependency on that task.
- **Next coding task: `task-974-worker-unknown-reconcile`** (p0) — build the worker and wire the guard; then `task-1186` can close. All flags off; dev `32acde02`.

## Status update (2026-11-06 ~18:45 ART) — task-974-worker triage

- `task-974-worker-unknown-reconcile` (p0) is **blocked**, not codeable yet: the consult capability it must call is `task-974-rece-wsfe-adapter`, which is blocked on contador answers (CbteTipo 11/13, Imp* mapping, CbteFch window) and ARCA homologación credentials; the leaf's HARD item requires confirming the WSFE never-received error/result code **in homologación** ("do not guess"). Its XML-sanitization prerequisite (`UnknownReconcileXmlGuard`) is already on dev, and `task-1186` is blocked on this worker. Dependencies recorded on both leaves.
- **Next codeable p0: `task-974-worker-invoice-outbox`** (claim `SubscriptionInvoiceHook` Pending rows, manual/automated-with-fakes issuance, amount only from the claimed row, no double-issue). All flags off; dev `d90fbe4e`.

## Status update (2026-11-06 ~19:05 ART) — invoice outbox worker merged

- **#1248 (`task-974-worker-invoice-outbox`, p0) merged `48bd0d5e`** (head `ef24411b`): claim/lease Pending `SubscriptionInvoiceHook` rows (`FOR UPDATE SKIP LOCKED`, 300s lease on `UpdatedAt`), manual mode → `PendingManual` with no gateway, automated mode → issuer resolver + last-authorized + reserved `CbteNro` before ARCA + bounded gateway call; Authorized persists CAE+QR via DEFINER, Rejected releases number+attempt, Unknown keeps number and parks; amount only from claimed hook (Security P3); uniques + convergence prevent double-issue; no DB transaction held across ARCA; default-off. 25 tests; gates Reviewer PASS, Security PASS (FYI Lows), QA PASS after clearing 2 compiler warnings; CI build 1306 fully green (`ci` 7m16s, `e2e` 5m57s).
- **Follow-up `task-974-followup-outbox-hardening` (p1)** captures batch lease sizing, crash/shutdown windows + Failed→Issued, fiscal period/`CbteFch` ART snapshot, missing timeout/release-trigger tests, DEFINER `mark_authorized` store scoping, null-tenant fail-closed, adapter exception-log scrubbing and terminal fail-closed requeue.
- **Next coding task: `task-974-pdf-qr-persistence`** (p0); unknown-reconcile worker + #1186 remain externally blocked (contador/homologación). All flags off.

## Status update (2026-11-09 ~16:55 ART) — parallel mode

- Dev @ `b09d9388` (refresh-19 #1249; latest code merge #1248 `48bd0d5e`). No other PRs merged into `dev` since; open PRs: #1199 (held for prod), #945 (rollout/identity-gated).
- **Mode change:** work runs in **parallel** per Gonzalo (via Agent Lead); doc refreshed after each completed task. Assignments: Engineer → `task-974-pdf-qr-persistence` + `task-973-access-invalidate-on-403` + `task-974-monotributo-tripwire` (leaf set `in_progress`, Finance spec copied), then `task-974-followup-outbox-hardening`, `task-974-worker-issue-sla`; Data → `task-1188`.
- #1222 / `task-973-s2a-pos-redirect` was already recorded **done** (refresh-5); no change.
- Story checklist reconciled with leaf + issue states (#1207 and #1219 **CLOSED**; #1210 children: data-model/api-client done, worker blocked, security-review/arca-nc/sandbox-e2e deferred; `task-1186` blocked). Stale 2026-11-05 ~13:02 CI block removed.
- Issue states verified with `gh issue view`: #1207, #1210, #1219 **CLOSED**; #974, #973, #745, #1184, #1186, #1188, #1203, #1204 **OPEN**. *(superseded for #1188: CLOSED — see refresh-23)*
- All flags stay **OFF**; merges need Gonzalo's OK; flag-on items deferred.
- New leaves: `task-1165-followup-lows` (p2) and `task-1204-deferred-lows` (p3), both Engineer/todo and linked from the story. Best next parallel candidate: `task-1168-followup-lows`.

## Status update (2026-11-09 ~17:15 ART) — refresh-21

- Dev @ `22915e81` (includes #1250 refresh-20 head `e3eb6ae0`). This refresh is board-only.
- **`task-974-manual-record-cae-admin` revised in place** (same id): ARCA-verified PlatformAdmin "Verificar en ARCA" via `FECompConsultar` + `UnknownReconcileXmlGuard.RecordConsult`; **no hand-typed CAE**. **Blocked** on `task-974-rece-wsfe-adapter`. Security design **PASS** 2026-11-09 ~17:07 ART; implementation still Security-gated. Priority **p0** kept. Gates: Reviewer + Security + Data + QA (+ Designer UI).
- **`task-974-receptor-doc-required`:** deadline-critical **2026-12-01** (WSFEv1 rejects CAE without `CondicionIVAReceptorId` — Legal, verified Nov 9). Trial→paid is a 2-step flow (invoice/receptor data first, then payment — Gonzalo ~17:11 ART). Engineer's **next after** `task-973-access-invalidate-on-403`. **Designer SPEC done** (box `/workspace/arggonstores-ux/task974-receptor-doc/`; SPEC rev 3). Priority **p0**.
- **Issuer identity decided:** Gonzalo confirmed Nov 9, 2026 ~17:16 ART (via Agent Lead): Factura C under Gonzalo's personal CUIT as a monotributista, not a company CUIT (number not recorded).
- **`task-974-monotributo-tripwire`:** services ceiling = **K**; Gonzalo starts at **categoría A**; two tracks (recategorization on configurable current cap starting A + K regime-exit). H-as-default / H-vs-K open items **resolved**. Caps A..K from Finance/`docs/billing/monotributo-tripwire.md` (no invented intermediates).
- #1250 Reviewer nits folded: doc title → Nov 9 parallel mode (path unchanged); older dated status blocks that said #1219 **OPEN** marked *(superseded)*.
- Issue states verified with `gh issue view` this turn: #1207/#1210/#1219/#1220 **CLOSED**; #974/#973/#745/#1184/#1186/#1188/#1203/#1204 **OPEN**. *(superseded for #1188: CLOSED — see refresh-23)*
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-09 ~18:45 ART) — refresh-22

- Dev @ `2bd86b36` (includes #1251 refresh-21 head `a7054b3d` and #1252 merge `3fe5cfa2`).
- **`task-1188-drop-redundant-attempts-invoiceid-index` DONE** via #1252 (`f5280522` / `3fe5cfa2`). Issue #1188 was **OPEN** / ready to close here — *(superseded: #1188 CLOSED; see refresh-23)*. New leaf `task-1188-followup-down-invalid-test` (Data, p3) for the Down-path INVALID leftover index test.
- **Receptor SPEC rev 3** applied on the board: removed stale "needs small update" notes. Contador **Q1** (signed CondicionIVAReceptorId table) recorded as the save-blocker before 2026-12-01. In-repo summary: `docs/billing/receptor-doc-spec-summary.md` (box SPEC remains full source).
- Reviewer nits: monotributo §3 label example `H 2026-08` → `A 2026-08`; arca-factura-c-impl slice **2b** marked done via #1248 (`48bd0d5e`, verified with `gh`).
- Issue states verified: #1188 **OPEN**; #1207/#1210/#1219/#1220 **CLOSED**; #974/#973/#745/#1184/#1186/#1203/#1204 **OPEN**. *(superseded for #1188: CLOSED — see refresh-23)*
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-09 ~21:07 ART) — refresh-23

- Dev @ `f2baac77` (includes #1261 refresh-22 head `27abeeba` / merge `f2baac77`).
- **#1261 (refresh-22) merged** into `dev` at head `27abeeba`, merge commit `f2baac77`.
- **#1188 CLOSED** as completed (done via #1252, merge `3fe5cfa2`; verified with `gh issue view`). Leaf `task-1188-drop-redundant-attempts-invoiceid-index` flipped to reflect closed. Follow-up `task-1188-followup-down-invalid-test` (Data, p3, todo) already on the board from refresh-22 — not duplicated.
- **Umbrellas still OPEN** (verified with `gh`): #973, #745, #1184.
- Reviewer nit folded: `docs/billing/receptor-doc-spec-summary.md` Engineering dependencies — `receptorRequeueEnabled` is an **API copy switch** (SPEC §8), not a feature gate for the re-queue itself.
- Waiting-on-Gonzalo / assignment rows that still said #1261 awaiting merge OK or #1188 awaiting close OK are updated above.
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~03:00 ART) — refresh-24

- Dev @ `d00d14b6` (includes #1258 head `9dd733d2` / merge `135b0755`, #1267 `4791e04b`, #1257 `4e09d5cc`, #1255 `d00d14b6`; earlier #1262 refresh-23 `1e30523c`, #1253 `1e27bfcb`, #1265 `37dc7c1c`). This refresh is board-only.
- **Leaves set done** (merged): `task-1204-deferred-lows` (#1258), `task-1165-followup-lows` (#1257), `task-974-monotributo-tripwire` (#1255), `task-arggonstores-com-public-origin` (#1267). Gate ticks match posted verdicts plus Reviewer PASS reported to Lead (#1258 at `9dd733d2`, #1267 at `0fd924e7`, #1257 at `39c17394`, #1255 at `daf8a291`) and #1255 Legal PASS with conditions (provisional, reported to Lead) at `daf8a291`. #1255's merged head `daf8a291` finished green on ADO 1362 (`ci` 01:57 ART, `e2e` and overall 02:17 ART). `task-1204-deferred-lows` no longer shows premature ticks.
- **Doc/board fixes:** "in review (#N)" table added; `task-1259-outbox-lease-hardening` M1 duplicate sentence removed; DevOps gate recorded on the #1267 leaf; #1267 risk acceptance and #1270 / Legal #1256 decisions recorded above.
- **New leaves:** 22 (listed under "Engineer backlog" and "Flag-on blockers added in refresh-24").
- **Deduped:** #1258 lows (already on `task-1258-acuse-email-followups`); CSP `*.azurecontainerapps.io` drop (`task-csp-drop-azurecontainerapps-wildcard`, on #1268); #1268 api-domain leaf (on #1268); Architect H5/H6 (folded into #1254); Finance #1255 items 1–2 (fixed inside #1255).
- **Not edited on `dev`** (owned by open PRs, to avoid conflicts on approved heads): `task-974-pdf-qr-persistence` (#1256 — its leaf says the PDF archive is "fine to merge with the flag off"; Legal's accurate verdict is recorded above and on `task-1270-pdf-blob-adapter`), `task-1168-followup-lows` (#1254), `task-974-receptor-doc-required` (#1266).
- Issue states verified with `gh issue view`: #974, #973, #745, #1184, #1203, #1204, #1263, #1269, #1270 **OPEN**.
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~05:15 ART) — refresh-25

- Dev @ `01e7619c` (includes #1254 head `552f781f` / merge `30472e59` and #1274 refresh-24 head `5f80c0ba` / merge `01e7619c`). This refresh is board-only.
- **`task-1168-followup-lows` done** (#1254). Gates: Security PASS, Architect PASS and QA PASS (ADO 1370) posted at `552f781f`; Reviewer PASS reported to Lead at `552f781f` (not posted on GitHub). Carried forward: Architect H1 + Reviewer re-read catch → `task-1257-sum-refunds-fail-closed`; Security P3s → `task-1254-security-p3s`.
- **`task-1165-followup-lows`:** refund pre-steps through `TryMapTransport` and the caller-cancel OCE rethrow (inner kept) marked fixed by #1254, after checking the merge diff.
- **`task-1255-tripwire-flag-on-conditions`:** source line clarified (Legal review posted at `c4e32870`; re-gates at `9b780657` and `daf8a291` reported to Lead only).
- In-review heads re-verified with `gh pr view`: #1256 `78a5e305`, #1259 `79f56809`, #1260 `7a6be2ae`, #1266 `cb936325` (approved; dev merge-in in progress), #1268 `e7e92428`.
- **Held for later (not done here):** #1256 items (`task-974-pdf-qr-persistence` correction, #1270 H4 tick) and #1266 items (`task-974-receptor-doc-required`, the `55000` Down hint, the rev-4 date nit). No file owned by #1266 was edited.
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~05:45 ART) — refresh-26

- Dev @ `498754ab` (includes #1275 refresh-25 head `c1b355af` / merge `1383dd5e` and #1266 head `233ff529` / merge `498754ab`). This refresh is board-only.
- **`task-974-receptor-doc-required` done** (#1266). Gates: Reviewer PASS reported to Lead at `233ff529`. Posted at `cb936325` (same code): Data, Legal PASS with conditions, Architect (+ Data), Security, QA (ADO 1374). Designer PASS posted at `11229e05`; the UI is unchanged through `cb936325` apart from dev's #1267 files. Q1 and 2026-12-01 readiness moved to `task-1266-condition-seed-or-feparam`.
- **#1266 follow-up leaves stay todo**, with a Context line noting #1266 is on `dev`: `task-1266-condition-seed-or-feparam`, `-nc-c-condicion-iva`, `-record-cae-admin-condicion-id`, `task-1269-startpreapproval-receptor-check`, `-needsreceptor-out-of-window-ops`, `-fecompconsultar-last-authorized`, `-apiclient-401-retry-store-bind`, `-followup-lows`. The PR body's follow-up list matches the board, so no new leaves.
- **`55000` Down hint verified** on `dev`: it leads with the app-only rollback and the PITR + ARCA re-sync wording. Ticked on `task-1266-followup-lows`.
- **Rode on #1266 and verified on `dev`:** `task-1255-tripwire-followups` — rollback runbook six-step order with `DISABLE TRIGGER`, and the issuer lookup selecting only `Id`, both ticked. Still open: Reviewer L1/L2, Data note 2, Finance minors, doc nits, and the rev-4 date nit, which now points at `docs/billing/receptor-doc-spec-summary.md` line 3 on `dev` (Engineer fixes the file). `task-1260-cbtefch-art-date` — processor `CbteFch` is now ART via `PlatformCbteFchWindow.ResolveIssueDate` (ticked). The leaf stays todo for the 21:00-ART boundary tests and #1260's switch.
- **New release-blocker leaf:** `task-release-merchant-agreement-draft-gate` (p1, legal + ship-blocker). It sits in the release/flag-on blockers and in the Engineer queue right after `task-1257-sum-refunds-fail-closed`.
- **New release-blocker leaves (Architect / Plan A):** `task-1036-storeid-fill-trigger` (p1), `task-1036-storeid-fill-trigger-drop` (p2), and `task-release-migrate-only-pipeline` (p1, DevOps). Release plan: `/workspace/release-plan-master-dev/RELEASE-PLAN.md`.
- **#1268 merged** (`e7e92428` / `7f3f0d3e`); leaf done. **Release workstream** on the board as `story-release-master-dev`; Gonzalo's §18 defaults are recorded under Decisions; the lawyer question is under Waiting on Gonzalo.
- **Held until #1256 merges:** `task-974-pdf-qr-persistence` correction and the #1270 H4 tick.
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~08:20 ART) — refresh-26 (continued)

- Dev @ `0a540167` (includes earlier refresh-26 merges #1275 `1383dd5e`, #1266 `498754ab`, #1268 `7f3f0d3e`, then #1279 head `e0dd19e6` / merge `dc46e952` and #1259 head `4d1c5bb8` / merge `0a540167`). This refresh is board-only. This commit also merges that `dev` into the board branch.
- **`task-974-followup-outbox-hardening` done** (#1259). Posted at `4d1c5bb8`: Architect + Data re-gate PASS (review 5840599333), Data PASS (review 5840614424), Security PASS (comment 6765352531), QA PASS (comment 6765493694, ADO 1398). **Unverified:** Reviewer (verdict to be confirmed by Lead; not posted on GitHub). Residuals stay on the #1259 follow-up leaves. `task-1259-outbox-lease-hardening` H3 is resolved (`RequeueFailedAsync` removed in #1259; hatch is `task-1259-failed-hook-ops-hatch` / #1283). Reviewer L1 on `task-1255-tripwire-followups` is ticked (done via #1259, runbook on `dev` @ `0a540167`).
- **`task-release-check-app-role-pr` and `task-check-app-role-admin-only-1279` done** (#1279). Posted at `e0dd19e6`: Security PASS (comment 6763886624), QA PASS (comment 6765082642, ADO 1395). **Unverified:** Data (no verdict posted on GitHub), Reviewer (verdict to be confirmed by Lead).
- **Migration count** is now unconditional: **56** on `dev` @ `d04733e9` (master..dev migration-file delta, ending `20261110013000`). #1278 and #1286 added no migrations.
- In-review heads re-verified with `gh pr view`: #1256 `78a5e305`, #1260 `a635d47c`, #1276 `f455d1bf` (Architect re-gate PASS), #1278 `e9c922f5`, #1280 `9e14fae9`.
- **New leaf:** `task-1255-nc-same-window-netting` (p2, #1285, Engineer; Finance + Legal for the spec; Reviewer, Finance, Legal, QA). Queued after #1276 and #1260. Cross-linked with `task-1255-contador-nc-window-questions`.
- **New leaf:** `task-1286-d3-definer-owner-retirement` (p1, #1287, Data; Reviewer, Security, Data, QA). **Post-release / Blocks PR-B only;** separate later D3 release; the current promotion ships with the R-D2 exception and does not depend on this leaf.
- **New leaf:** `task-1286-check-app-role-hardening` (p2, #1288, Data; Reviewer, Data, QA). Reviewer findings on open #1286 (L1 signature matching, N1 doc link, N2 test try, strict api EXECUTE / P07). **Not a release blocker.**
- **Removed leaf:** `task-export-mark-purge-flag-gate` is not on this board PR. The Engineer adds it in #1293. Referred to in text only: Engineer's export purge-flag gate leaf (added in #1293, https://github.com/Arggon/ArggonStores/pull/1293); release blocker, ships before or with M57 (#1291, Data's leaf in #1292).
- The #1291 / M57 leaf is added by Data in #1292, not on this board PR.
- **New leaf:** `task-1260-sla-alert-iac` (DevOps, p2; DevOps, Reviewer, QA). Alert IaC for `PlatformInvoiceSlaBreach` / `PlatformInvoiceOutsideCbteFchWindow` plus a heartbeat that survives `MinReplicas=0`. Default-off and unapplied; **blocks** `Billing:PlatformInvoicingEnabled` flag-on. Sequenced after the clone rehearsal and the #1278/#1280 fixes. Source: #1260 DevOps comment 6766503704.
- **Held until #1256 merges:** `task-974-pdf-qr-persistence` correction and the #1270 H4 tick.
- All flags stay **OFF**; merges need Gonzalo's OK.


## Status update (2026-11-10 ~10:46 ART) — refresh-26 (continued)

- Merged `origin/dev` @ `d04733e9` into this board branch (no conflict markers). `dev` now includes #1286 head `4eb33704` / merge `e67e1657` (2026-11-10 10:31 ART) and #1278 head `f8fa4ed4` / merge `d04733e9` (2026-11-10 10:46 ART). This refresh is board-only. #1278 and #1286 added no migrations; count stays **56** on `dev` @ `d04733e9`.
- **`task-release-migrate-only-pipeline` done** (#1278). Posted at `f8fa4ed4`: Reviewer PASS (review 5842235741), Security PASS (comment 6767232160), Architect PASS (review 5841732900), QA PASS (comment 6768219507, ADO 1421). The G5 `wave:` list is still owed at the release commit. Gonzalo's merge OK is unverified at the merged head (Lead to confirm). The #1278 leaf lives under `story-qa-bug-hunt` (same id); the earlier placeholder under `story-release-master-dev` was removed as a duplicate id.
- **`task-check-app-role-definer-owner-rd2` done** (#1286, the R-D2 exception leaf Data added on that PR). Posted at `4eb33704`: Reviewer PASS (review 5842236367), Security PASS (comment 6766404481), QA PASS (comment 6767179008, ADO 1408). No Data gate (Data is the author). `task-1286-d3-definer-owner-retirement` and `task-1286-check-app-role-hardening` stay todo.
- **Removed** `task-export-mark-purge-flag-gate` from this board PR (file, story list, Added line, and every link). The Engineer adds that leaf in #1293. The promote leaf and the release/purge lists now refer to it as text only: Engineer's export purge-flag gate leaf (added in #1293, https://github.com/Arggon/ArggonStores/pull/1293); release blocker, ships before or with M57 (#1291, Data's leaf in #1292).
- **#1260 Data INFO #3 deferred, accepted as is:** a missed lease renew only delays the retry until the lease expires. Recorded here and on `task-1260-sweep-lows-followup` (the #1260-owned leaf `task-974-worker-issue-sla` was not edited, to avoid a conflict on the open PR). #1260 head is `2685f91d`.
- **New leaf:** `task-1260-sweep-lows-followup` (Engineer, p2; Reviewer, QA, Data). L1 Error log when a park is missed; L2 an SLA-failure test; L3 prune the dedupe set; H2 a lease check on MarkIssued/MarkFailed; a breach event for the no-live-invoice case.
- **`task-1257-sum-refunds-fail-closed`** (PR #1276, head `c175a6ba`): added section "Before the auto-refund flag goes on (not a #1276 merge gate)" with Legal conditions 1–6, Finance's N3-superseded remainder top-up ruling, and the Reviewer's must-land-before-flag items. Legal and Finance are on the flag-on gates. This file is also in #1276, so a merge conflict is possible.
- **`task-1003-operational-purge`:** acceptance and runbook item from Data on #1293 (comment 6768674184): the export marker is not retroactive, so exports made between #1291 step 3 and PR-B must be redone after PR-B before a store can become purge-eligible.
- In-review heads: #1256 `78a5e305`, #1260 `2685f91d`, #1276 `c175a6ba`, #1280 `9e14fae9`. #1278 dropped (merged).
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~11:39 ART) — refresh-26 (continued)

- **`task-1003-operational-purge`:** Security P3 from #1293 ([comment 6768961214](https://github.com/Arggon/ArggonStores/pull/1293#issuecomment-6768961214)) added as an acceptance and runbook item. Any ops or manual path that writes the export marker decides when a store becomes purgeable, so it needs its own Security gate and must never be a raw SQL runbook step; it can only go through an audited, role-gated app path. Security is now on this leaf's gates. The earlier non-retroactive marker item was already present.
- **New leaf:** `task-pipeline-secrets-off-cmdline` (DevOps, p2; no issue; Security, DevOps, Reviewer). Pre-existing Security finding, not part of #1280 ([comment 6769265732](https://github.com/Arggon/ArggonStores/pull/1280#issuecomment-6769265732)): `ADMIN_PASSWORD` and the SWA deploy token are passed as command-line arguments in the pipeline scripts and show in the process list. Pass them through environment variables, stdin, or a 0600 file; grep every pipeline script and YAML for other secrets in argv; add a CI check that fails if a known secret name appears on a command line; confirm values are never echoed in logs.
- **`task-release-apphost-zero-percent-revision`:** restamped. In review (#1280) at `05347a77` — Security CHANGES (S7) (comment 6771061806). ADO 1441 green. Architect PASS (review 5844163517), Reviewer PASS (review 5844193938). Earlier at `ab6da424`: Architect PASS (review 5842928348), Reviewer PASS (review 5842938936).
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~12:27 ART) — refresh-26 (continued)

- Reviewer CHANGES at `19c70bb9` ([review 5844385609](https://github.com/Arggon/ArggonStores/pull/1277#pullrequestreview-5844385609)) addressed in this commit (board-only).
- **M1 `task-release-apphost-zero-percent-revision`:** restamped to in review (#1280) at `05347a77` — Security CHANGES (S7) (comment 6771061806). ADO 1441 green. Architect PASS (review 5844163517), Reviewer PASS (review 5844193938). Earlier at `ab6da424`: Architect PASS (review 5842928348), Reviewer PASS (review 5842938936). S7 (P2) is flagged on `task-release-promote-dev-to-master` as an open Security item that must be resolved before Day C: the cutover runs `api-cutover.sh` and the SWA deploy token from a workstation instead of the pipeline.
- **M2 `task-1257-sum-refunds-fail-closed`:** in-review line restamped to `c175a6ba` with all six gates ticked: Architect PASS (review 5842197632), Reviewer PASS (review 5842235206), Security PASS (comment 6768027157), Finance PASS with nits (comment 6767927193) and ruling (comment 6767981990), Legal PASS with conditions (comment 6768134679), QA PASS (comment 6769270074).
- **M3 `task-1286-check-app-role-hardening`:** the strict api EXECUTE / P07 AC now points at open #1290 (`42bb5908`), whose leaf `task-check-app-role-definer-execute-strict` exists only on that PR (not on `dev` or this board PR). #1286 merge SHA recorded: `e67e1657` (head `4eb33704`).
- **L1:** #1277 conflicts with #1293 in `story-operational-purge.md` and with #1276 in `task-1257-sum-refunds-fail-closed.md`. Whichever merges second merges `dev` and resolves the conflict.
- **L2 `task-1276-mp-null-body-unknown`:** #1284 is not a #1276 merge gate; it must close before the refund flags go on.
- **L3 `task-release-promote-dev-to-master`:** TODO once #1293 and #1292 merge, add the export-gate and M57 leaf ids to `depends_on` (not added now; they are not on `dev` and `arggon validate` would fail).
- **L4:** #1278 and #1286 added to the PRs list (heads `f8fa4ed4` / `4eb33704`, merge SHAs `d04733e9` / `e67e1657`).
- **Nits:** H2 MarkIssued/MarkFailed lease check is kept only on `task-1259-outbox-lease-hardening`, with a cross-reference from `task-1260-sweep-lows-followup`. The no-live-invoice breach item is attributed to DevOps (#1260 comment 6766503704 item 5). The ~05:45 ART refresh-26 status section is moved to sit after refresh-25 and before the later refresh-26 continued sections.
- All flags stay **OFF**; merges need Gonzalo's OK.

## Status update (2026-11-10 ~13:25 ART) — refresh-27

- Dev @ `89eb04b9` (merged #1293 `7ea53454`, #1260 `90957f98`, #1280 `89eb04b9`). This refresh is board-only. This commit also records the `origin/dev` merge into the board branch (conflict in `story-operational-purge.md` resolved by keeping both sides).
- **`task-export-mark-purge-flag-gate` done** (#1293). Head `104176e1`, merge `7ea53454` (2026-11-10 13:14 ART). Posted at `104176e1`: Reviewer PASS (review 5842785250, conditional on ADO 1435), Security PASS carries (comment 6768961214), QA PASS (comment 6770213862, ADO 1435). **Unverified:** Data (M2 confirmed in comment 6768674184; no PASS at the merged head; Lead to confirm). The leaf id is now in `task-release-promote-dev-to-master` `depends_on`.
- **`task-974-worker-issue-sla` done** (#1260). Head `2685f91d`, merge `90957f98` (2026-11-10 13:14 ART). Posted at `2685f91d`: Architect + Data re-gate PASS (review 5842182681), Data PASS (review 5842229237), Reviewer PASS (review 5842234600, ADO 1415), DevOps PASS (comment 6767955430), Security PASS (comment 6768025411), QA PASS (comment 6769451510, ADO 1415). Legal (FYI) has no verdict.
- **`task-release-apphost-zero-percent-revision` done** (#1280), along with `task-api-zero-percent-revision-rollout`. Head it actually merged at: `1174873846b33569149b18cb1f1321206a78239d` (merge `89eb04b9`, 2026-11-10 13:15 ART) — not `05347a77`. Posted at `11748738`: Architect PASS (review 5844705896), Reviewer PASS (review 5844727548), Security PASS (comment 6771863137; **S7 resolved** — pipeline `apiRevisionRollout=cutover`, `api-cutover.sh` deleted), QA PASS (comment 6771929109, ADO 1444). **Unverified:** DevOps (S7/S8/S9 fixed comments 6771387100 / 6771388564 / 6771389727; no formal PASS; Lead to confirm). The promotion leaf records S7 as resolved in #1280 (Security's verdict at the merged head confirms it). **Open on the promotion leaf:** the dev ACA rehearsal is planned, not run, and needs Gonzalo's OK (comment 6771394311; `docs/runbooks/api-revision-rollout-dev-rehearsal.md`).
- **#1276 and #1292 are not merged.** Both are in re-gate at their current heads (`c175a6ba` and `d7ff4268`). No new PASS claims beyond what was already verified at those heads. The M57 leaf id (`task-revoke-definer-execute-1291-m57`) stays a TODO on the promotion `depends_on` until #1292 merges.
- **#1290 (`42bb5908`) and #1294 (`a00f6a76`) are fully gated** (leaves only on those PRs). Posted at those heads: Reviewer (reviews 5842875639 / 5842952648, each conditional on ADO, confirmed green by QA), Security (comments 6769135155 / 6769136886), QA (comments 6770402880 / 6770544951; ADO 1434 and 1439 SUCCESS). Data is the author, not an independent gate. **Order:** M57 on prod, then #1290, then #1294.
- **#1259 Reviewer gate** verified at `4d1c5bb8` ([comment 6771784710](https://github.com/Arggon/ArggonStores/pull/1259#issuecomment-6771784710)).
- **#1279 Reviewer gate** verified at `e0dd19e6` with ADO 1395 ([comment 6771785699](https://github.com/Arggon/ArggonStores/pull/1279#issuecomment-6771785699)). Data's gate on #1279 is the author's, not an independent gate.
- **L1:** the #1293 conflict in `story-operational-purge.md` is resolved; #1276 may still conflict in `task-1257-sum-refunds-fail-closed.md`.

## Status update (2026-11-10 ~14:36 ART) — refresh-27 continued

- Dev @ `02a90084` (merged #1292 `a07867e7`, #1295 `41eebf3f`, #1276 `02a90084`, on top of #1293 / #1260 / #1280). This refresh is board-only. This commit also records the `origin/dev` merge into the board branch (conflict in `task-1257-sum-refunds-fail-closed.md` resolved by taking #1276's leaf, which that PR owns, then restamping it done and keeping the #1277 flag-on section).
- **`task-revoke-definer-execute-1291-m57` done** (#1292). Head `9fe89f2c`, merge `a07867e7` (2026-11-10 14:31 ART). The leaf id is now in `task-release-promote-dev-to-master` `depends_on`. **M57 must still run on prod**; merged on `dev` is not deployed. Posted at `9fe89f2c`: Reviewer PASS (review 5845409398, conditional on ADO 1450, which QA confirmed green), Security PASS carries (comment 6772748578), QA PASS (comment 6773909167, ADO 1450). **Unverified:** Architect (PASS at `d7ff4268`, review 5842051537, not at the merged head; Lead to confirm). Data is the author, not an independent gate.
- **`task-api-zero-percent-revision-rollout` follow-ups done** (#1295). Head `ee582815`, merge `41eebf3f` (2026-11-10 14:32 ART). Posted at `ee582815`: Architect PASS (review 5846220485), Reviewer PASS (review 5846233383, ADO 1449), Security PASS (comment 6774166106). **Unverified:** QA (no verdict at the merged head; Lead to confirm). #1280 itself stays recorded as merged at `11748738` / `89eb04b9`.
- **`task-1257-sum-refunds-fail-closed` done** (#1276). Head `e7dc7abb`, merge `02a90084` (2026-11-10 14:32 ART). Posted at `e7dc7abb`: Reviewer PASS (review 5846227147), Architect PASS (review 5846250958), Security PASS carries (comment 6774127453), QA PASS (comment 6774205912, ADO 1451), Finance PASS with nits (comment 6774183689). Legal is a flag-on gate, not a merge gate (PASS with conditions at `c175a6ba`, comment 6768134679; no verdict at the merged head). **Flag-on conditions stay open** on the leaf: Legal 1–6, Finance N3 (remainder top-up Warning + `topped_up` meter), the Reviewer's must-land items, and #1284. Refund flags stay **off**.
- **#1290 (`42bb5908`) and #1294 (`a00f6a76`) stay fully gated but OPEN**, waiting for M57 on prod. Posted at those heads: Reviewer (reviews 5842875639 / 5842952648, each conditional on ADO, confirmed green by QA), Security (comments 6769135155 / 6769136886), QA (comments 6770402880 / 6770544951; ADO 1434 and 1439 SUCCESS). Data is the author, not an independent gate. **Order:** M57 on prod, then #1290, then #1294.
- **#1293, #1260 and #1280** stay recorded as merged (unchanged from the previous refresh-27 pass at `659bb197`).
- **Merge-order:** the #1276 conflict in `task-1257-sum-refunds-fail-closed.md` is resolved. The #1293 conflict was already resolved in the previous pass.
- **Migration count:** **57** on `dev` @ `02a90084` (M01–M57, tip `20261110140000_RevokeNonAppDefinerExecute1291`). Regenerate the manifest and G5 lists.

## Status update (2026-11-11 ~11:05 ART) — refresh-28, release-day prep

- **Heads:** `dev` @ `9b41d2e75` (includes #1312 dayA-post mechanics; #1313 not yet merged), `master` @ `98347908`, prod untouched: last Azure deploy ADO **803** (2026-10-29), prod Postgres migration head `20261023113542`, API auto-migrate is **false** in prod (`appsettings.json` `Database:AutoMigrate=false`; AppHost `db-automigrate` parameter), so the staged migrate-only waves are the only path. All flags stay **OFF**; nothing was deployed today.
- **Merged since refresh-27 (Nov 10 22:00 – Nov 11 12:40 UTC / 19:00 Nov 10 – 09:40 ART):** #1297 `a52c77f5` (docs #1291 M57 stale text/Day C pin), #1298 `fe8e7e59` (deploy drop-entry hardening), #1299 `d5cdf2ef` (default-off MerchantAgreement gate), #1300 `c2f9779a` (DbScripts TenantContext), #1301 `15e32ba1` (#1036 StoreId fill trigger), #1303 `07c7baf7` (Day C admin login-only), #1304 `7e327ad0` (releasePrechecksOnly G7 path), #1305 `63a181c2` (single `MerchantAgreement:Published` gate + redesign), #1307 `08b19fdc` (DbScripts lows), #1308 `7b10f824` (admin login hardening), #1312 `9b41d2e75` (dayA-post phase + `lockBehavior: sequential`). All carried their role gates on the PRs; **#1301 and #1303/#1308 close the last two release-blocker PRs** (`task-1036-storeid-fill-trigger`, `task-release-admin-provision-no-signup`), pending board flips with the gate evidence.
- **Release PR [#1310](https://github.com/Arggon/ArggonStores/pull/1310) (`release/2026-11-12`):** head `63a181c2` → `master`, 1458 files, **58** new migrations (M01 `20261023184432_AddCatalogOwnership` … M57 `20261110140000_RevokeNonAppDefinerExecute1291`, plus #1036 `20261103180000_AddPaymentTransactionStoreIdFillTrigger1036`), expected tree `0cbbaadb0891cc1c655e740a7056dcb9732b88e3` (verified: master is an ancestor; head tree matches). ADO **1526** green (`ci` + `e2e` + `css-bundle`). **Not mergeable as pinned:** it predates #1312 and #1313, and the release commit must carry the release-day check phases (`dayA-post`, `dayB-post`, `dayC-w3t-verify`, `dayB-validate`, G-1). **Re-pin is required** to the final `dev` head once #1313 merges; the expected tree, manifest and pending lists must be regenerated on the release branch before the discipline gates are finalized.
- **PR [#1313](https://github.com/Arggon/ArggonStores/pull/1313) (`feat/release-dayB-post-phase`, base `dev`):** head `f32cd4f1`, not merged. Architect re-gate = **CONDITIONAL PASS** with must-fix **M3** (dayB-validate runbook ordering) and conditions (**rd8** hard gate missing, G-1 must be on the release commit, kit manifest refresh, Security acks, green ADO). Data PASS at `f32cd4f1`; Security gated **CHANGES** at `5db727de` and has not re-gated the current head. An Engineer is implementing M3 + the rd8 delta now and will push; then Security/Architect/Data re-gate. **#1312 and #1313 must both be on the release commit**: `docs/runbooks/migrate-before-deploy.md` :343–347 says the release-check path reaches `master` with the Day A promotion; condition 2 of the Architect gate is explicit that dayA-post needs the G-1 guard (present only with #1312+#1313).
- **Post-promotion (do not move the pin for them):** #1306 (deploy-rehearsal wrapper hardening + `merge-pr.sh` check ids) and #1311 (#1305 review lows, `CreateStore` timeout path) are Reviewer/Architect PASS on their heads and merge **after** the promotion per the Architect; #1302 (draft Terms/DPA titular-CUIT, no publish) stays draft; #1256 (PDF/QR) is flag-on and **not** release-blocking; #1199 / #1290 / #1294 / #945 stay open until **M57 has run on prod** (order: M57 on prod → #1290 → #1294; #1199 after the #1181 rollout). Nothing new merges into `dev` that could move the release pin without the promotion decision.
- **Prod-readiness gates opened today (independent, on this board's authority):** Legal, Security, Architect, Design(er), Infra/DevOps, QA and Reviewer gates are being run against the release contents (Legal/Security/Architect/Design/Infra explicitly requested by Gonzalo/Agent Lead); each posts its verdict on #1310 (and re-gates #1313 as needed) and the Lead records it here. **No gate may pass an open release-blocking condition:** flag-on conditions (Legal C1–C4, #1266, #1270, Factura C PDF/QR, ARCA NC, MP sandbox, #1203 retention, trial-start gates, money-path residuals) stay deferred with flags off.
- **Schedule, open precedence:** the promotion leaf says "D-1 dry run, then three consecutive weekday mornings 07:30–09:00 ART", while `docs/runbooks/migrate-before-deploy.md` :345 says "Day A, Day B and Day C are planned as one day". The runbook is the newer gated artefact (#1312/#1313) and the PR title targets **2026-11-12**; the Infra gate must state which governs and the exact window/hard-stop run sheet before Day A. Today's 07:30–09:00 window has passed with nothing executed, so Day A cannot start before **Thu 2026-11-12 07:30 ART** unless Gonzalo explicitly re-windows it (G-5 policy exception). **D-1 still owed:** `migrationDryRun` on the release commit, apex DNS / MP redirect / variable-group steps 2–4, B-0 PITR-clone decision (G-10, not run), and the Day A queue/approval order.
- **Evidence to carry to the release commit:** regenerate manifest + G5 wave lists + `release/expected-pending*` (W1/W2/W3/W3T/W4 boundaries; fill trigger between `20261103140000` and `20261103183115`), re-pin the kit sha256 set (FINAL-KIT-SET-20261110-2135 plus w3t-verify `76e2075b`, `.exact` `fefa7021`, `.shapes` `61b8a3bc`, `dayc-scan.sh` `25b01237`), and record the release commit in the bundle/kit/Security ack (Architect #1313 conditions).
- **Gate progress (2026-11-11, as posted):** **Legal PASS with conditions** at `63a181c2` ([comment 6796829163](https://github.com/Arggon/ArggonStores/pull/1310#issuecomment-6796829163)); the conditions (gate + `Published`/legacy key read-back, `agreement-versions` 200/`selfSignupOpen:false`, zero acceptance rows read as `arggon_app`, confirming refusals, login-only admin, full Legal flag set false) are Day A/B/C execution read-backs, not merge blockers; `/terms`+`/dpa` dual noindex and the "3 meses gratis" marketing copy are recorded non-blocking follow-ups. **Architect CHANGES** at `63a181c2` ([comment 6796837080](https://github.com/Arggon/ArggonStores/pull/1310#issuecomment-6796837080)): B1 = re-pin to the final dev head carrying #1312+#1313 (no dayA-post/dayB-post/dayC phases at the pin); C1 runbook "Day A/B/C planned as one day" contradicts the accepted three-morning §7/G-5 schedule (promotion leaf governs; handed to the #1313 engineer for the runbook fix), C2 57→**58** migrations, C3 expected-pending source, C4 revision-mode doc, C5 freeze procedural. **Design PASS** at `63a181c2` ([comment 6796900130](https://github.com/Arggon/ArggonStores/pull/1310#issuecomment-6796900130)); app code carries to the re-pin; release-note content follows its list; `TaskCanceledException` path is **only in open #1311** so it must not be described as shipped. **QA interim:** tree `0cbbaadb` and 58 migrations match, master ancestor, ADO 1526 / 1525 / 1539 green, no junk/secrets in the diff; final gate at the re-pinned head; manifest attached to #1310 before the merge. Security and Infra gates in flight.
- **Release docs (this refresh's companion commit):** `docs/en/release-notes/2026-11-12.md` + `docs/es-AR/notas-de-version/2026-11-12.md` (staged Nov 12–16 rollout; self-signup closed; Terms/DPA drafts explicitly non-binding; no "verified" claims), a canned case-insensitive **Legal flag read-back** in `docs/runbooks/public-origin.md` §"Legal-conditioned feature flags read-back", the 58-migration/wave correction in the release story + promotion leaf, and the production-deploy policy's revision-mode note (Multiple for a 0%/`rel` release).
- **Board (2026-11-11):** `task-release-merchant-agreement-draft-gate` **done** (#1299 `d5cdf2ef` + #1305 `63a181c2`; Legal/Architect/Security/QA/Design verdicts recorded on the leaf; post-promotion lows on #1311). `task-release-admin-provision-no-signup` **done** (#1303 `07c7baf7` + #1308 `7b10f824`; Reviewer/Security/Legal-condition-3/QA; Day B/C read-backs in `public-origin.md:518-601`). `task-1036-storeid-fill-trigger` gates ticked (#1301 head `92f9c1bb` / merge `15e32ba1`: Architect, Security, Reviewer and QA PASS), **one box open** (release plan / expected-pending lists) until the re-pinned manifest + G5 land. `task-release-promote-dev-to-master` stays **todo** until the promotion and Day A/B/C acceptance are complete.
