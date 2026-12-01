# dayB-post harness fixtures (tests only)

Inputs for the fake psql in `scripts/tests/run-release-prechecks.test.sh`. Never read by the wrapper.
The next release (prod head `20261114200851`, 107 `__EFMigrationsHistory` rows, 4 pending migrations)
runs only `dayB-post`, after the app deploy; its `P01` line is re-pinned to that head/row count.
`dayC-w3t-verify` is retired (its pinned files are archived under `scripts/db/dayc/archive/`).

| File | Source |
|---|---|
| `ga_dayb.txt` | grant-assertions dayB, healthy (scratch PG16 replay 14 at M57) |
| `car_healthy.txt` | check-app-role@3e4ad07a strict, healthy (fx2 fixture: header + 30 option B L-lines + R-D2) |
| `p07_accepted.txt`, `p07_pass.txt` | release-postchecks dayB, P07 ACCEPTED (option B) and PASS forms (fx2); P01 re-derived 2026-11-17 to `head=20261114200851… rows=107` (the 2026-11-12 wave ran at M57/99 rows) |
| `validate_dayb.txt`, `validate_dayc.txt` | kit validate-prechecks.sql (`3b46b9b2…`): proof 11 (pre-W4: VB1c INFO, VB2 not-created) and a **constructed post-W4/M57/M28 form** (not a prod capture: VB1c PASS, VB2 `Stores satisfy all #1266 CHECKs`, four VB3 tables; M55 creates the receptor columns in W4), used by dayB-post |
| `validate_1571_preM28_fail.txt` | reconstructed 2026-11-11 ADO 1571 false NO-GO shape (pinned kit branches): W3T applied, M27 pending, one pre-existing payment row with a NULL StoreId (VB1c FAIL + `VALIDATE PRECHECK FAILED`). Regression input for `dayB-post` (must be NO-GO; the retired `dayC-w3t-verify` no longer exists). |
| `d3_post_w4.txt`, `d3_post_w4_rerun.txt`, `d3_m57_timed.txt` | ADDENDUM-2 proofs 33, 34 and rev1 81 (`d3-owner-checks.sql` `1cee92df…` at M57); all MATCH the rev1 baseline |
| `d3-baseline-compare.ref.sh` | reference comparison helper used by the harness tests to validate baseline matching |
