# dayB-post / dayC-w3t-verify harness fixtures (tests only)

Inputs for the fake psql in `scripts/tests/run-release-prechecks.test.sh`. Never read by the wrapper.

| File | Source |
|---|---|
| `ga_dayb.txt` | grant-assertions dayB, healthy (scratch PG16 replay 14 at M57) |
| `car_healthy.txt` | check-app-role@3e4ad07a strict, healthy (fx2 fixture: header + 30 option B L-lines + R-D2) |
| `p07_accepted.txt`, `p07_pass.txt` | release-postchecks dayB at M57, P07 ACCEPTED (option B) and PASS forms (fx2) |
| `w3t_healthy.txt`, `w3t_neg_*.txt` | ADDENDUM-2 rev1 proofs 72 (healthy), 73/74/75 (trigger, NOT NULL, SECURITY DEFINER), 78 (M57), 62 (WHEN), 66 (W05) of w3t-verify-1036.sql ca99f27c |
| `validate_dayb.txt`, `validate_dayc.txt` | ADDENDUM-2 proofs 11 and 21 (kit validate-prechecks.sql d63c482a) |
| `d3_post_w4.txt`, `d3_post_w4_rerun.txt`, `d3_m57_timed.txt` | ADDENDUM-2 proofs 33, 34 and rev1 81 (d3-owner-checks.sql d47d9073 at M57); all MATCH the rev1 baseline |
