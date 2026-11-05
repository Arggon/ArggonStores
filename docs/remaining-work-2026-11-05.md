# ArggonStores D2: remaining work (Nov 5, 2026)

New D2 work is paused once the in-flight items finish, because of the usage limit. No new issues or PRs unless one is already in progress. Nothing gets merged without Gonzalo's OK.

## R3 blockers (from Legal's B3 FAIL at dev ce60793d, #745 comment 6647544795)
Billing:SelfServiceCancelEnabled stays OFF until all four close. R3 and the QA 976c re-run are on hold.
- #1206: the acuse email gets its own flag. Engineer, after #1186.
- #1207: deliver the art. 10 ter constancia. Engineer and Designer, after #1186.
- #1208: the pending copy (Legal's version A or the B variants). Depends on #1207.
- #1210: the arrepentimiento refund. Gonzalo chose option (a), the automatic Mercado Pago refund. The planned leaves are the MP refund API client, an idempotent refund worker (with Unknown resolved by webhook and reconciliation), a refund data model (Data gate), an ARCA nota de crédito (whether it's required is unverified and goes to the contador), a Security review and a sandbox E2E run. Their board PR is either in progress or held under the usage pause; status follows separately. #1209 is closed as a duplicate.

## #1184 flag-on blockers
- Blocker 7: the decided-at fix, leaf task-745-constancia-decided-at-nullable (Data, p0).
- Blocker 8: the retry-query bound, leaf task-745-acuse-retry-query-bound (Data, p1). ListFailedForRetryAsync's DISTINCT ON has no bound, and notBeforeUtc is never used.

## PRs
- #1205 (the board PR): head 8156fca2. CI was queued as ADO 1215. Once CI is green it goes to the Reviewer, then waits for Gonzalo's merge OK.
- #1211 (#1186): waiting on CI and its gates.
- #1199: held for prod.

## Waiting on Gonzalo
- ACS step 1: waiting on his what-if OK.
- #757, #1074, #971: prod gates and decisions.
- The contador pack stays DRAFT and unsent until he decides.
- ACS: an open decision.
- Also open: closing #972, and moving #989 out of D2.


## Engineer backlog (not started; from 2026-11-05 stop)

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

## CI update (2026-11-05 ~07:44 ART)

- Dev @ `ce60793d` (#1180+#1202): ADO **1211 succeeded**.
- PR #1211: ADO **1214** in progress (ci green; e2e running) at head reported as `b1f6b1dc` — re-check exact SHA before gates.
- PR #1205: ADO 1215 canceled; **1216** queued — wait for green, Reviewer only.
- ACS pass 1 still waits on Gonzalo what-if/create + domainVerificationRecords (DevOps idle).
