# ArggonStores D2: remaining work (Nov 5, 2026)

Work resumes **one task at a time**. **Next and only remaining R3 blocker: #1210** (auto MP refund leaves) — held until this remaining-work board PR merges, then Agent Lead assigns. Nothing else starts until Agent Lead assigns it. Nothing gets merged without Gonzalo's OK.

## R3 blockers (from Legal's B3 FAIL at dev ce60793d, #745 comment 6647544795)
`Billing:SelfServiceCancelEnabled` stays OFF until the remaining B3 blocker (#1210) closes. R3 and the QA 976c re-run are on hold.
- #1206 (B3 blocker 1 — shared acuse/constancia flag split): **done** via [#1213](https://github.com/Arggon/ArggonStores/pull/1213) head `2c5e90de`, merge `356916f3`. New flag `Billing:AcuseEmailDeliveryEnabled` ships **default false** with **no prod override**.
- #1207 (B3 blocker 2 — constancia delivery/view): **delivery done** via [#1215](https://github.com/Arggon/ArggonStores/pull/1215) head `31f4b77c`, merge `fb706524` (durable Mi suscripción constancia view; `Billing:ConstanciaViewEnabled` default off). Agent Lead treats the work as complete. **GitHub issue [#1207](https://github.com/Arggon/ArggonStores/issues/1207) is still OPEN** (needs Gonzalo's OK to close — do not tick closed).
- #1208 (B3 blocker 3 — pending copy): **CLOSED** / completed (`gh` 2026-11-05 ~13:02 ART). Closing note: AC1/AC3 (Version A copy + tests) landed in [#1215](https://github.com/Arggon/ArggonStores/pull/1215) (`fb706524`); **AC2** (DecidedAt/EffectiveAt + new constancia version on refund settle) **moves under #1210**.
- #1210: the arrepentimiento refund. Gonzalo chose option (a), the automatic Mercado Pago refund. Board leaves are on `dev` via #1205 merge `88eaf16e`: umbrella `task-745-b3-arrepentimiento-refund` plus `task-1210-mp-refund-data-model`, `task-1210-mp-refund-api-client`, `task-1210-mp-refund-worker`, `task-1210-mp-refund-arca-nc`, `task-1210-mp-refund-security-review`, `task-1210-mp-refund-sandbox-e2e`. Also owns former #1208 **AC2** (update DecidedAt/EffectiveAt / decided flag + new constancia version when the refund settles). Flag stays off until the path ships. #1209 is closed as a duplicate of #1210. **Only remaining R3 blocker — next after this doc PR merges.**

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
- #1199: held for prod.

## Waiting on Gonzalo
- Closing [#1207](https://github.com/Arggon/ArggonStores/issues/1207) (delivery already on `dev` via #1215; issue still OPEN).
- ACS step 1: waiting on his what-if OK.
- #757, #1074, #971: prod gates and decisions.
- The contador pack stays DRAFT and unsent until he decides.
- ACS: an open decision.
- Also open: closing #972, and moving #989 out of D2.

## Engineer backlog (not started; from 2026-11-05 stop; do not start until Agent Lead assigns)

- task-973-s2a (flags off, no live ACS/prod)
- #1191 gating (head e7534e2d, build 1171 green) — verify current head before any gate
- #1188 drop redundant index
- #1189 store-scoped purge
- #1203 send-record retention
- #1204 deferred lows
- #1168 Security P3 leaf
- #1165 follow-ups
- #1045 verified-email claim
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
