# dayB-post / dayC-w3t-verify harness fixtures (tests only)

Inputs for the fake psql in `scripts/tests/run-release-prechecks.test.sh`. Never read by the wrapper.

| File | Source |
|---|---|
| `ga_dayb.txt` | grant-assertions dayB, healthy (scratch PG16 replay 14 at M57) |
| `car_healthy.txt` | check-app-role@3e4ad07a strict, healthy (fx2 fixture: header + 30 option B L-lines + R-D2) |
| `p07_accepted.txt`, `p07_pass.txt` | release-postchecks dayB at M57, P07 ACCEPTED (option B) and PASS forms (fx2) |
| `w3t_healthy.txt`, `w3t_neg_*.txt` | ADDENDUM-2 draft proofs 20, 10, 22, 23, 24 (psql output of the DRAFT w3t-verify-1036.sql) |
| `validate_dayb.txt`, `validate_dayc.txt` | ADDENDUM-2 proofs 11 and 21 (kit validate-prechecks.sql d63c482a) |
| `d3_post_w4.txt`, `d3_post_w4_rerun.txt` | ADDENDUM-2 proofs 33 and 34 (d3-owner-checks.sql d47d9073 at M57) |
| `d3_baseline.test.{exact,shapes}` | the DRAFT d3 baselines; stand-ins until Data's revised files are committed under `scripts/db/dayc/` |
| `w3t-verify-1036.test.sql` | a stand-in file; the harness copies the repo, places it and pins its sha |

The wrapper's `PINNED_W3T_SHA`, `PINNED_D3_EXACT_SHA` and `PINNED_D3_SHAPES_SHA` are PLACEHOLDERs (fail
closed, exit 2) until the revised files land; the healthy-path tests run on a scratch repo copy whose
wrapper constants are pinned to these stand-ins.
