# ArggonStores D2: remaining work (Nov 5, 2026)

Work resumes **one task at a time**. Nothing else starts until Agent Lead assigns it. Nothing gets merged without Gonzalo's OK.

## R3 blockers (from Legal's B3 FAIL at dev ce60793d, #745 comment 6647544795)
`Billing:SelfServiceCancelEnabled` stays OFF until the remaining B3 blockers close. R3 and the QA 976c re-run are on hold.
- #1206 (B3 blocker 1 — shared acuse/constancia flag split): **done** via [#1213](https://github.com/Arggon/ArggonStores/pull/1213) head `2c5e90de`, merge `356916f3`. New flag `Billing:AcuseEmailDeliveryEnabled` ships **default false** with **no prod override**.
- #1207: deliver / view the art. 10 ter constancia (constancia delivery). Engineer and Designer. **Open — holds R3.**
- #1208: the pending copy (Legal's version A or the B variants in the B3 memo). Depends on #1207. **Open — holds R3.**
- #1210: the arrepentimiento refund. Gonzalo chose option (a), the automatic Mercado Pago refund. Board leaves are on `dev` via #1205 merge `88eaf16e`: umbrella `task-745-b3-arrepentimiento-refund` plus `task-1210-mp-refund-data-model`, `task-1210-mp-refund-api-client`, `task-1210-mp-refund-worker`, `task-1210-mp-refund-arca-nc`, `task-1210-mp-refund-security-review`, `task-1210-mp-refund-sandbox-e2e`. Flag stays off until the path ships. #1209 is closed as a duplicate of #1210. **Open — holds R3.**

## #1184 flag-on blockers
- Blocker 7: the decided-at fix, leaf task-745-constancia-decided-at-nullable (Data, p0). On `dev` via #1205.
- Blocker 8: the retry-query bound, leaf task-745-acuse-retry-query-bound (Data, p1). ListFailedForRetryAsync's DISTINCT ON has no bound, and notBeforeUtc is never used.

## PRs
- #1205 (board): **merged** into `dev` at `88eaf16e` (head `5ac8b348`). Brought this doc and the #1210 MP auto-refund leaves onto `dev`.
- #1211 (#1186): **done** — merged into `dev` at `20f64391`.
- #1212 (board remaining-work refresh-1): **merged** into `dev` at `0ff40827`.
- #1213 (#1206): **done** — merged into `dev` at `356916f3` (head `2c5e90de`).
- #1199: held for prod.

## Waiting on Gonzalo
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

## CI / status update (2026-11-05 ~11:06 ART)

- Dev @ `356916f3` (includes #1213 / #1206). Prior board refresh #1212 merged as `0ff40827`.
- #1205: **merged** (`88eaf16e`).
- #1211 (#1186): **merged** (`20f64391`).
- #1212: **merged** (`0ff40827`).
- #1206 / #1213: **merged** (`356916f3`). `Billing:AcuseEmailDeliveryEnabled` default false, no prod override.
- R3 still open on #1207, #1208, #1210.
- ACS pass 1 still waits on Gonzalo what-if/create + domainVerificationRecords (DevOps idle).
