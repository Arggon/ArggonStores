# dayB-post / dayC-w3t-verify harness fixtures (tests only)

Inputs for the fake psql in `scripts/tests/run-release-prechecks.test.sh`. Never read by the wrapper.

| File | Source |
|---|---|
| `ga_dayb.txt` | grant-assertions dayB, healthy (scratch PG16 replay 14 at M57) |
| `car_healthy.txt` | check-app-role@3e4ad07a strict, healthy (fx2 fixture: header + 30 option B L-lines + R-D2) |
| `p07_accepted.txt`, `p07_pass.txt` | release-postchecks dayB at M57, P07 ACCEPTED (option B) and PASS forms (fx2) |
| `w3t_healthy.txt`, `w3t_neg_*.txt` | ADDENDUM-2 rev1 proofs 72 (healthy), 73/74/75 (trigger, NOT NULL, SECURITY DEFINER), 78 (M57), 62 (WHEN), 66 (W05) of w3t-verify-1036.sql ca99f27c |
| `validate_dayb.txt`, `validate_dayc.txt` | kit validate-prechecks.sql d63c482a: proof 11 (pre-W4: VB1c INFO, VB2 not-created) and a **constructed post-W4/M57/M28 form** (not a prod capture: VB1c PASS, VB2 `Stores satisfy all #1266 CHECKs`, four VB3 tables; M55 creates the receptor columns in W4), used by dayB-post |
| `validate_dayc_w3t_pending_fail.txt` | reconstructed 2026-11-11 ADO 1571 false NO-GO shape (pinned kit branches): W3T applied, M27 pending, one pre-existing payment row with a NULL StoreId (VB1c FAIL + `VALIDATE PRECHECK FAILED`). Regression input for `dayC-w3t-verify` (must be tolerated) and `dayB-post` (must be NO-GO). |
| `d3_post_w4.txt`, `d3_post_w4_rerun.txt`, `d3_m57_timed.txt` | ADDENDUM-2 proofs 33, 34 and rev1 81 (d3-owner-checks.sql d47d9073 at M57); all MATCH the rev1 baseline |
