# ArggonStores D2: remaining work (Nov 5, 2026)

Work resumes **one task at a time**. All four R3 code blockers are merged (#1210 core via #1218, flags off) and the #973 Slice 2 follow-ups S2a (#1222), S2b (#1224), S2c (#1226) + the S2b settings/details/dashboard follow-up (#1227) are on `dev`; the R3 Legal re-check and the QA 976c re-run stay **held** on the deferred flag-on items below. **Next coding task: `task-973-s2b-followup-ops-mutate-surfaces`** (see below). Nothing else starts until Agent Lead assigns it. Nothing gets merged without Gonzalo's OK.

## Next coding task (Agent Lead, 2026-11-05)

- **`task-973-s2b-followup-ops-mutate-surfaces`** (Engineer, p0; Designer reviews) — remaining ops write affordances in read-only states: Customers create/edit/delete + modal save/delete, Orders status actions (“Marcar como Pagado” / “Completar” / “Cancelar”), SalesHistory “Anular” (`PosSale`); plus the decision on wiring `IStoreAccessState.Invalidate` on 403. **todo, unblocked, flags stay off** — claim before starting.
- Follow-on / parallel: none open — `task-973-s2b-followup-mutate-surfaces` (#1227) is done; S2a/S2b/S2c are done.
- **Not next:** flag-on items below are **DEFERRED**; #974's remaining slices are gated on contador/homologación credentials; #1005b needs the ACS step-1 deploy (Gonzalo); #973/PD4 needs #1005.

## #973 Slice 2 follow-ups (post-#1224 / #1226 / #1227)

- `task-973-s2a-pos-redirect`: **DONE** via [#1222](https://github.com/Arggon/ArggonStores/pull/1222) — head `cff90ffb`, merge `a1e65759`. `/pos` deny redirect → `inventory/subscription`, scoped to the POS home. Designer/QA PASS; flags untouched.
- `task-973-s2b-nav-mutate-hide`: **DONE** via [#1224](https://github.com/Arggon/ArggonStores/pull/1224) — head `a3e01d19`, merge `5c81bc09`. Inventory catalog mutate controls gated; Reviewer/QA/Designer PASS; ADO 1248 green.
- `task-973-s2c-bunit-access-ui`: **DONE** via [#1226](https://github.com/Arggon/ArggonStores/pull/1226) — head `ebd4362a`, merge `2126f5de`. T-ui-1 ReadOnly/BillingOnly + T-ui-2 denied-POS tests; S2b tests renamed `T_ui_s2b_*`; design §9.3/module-map/PastDue/§10 wording aligned. Reviewer/QA/Designer PASS; ADO 1253 green (`ci` 5m51s + `e2e` 7m49s).
- `task-973-s2b-followup-mutate-surfaces`: **DONE** via [#1227](https://github.com/Arggon/ArggonStores/pull/1227) — head `7dd61bb3`, merge `8ba9a3ec`. Read-only UX beyond Inventory: StoreSettings/StoreDetails forms inert + save hidden (read-only notes; OAuth kept as recovery), Dashboard “Reabastecer” hidden, Inventory copy neutralized, delete guards; Reviewer/QA/Designer PASS (Design gate two rounds).
- `task-973-s2b-followup-ops-mutate-surfaces`: **next coding task** (above) — Customers/Orders/SalesHistory writes + `Invalidate`-on-403 decision.
- `task-973-pd4-pastdue-reminders`: still blocked on #1005 ACS sends.

## R3 blockers (from Legal's B3 FAIL at dev ce60793d, #745 comment 6647544795)
`Billing:SelfServiceCancelEnabled` and `Billing:AcuseEmailDeliveryEnabled` stay **OFF** (as do the new `ArrepentimientoAutoRefundEnabled` / `ArrepentimientoLiveRefundsEnabled`). R3 and the QA 976c re-run stay on hold until the deferred flag-on items below clear.
- #1206 (B3 blocker 1 — shared acuse/constancia flag split): **done** via [#1213](https://github.com/Arggon/ArggonStores/pull/1213) head `2c5e90de`, merge `356916f3`. New flag `Billing:AcuseEmailDeliveryEnabled` ships **default false** with **no prod override**.
- #1207 (B3 blocker 2 — constancia delivery/view): **done** via [#1215](https://github.com/Arggon/ArggonStores/pull/1215) head `31f4b77c`, merge `fb706524`. Issue [#1207](https://github.com/Arggon/ArggonStores/issues/1207) **CLOSED** (verified with `gh issue view`).
- #1208 (B3 blocker 3 — pending copy): **CLOSED** / completed (`gh` 2026-11-05 ~13:02 ART). Closing note: AC1/AC3 (Version A copy + tests) landed in [#1215](https://github.com/Arggon/ArggonStores/pull/1215) (`fb706524`); **AC2** (DecidedAt/EffectiveAt + new constancia version on refund settle) **moved under #1210**.
- #1210 (B3 blocker 4 — arrepentimiento refund, option (a) automatic MP refund): **core done** via [#1218](https://github.com/Arggon/ArggonStores/pull/1218) head `6365f2a2`, merge `0b7db21f`. Issue [#1210](https://github.com/Arggon/ArggonStores/issues/1210) **CLOSED** (completed). Delivered: refund-attempt data model + migrations, MP refund client with idempotency key and live-refund latch, worker with retry cap / overdue alert, decided constancia + new version on settle (former #1208 AC2). #1218 closes [#1220](https://github.com/Arggon/ArggonStores/issues/1220) (**CLOSED**). Leaves: data-model and api-client **done**; worker **blocked** (webhook reconcile deferred); security-review, arca-nc, sandbox-e2e **deferred**. #1209 closed as a duplicate.

## Flag-on: DEFERRED (not the next coding task)
- Legal C1–C4 (conditions from Legal provisional re-gate on #1218).
- [#1219](https://github.com/Arggon/ArggonStores/issues/1219) column-scoped UPDATE freeze on `SubscriptionChargeRefundAttempts` — **OPEN**, required before flag-on.
- ARCA NC: `task-1210-mp-refund-arca-nc` (contador question, [NO VERIFICADO]).
- Sandbox E2E: `task-1210-mp-refund-sandbox-e2e`.
- Also on the board: dedicated MP refund webhook reconcile (`task-1210-mp-refund-worker`) and `task-1210-mp-refund-security-review`.

## #1184 flag-on blockers
- Blocker 7: the decided-at fix, leaf task-745-constancia-decided-at-nullable (Data, p0). On `dev` via #1205.
- Blocker 8: the retry-query bound, leaf task-745-acuse-retry-query-bound (Data, p1). ListFailedForRetryAsync's DISTINCT ON has no bound, and notBeforeUtc is never used.

## PRs
- #1205 (board): **merged** into `dev` at `88eaf16e` (head `5ac8b348`). Brought this doc and the #1210 MP auto-refund leaves onto `dev`.
- #1211 (#1186): **done** — merged into `dev` at `20f64391`.
- #1212 (board remaining-work refresh-1): **merged** into `dev` at `0ff40827`.
- #1213 (#1206): **done** — merged into `dev` at `356916f3` (head `2c5e90de`).
- #1214 (board remaining-work refresh-2): **merged** into `dev` at `df30f306`.
- #1215 (#1207 delivery + #1216 XSS + #1208 AC1/AC3): **merged** into `dev` at `fb706524` (head `31f4b77c`). Fixed [#1216](https://github.com/Arggon/ArggonStores/issues/1216) stored XSS (`Closes #1216`; issue **CLOSED** / completed). Refs #1207 but did **not** auto-close it. Also delivered #1208 AC1/AC3 (Version A).
- #1217 (board remaining-work refresh-3): **merged** into `dev` at `4d1dff2c` (head `6052ebb3`).
- #1218 (#1210 auto MP refund): **merged** into `dev` at `0b7db21f` (head `6365f2a2`). Closes #1220; #1219 stays open.
- #1221 (board remaining-work refresh-4): **merged** into `dev` at `099278db` (head `4d430e30`).
- #1222 (#973 S2a POS deny redirect): **merged** into `dev` at `a1e65759` (head `cff90ffb`). Flags untouched — no code flags, ACS or prod changes.
- #1224 (#973 S2b catalog mutate-hide): **merged** into `dev` at `5c81bc09` (head `a3e01d19`). Reviewer + QA + Designer PASS; ADO 1248 green (ci + css-bundle + e2e). Flags untouched.
- #1226 (#973 S2c T-ui suite + design wording): **merged** into `dev` at `2126f5de` (head `ebd4362a`). Reviewer + QA + Designer PASS; ADO 1253 green (ci + css-bundle + e2e). Tests/docs only.
- #1227 (#973 S2b follow-up mutate surfaces): **merged** into `dev` at `8ba9a3ec` (head `7dd61bb3`). Reviewer + QA + Designer PASS (Design gate two rounds: inert forms + recovery copy); ADO 1257 green. Flags untouched.
- #1199: held for prod.

## Waiting on Gonzalo
- ACS step 1: waiting on his what-if OK.
- #757, #1074, #971: prod gates and decisions.
- The contador pack stays DRAFT and unsent until he decides.
- ACS: an open decision.
- Also open: closing #972, and moving #989 out of D2.

## Engineer backlog (not started; from 2026-11-05 stop; do not start until Agent Lead assigns)

- task-973-s2b-followup-ops-mutate-surfaces (NEXT — see “Next coding task”)
- ~~task-973-s2c~~ **done** via #1226; ~~task-973-s2b-followup-mutate-surfaces~~ **done** via #1227
- ~~#1191 gating (head e7534e2d, build 1171 green)~~ **done** — PR #1191 merged `4e8ed794` (2026-11-04); no gate needed.
- #1188 drop redundant index (`task-1188-drop-redundant-attempts-invoiceid-index`, Data p3)
- #1189 store-scoped purge (`task-1189-cn-attempts-purge-store-guard`, Data p2)
- #1203 send-record retention
- #1204 deferred lows
- #1168 Security P3 leaf (`task-1168-followup-lows`, p2)
- #1165 follow-ups
- #1045 verified-email claim — issue #1045 **CLOSED** (completed)
- #930/#838 stale e2e tests
- 974 reconcile worker must call `UnknownReconcileXmlGuard.RecordConsult` (API landed in #1211 / `20f64391`)

## CI / status update (2026-11-05 ~13:02 ART)

- Dev @ `fb706524` (includes #1215). Prior board refresh #1214 merged as `df30f306`.
- #1205: **merged** (`88eaf16e`).
- #1211 (#1186): **merged** (`20f64391`).
- #1212: **merged** (`0ff40827`).
- #1206 / #1213: **merged** (`356916f3`).
- #1214: **merged** (`df30f306`).
- #1215: **merged** (`fb706524` / head `31f4b77c`). #1216 **CLOSED**; #1207 still **OPEN**; #1208 **CLOSED** (AC2 → #1210).
- R3 still open on **#1210 only**. Held until this remaining-work board PR merges; then Agent Lead assigns.
- ACS pass 1 still waits on Gonzalo what-if/create + domainVerificationRecords (DevOps idle).

## Status update (2026-11-05 ~15:10 ART)

- Dev @ `0b7db21f` (includes #1218). #1217 merged as `4d1dff2c`.
- Issue states verified with `gh issue view`: #1206, #1207, #1208, #1210, #1220 **CLOSED**; #1219 **OPEN**.
- All flags stay OFF. Flag-on deferred items: Legal C1–C4, #1219, ARCA NC, sandbox E2E.

## Status update (2026-11-05 ~18:15 ART)

- Dev @ `a1e65759` (includes #1222, #973 S2a POS deny redirect; #1221 merged as `099278db`).
- #973 S2a **DONE**: QA PASS @ `cff90ffb` / ADO 1243 (ci + e2e + css-bundle), Designer PASS @ `8f7c6ced`; Reviewer blocking fixed @ `973d3888`/`cff90ffb`.
- Issue states verified with `gh issue view`: #1210, #1220, #1206, #1207, #1208 **CLOSED**; #1219, #973, #745, #1184 **OPEN**.
- All flags stay **OFF**. Flag-on items deferred (Legal C1–C4, #1219, ARCA NC, sandbox E2E, webhook reconcile, security leaf).
- **Next coding task: `task-973-s2b-nav-mutate-hide`** (see top); follow-on `task-973-s2c-bunit-access-ui`.

## Status update (2026-11-05 ~18:55 ART)

- Dev @ `5c81bc09` (includes #1224 #973 S2b catalog mutate-hide; #1223 board refresh-5 merged as `f161964a`).
- #973 S2b **DONE**: Reviewer PASS, QA PASS (Web suite 2614/2614; targeted 39/39 + 44/44; format green for touched files), Designer PASS (hide endorsed, follow-up leaf required), CI ADO 1248 green (`ci` 6m06s + `css-bundle` + `e2e` 6m09s).
- **Next coding task: `task-973-s2c-bunit-access-ui`** (above); parallel p0 `task-973-s2b-followup-mutate-surfaces`.
- Issue states: #973, #745, #1184, #1219 **OPEN**; #1210, #1220, #1206, #1207, #1208 **CLOSED** (verified earlier today).
- All flags stay **OFF**; flag-on items remain deferred.
- **Tracker hazard:** `arggon update` on a leaf carrying `issue: 973` auto-closes the umbrella GitHub issue (#973) via `x-github.issue-roundtrip: true`; it happened on the S2b flip (reopened by hand, roundtrip comment deleted) and will happen again on the S2c flip. Filed `bug-arg-issue-roundtrip-closes-umbrella` (p2) — apply the reopen/delete workaround until fixed.

## Status update (2026-11-05 ~20:05 ART)

- Dev @ `8ba9a3ec` (includes #1226 S2c and #1227 S2b follow-up; #1223 refresh-5 and #1225 refresh-6 merged earlier as `f161964a` / `dd2b05a5`).
- #973 S2c **DONE**: Reviewer PASS, QA PASS (Web 2620/2620 at #1227 head; 2617 at S2c head), Designer PASS (after §9.3/§10 fix); ADO 1253 green.
- #973 S2b follow-up **DONE**: forms inert in read-only, settings/details/dashboard/inventory surfaces covered; Reviewer PASS, QA PASS (build 0 errors, 2620/2620, targeted 103/103, format green), Designer PASS (final at `7dd61bb3`).
- **Next coding task: `task-973-s2b-followup-ops-mutate-surfaces`** (above) — Customers/Orders/SalesHistory + `Invalidate` decision.
- Issue states: #973, #745, #1184, #1219 **OPEN**; #1210, #1220, #1206, #1207, #1208 **CLOSED**.
- All flags stay **OFF**; flag-on items remain deferred.
- **Tracker hazard recurred and was reverted:** flipping `task-973-s2c` done auto-closed umbrella **#973** again (roundtrip comment “Resolved via tracker item …”), reopened + comment deleted. Workaround documented in `bug-arg-issue-roundtrip-closes-umbrella`; apply on the next #973 leaf flip.
- Design docs aligned: `design-973-slice-plan.md` (inert nav + hidden POS shortcut), `design-973-slice-2-access-enforcement.md` (§9.2 Invalidate-unwired note, §9.3 inert nav + PastDue, §10 rows).
