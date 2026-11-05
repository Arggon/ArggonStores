# ArggonStores D2: remaining work (Nov 5, 2026)

Work resumes **one task at a time**. Order: **#1211 gates → merge (needs Gonzalo's OK) → #1206** (acuse email own flag). Nothing else starts until Agent Lead assigns it. Nothing gets merged without Gonzalo's OK.

## R3 blockers (from Legal's B3 FAIL at dev ce60793d, #745 comment 6647544795)
Billing:SelfServiceCancelEnabled stays OFF until all four close. R3 and the QA 976c re-run are on hold.
- #1206: the acuse email gets its own flag. Engineer, after #1186 / #1211. **Next after #1211 merges.**
- #1207: deliver the art. 10 ter constancia. Engineer and Designer, after #1186.
- #1208: the pending copy (Legal's version A or the B variants). Depends on #1207.
- #1210: the arrepentimiento refund. Gonzalo chose option (a), the automatic Mercado Pago refund. Board leaves are on `dev` via #1205 merge `88eaf16e`: umbrella `task-745-b3-arrepentimiento-refund` plus `task-1210-mp-refund-data-model`, `task-1210-mp-refund-api-client`, `task-1210-mp-refund-worker`, `task-1210-mp-refund-arca-nc`, `task-1210-mp-refund-security-review`, `task-1210-mp-refund-sandbox-e2e`. Flag stays off until the path ships. #1209 is closed as a duplicate of #1210.

## #1184 flag-on blockers
- Blocker 7: the decided-at fix, leaf task-745-constancia-decided-at-nullable (Data, p0). On `dev` via #1205.
- Blocker 8: the retry-query bound, leaf task-745-acuse-retry-query-bound (Data, p1). ListFailedForRetryAsync's DISTINCT ON has no bound, and notBeforeUtc is never used.

## PRs
- #1205 (board): **merged** into `dev`. Head `5ac8b348`, merge commit `88eaf16e`. Brought this doc and the #1210 MP auto-refund leaves onto `dev`.
- #1211 (#1186): **CI green** at `bcf95dc3` (ADO 1214). Gates are in progress. Merge needs Gonzalo's OK; then #1206.
- #1199: held for prod.

## Waiting on Gonzalo
- #1211 merge OK (after gates).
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
- 974 reconcile worker must call `UnknownReconcileXmlGuard.RecordConsult` from #1211

## CI / status update (2026-11-05 ~09:25 ART)

- Dev @ `88eaf16e` (includes #1205 board merge of `5ac8b348`). Prior tip before that merge was `ce60793d` (#1180+#1202); ADO **1211** on that tip succeeded.
- PR #1205: **merged** (merge `88eaf16e`). Doc + #1210 leaves are on `dev`.
- PR #1211: ADO **1214** succeeded at head `bcf95dc3`. Gates in progress; then Gonzalo merge OK; then #1206.
- ACS pass 1 still waits on Gonzalo what-if/create + domainVerificationRecords (DevOps idle).
