# Skill-evals cleanup log — JOB-CLEAN (preservation-first)

Date: 2026-12-16

Scope: `/tmp/opencode/skill-evals/**` categories 1–6 in the brief, plus `evals/skills/__pycache__` (repo) and the `/tmp/opencode/skill-backups-preclosure/` decision. Nothing under `src/`, `tests/`, `aspire/`, `.opencode/skills/**`, `docs/research/dotnet-org/**`, `docs/research/baseline/**`, `formal/`, or `.github/` was touched. The only repo write is this file, plus removal of `evals/skills/__pycache__`.

Preservation rule: when in doubt about any path, keep it and list it as kept-unknown. Small evidence (every batch `results.json`, `key.json`, `model.txt`, transcripts, stderr logs, launch logs) was never a deletion target; category 4 `changed/` copies were deleted only when the equivalence gate (a)+(b)+(c) in Step 3 all held.

Model line: `opencode-go/muse-ember-1.1#max` (pinned at dispatch; banner limitation accepted per brief, not re-proved here).

## Step 1 — BEFORE inventory

Exact measurement commands (run before any deletion):

```bash
du -sh /tmp/opencode/skill-evals
du -sb /tmp/opencode/skill-evals
du -sh /tmp/opencode/skill-evals/* | sort -h
du -sb /tmp/opencode/skill-evals/* | sort -n
du -sh /tmp/opencode/skill-evals/runs/* | sort -h
du -sb /tmp/opencode/skill-evals/runs/* | sort -n
du -sh evals/skills/results evals/skills/tasks evals/skills/fixtures evals/skills/fixtures-v2 evals/skills/fixtures-v3
du -sb evals/skills/run.sh evals/skills/grader.py evals/skills/merge_results.py evals/skills/README.md
du -sh /tmp/opencode/skill-backups-preclosure
find <scratch> -type d -name work|bin|obj|home|.cache|changed ; find <scratch> -name results.json|key.json|model.txt (counts below)
```

- BEFORE total (Step 1, pre-manifest): `du -sh` = 5.2G; `du -sb` = 5321632096 bytes.
- BEFORE `runs/` alone: `du -sb` = 5306692430 bytes; `du -sh` = 5.1G (Step 1 sorted list).
- Post-manifest, pre-deletion total (manifest is 48961 bytes inside scratch): `du -sb` = 5321681057 bytes (= 5321632096 + 48961). All freed arithmetic below states which baseline it uses.

### BEFORE top-level children (`du -sb`, ascending; manifest absent at Step 1)

```text
0	/tmp/opencode/skill-evals/empty-config
0	/tmp/opencode/skill-evals/probe2.bin
0	/tmp/opencode/skill-evals/v3-mismatch-list.txt
0	/tmp/opencode/skill-evals/v3-newer-skills.txt
16	/tmp/opencode/skill-evals/v2-newts.txt
16	/tmp/opencode/skill-evals/v3final-ts.txt
22	/tmp/opencode/skill-evals/final-ts.txt
67	/tmp/opencode/skill-evals/rescue-backup-latest.txt
111	/tmp/opencode/skill-evals/probe-20261216T104127
1173	/tmp/opencode/skill-evals/model-flow.log
1504	/tmp/opencode/skill-evals/banner-unit
2158	/tmp/opencode/skill-evals/reconstruct_v1_compat.py
2364	/tmp/opencode/skill-evals/rescue-quota-clean-20261216.log
3654	/tmp/opencode/skill-evals/v1-compat-report.log
7509	/tmp/opencode/skill-evals/rewrite.py
13994	/tmp/opencode/skill-evals/rewrite2.py
16961	/tmp/opencode/skill-evals/rescue-fixtures-blazor-results.json
19597	/tmp/opencode/skill-evals/rescue-backup-20261216T135802
20027	/tmp/opencode/skill-evals/fixture-staging-v3ef-results-r1.json
23232	/tmp/opencode/skill-evals/final-fixture-arch-results.json
23933	/tmp/opencode/skill-evals/fixture-staging-v3ef-results.json
24251	/tmp/opencode/skill-evals/final-fixture-api-results.json
24410	/tmp/opencode/skill-evals/fixcheck-t2b
24650	/tmp/opencode/skill-evals/fixture-staging-v3ef-results-r2.json
24650	/tmp/opencode/skill-evals/rescue-fixtures-efcore-results.json
32150	/tmp/opencode/skill-evals/final-fixture-api
42350	/tmp/opencode/skill-evals/fixtures-v3-staging-testing
46062	/tmp/opencode/skill-evals/fixcheck-t4
46198	/tmp/opencode/skill-evals/fixcheck-t3
46366	/tmp/opencode/skill-evals/fixcheck-t3b
47334	/tmp/opencode/skill-evals/fixcheck-t2
47947	/tmp/opencode/skill-evals/fixcheck-t4b
56401	/tmp/opencode/skill-evals/d2-fixture-api
59113	/tmp/opencode/skill-evals/fixcheck-t1
70259	/tmp/opencode/skill-evals/fixture-staging-testing-orig
72584	/tmp/opencode/skill-evals/fixcheck-testing-try2
72793	/tmp/opencode/skill-evals/fixcheck-testing-try3
74177	/tmp/opencode/skill-evals/d2-fixture-arch
81563	/tmp/opencode/skill-evals/rescue-fixtures-efcore
128551	/tmp/opencode/skill-evals/rescue-fixtures-blazor
141038	/tmp/opencode/skill-evals/fixcheck-testing-try1
151961	/tmp/opencode/skill-evals/fixcheck-efblazor
154236	/tmp/opencode/skill-evals/fixcheck-efblazor2
169708	/tmp/opencode/skill-evals/regrade-testing
177403	/tmp/opencode/skill-evals/verify-ce
191521	/tmp/opencode/skill-evals/final-fixture-arch
261320	/tmp/opencode/skill-evals/fixcheck-archapi-try1
267355	/tmp/opencode/skill-evals/fixcheck-archapi-try2
271154	/tmp/opencode/skill-evals/fixcheck-archapi-try3
272096	/tmp/opencode/skill-evals/regrade-efcore
300139	/tmp/opencode/skill-evals/verify-a1e
307193	/tmp/opencode/skill-evals/verify-v3e
559722	/tmp/opencode/skill-evals/model-flow
576226	/tmp/opencode/skill-evals/model-flow-out
1885534	/tmp/opencode/skill-evals/v1-compat-reconstructed
1944820	/tmp/opencode/skill-evals/v1-compat
1944820	/tmp/opencode/skill-evals/v1-compat-afterfix
1963806	/tmp/opencode/skill-evals/v1-compat-report
2241467	/tmp/opencode/skill-evals/verify-e
5306692430	/tmp/opencode/skill-evals/runs
```

Step 1 `du -sh` top children (same order, human units) ranged 0–5.1G, with `runs` at 5.1G and the next largest at 2.6M (`verify-e`). Full `-sh` list was captured in the job session before deletion; the `-sb` table above is the exact-byte form used for arithmetic and reconciles to the Step 1 total (sum of top children = 5321632096, manifest excluded).

### BEFORE per-batch (`runs/*`, `du -sb` ascending)

Reconstruction note: BEFORE per-batch bytes below are the Step 1 measured values. They were cross-checked after deletion as AFTER + deleted-per-batch (work + gated changed) and match exactly for every batch spot-checked against Step 1 (e.g. `closure-treat-api` 2495954938, `v3treat-blazor` 48947442) and for the `runs/` total (5306692430).

```text
227	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run008.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run003.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run004.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run005.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run006.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run003.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run004.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run005.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run006.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run001.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run002.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run001.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run002.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run001.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run002.log
377	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run003.log
377	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run004.log
378	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run007.log
378	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run008.log
534	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run007.log
670	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run005.log
879	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run005-retry1.log
879	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run006.log
6046	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try2-failed-run005
32479	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try2-failed-run006
34571	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try1-failed-run007
35825	/tmp/opencode/skill-evals/runs/v3final-baseline
83349	/tmp/opencode/skill-evals/runs/v2max-treat-efcore
129766	/tmp/opencode/skill-evals/runs/v2max-cal-testing-try3
222888	/tmp/opencode/skill-evals/runs/v3cal-testing-try1
257773	/tmp/opencode/skill-evals/runs/v3cal-testing-try2
261840	/tmp/opencode/skill-evals/runs/v2max-cal-testing-try1
294075	/tmp/opencode/skill-evals/runs/v3final-fixtures
312054	/tmp/opencode/skill-evals/runs/v2max-cal-testing-try2
335791	/tmp/opencode/skill-evals/runs/v2max-final-baseline
404344	/tmp/opencode/skill-evals/runs/v3cal-blazor-try3
577553	/tmp/opencode/skill-evals/runs/v3cal-testing-try3
614395	/tmp/opencode/skill-evals/runs/v2max-treat-archapi
644800	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try3
719001	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try2
738026	/tmp/opencode/skill-evals/runs/v3closure-final-baseline
750753	/tmp/opencode/skill-evals/runs/v3cal-blazor-try2
883674	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try1
883822	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1
1031256	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2
1432226	/tmp/opencode/skill-evals/runs/v3cal-blazor-try1
2254472	/tmp/opencode/skill-evals/runs/v3cal-efcore-try2
21654738	/tmp/opencode/skill-evals/runs/v3cal-efcore-try3
40417886	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3
48947442	/tmp/opencode/skill-evals/runs/v3treat-blazor
66883281	/tmp/opencode/skill-evals/runs/v3cal-efcore-try1
266038113	/tmp/opencode/skill-evals/runs/v3rescue-cal-efcore
546324538	/tmp/opencode/skill-evals/runs/v3rescue-cal-blazor
642519121	/tmp/opencode/skill-evals/runs/closure-treat-blazor
1165003513	/tmp/opencode/skill-evals/runs/closure-treat-arch-stock
2495954938	/tmp/opencode/skill-evals/runs/closure-treat-api
```

Step 1 `du -sh` per-batch (human units) was the same set sorted by `-h`: 23 stray `v2max-cal-efblazor-try*-run*.log` files at 4.0K, then batches from 16K (`v2max-cal-archapi-try2-failed-run005`) up to 2.4G (`closure-treat-api`), 1.2G (`closure-treat-arch-stock`), 635M (`closure-treat-blazor`), 541M, 270M, 70M, 59M, 42M, 24M, and the rest below 2.3M.

### BEFORE repo split (unchanged by this job except `__pycache__`)

```text
5361615	evals/skills/results   (du -sh 5.7M)
222586	evals/skills/tasks      (du -sh 260K)
146983	evals/skills/fixtures   (du -sh 704K)
404202	evals/skills/fixtures-v2 (du -sh 804K)
231028	evals/skills/fixtures-v3 (du -sh 472K)
17104	evals/skills/run.sh
19539	evals/skills/grader.py
43483	evals/skills/merge_results.py
17323	evals/skills/README.md
27709	evals/skills/__pycache__   (du -sh 28K; 1 file: grader.cpython-314.pyc)
37238	/tmp/opencode/skill-backups-preclosure (du -sh 44K)
```

Results trees present BEFORE (4): `20261215T135312` (2.8M), `20261216T124939` (744K), `20261216T134954` (600K), `20261216T145640` (1.6M).

### BEFORE file counts per category

```text
work dirs (find /tmp/opencode/skill-evals/runs -type d -name work | wc -l): 6   (same as anywhere in scratch)
bin dirs: 36 ; obj dirs: 30 ; bin+obj total: 66 (all 66 inside a work/ tree; 0 standalone)
home dirs: 6 ; .cache dirs: 6 (all 6+6 inside work/; 0 standalone)
changed dirs anywhere: 294 ; grader-input dirs anywhere: 35
changed strict pattern runs/<batch>/grader-input/<neutral>/changed: 119
evals/skills/__pycache__: present, 27709 bytes
runs maxdepth2 results.json: 28 ; runs any-depth results.json: 31 ; scratch anywhere results.json: 53
key.json anywhere scratch: 43 ; model.txt anywhere scratch: 35
runs transcript.txt: 140 ; runs stderr.txt: 140 ; anywhere transcript.txt: 442 ; anywhere stderr.txt: 444
Inside work/: results.json 0, key.json 0, model.txt 0, transcript.txt 0, stderr.txt 0 (only 5 npm debug logs under home/.npm, category 3 cache, removed with work/)
```

## Step 2 — Deletion manifest

Manifest file (kept, small evidence): `/tmp/opencode/skill-evals/cleanup-manifest-20261216T150150.txt` (48961 bytes, 459 lines). Built by enumerating candidates per category before deleting anything, measuring `du -sb` per candidate, and printing the confinement assertion:

```text
Confinement assertion: 40 candidates checked, failures=0
Rule: every candidate starts with /tmp/opencode/skill-evals/ OR is exactly evals/skills/__pycache__ OR /tmp/opencode/skill-backups-preclosure (conditional CAT6).
CAT1 work count=6 ; CAT2 bin+obj total=66 covered_by_work=66 standalone=0 ; CAT3 home=6 .cache=6 standalone_outside_work=0
CAT4 strict=119 delete_gated=32 kept=87 (kept reasons: not-in-tree=87)
CAT5 __pycache__ exists=True ; backups du_sb=37238
```

Any candidate failing confinement would have been excluded and listed kept-unknown; there were none.

### Kept-unknown sweep (Step 2)

Sweep commands:

```bash
ls -1 /tmp/opencode/skill-evals
find /tmp/opencode/skill-evals/runs -maxdepth 2 -mindepth 2 -type d | sort
find /tmp/opencode/skill-evals -type d -name changed | sort
find /tmp/opencode/skill-evals \( -type d -name bin -o -type d -name obj \) | sort
find /tmp/opencode/skill-evals -type d -name home ; find /tmp/opencode/skill-evals -type d -name .cache
```

- Top-level scratch items at sweep: 60 (59 pre-existing items + this job's manifest). None matched CAT1–CAT3 standalone (bin/obj/home/.cache counts outside work were 0), and their `changed/` copies are outside the strict CAT4 pattern, so all top-level items except `runs/` are kept-unknown (see KEPT inventory).
- `runs/` level-2 dirs at sweep: 67 — mostly `grader-input` (28), `key-fragments` (25), `work` (6, CAT1), plus `grader-input-run005/006/007` (3), `failed-run005-diskquota` (1), `fixture-staging` (1), and `v3final-fixtures` skill dirs (3). Non-`work` level-2 dirs matched no deletable category except gated `changed/` inside `grader-input`, so they stay.
- Other `changed/` not in strict CAT4 pattern: 175 (17 under `runs/` non-strict + 158 outside `runs/` = 175; 119 strict + 175 = 294 total). All kept-unknown under the strict-pattern scope; see counts below.

## Step 3 — Category 4 equivalence gate

Method: loaded all 4 repo `runs.json` files (`20261215T135312` 32 runs, `20261216T124939` 12, `20261216T134954` 4, `20261216T145640` 16; 64 distinct `(batch, neutral_id)` pairs) with python, built the `(batch, neutral_id) -> tree` set, then for each strict `runs/<batch>/grader-input/<run-XXX>/changed/` checked (a) pair in set, (b) `evals/skills/results/<tree>/raw/<batch>-<neutral>/diff.patch` exists and every file under `changed/` (relative path) appears as a `+++ b/<path>` or `--- a/<path>` header, and (c) report citations: grepped `docs/research/skill-evals/REPORT*.md` for `grader-input` paths and for the cited snippets (ProductCard.razor/app.css, ADR lines, ProductErrorCodes, CategoriesController attributes, Inventory/StockVersionResponse, ProductsController literal-code lines), then verified each cited snippet substring is present in the corresponding repo `diff.patch`. If a cited snippet had not been found in `diff.patch`, that `changed/` would have been kept as "cited sole evidence"; none failed that test among in-tree candidates.

Outcome: strict candidates 119 = delete-gated 32 + kept 87. Kept reasons (grouped): not-in-tree 87, header-missing 0, cited-sole-evidence 0. The 87 kept are calibration/abandoned batches (`v2max-cal-*`, `v3cal-*`, `v3rescue-cal-*`) whose `(batch, neutral)` pairs are not in any repo `runs.json`; per preservation-first they stay. This includes `v3cal-efcore-try3/run-003`, cited in REPORT-V3-RESCUE as provenance only — kept because it fails (a).

Cited-snippet verification (examples, all FOUND in `diff.patch`):

- `v3treat-blazor/run-001` (tree 20261216T134954): `<div class="mb-4 aspect-[16/9] w-full...` FOUND (also stated in REPORT-V3-RESCUE in-tree `diff.patch:10`); `.aspect-\[16\/9\]{aspect-ratio:16/9}` FOUND; `.line-clamp-3{-webkit-line-clamp:3...` FOUND. Same for run-002.
- `v3final-baseline/run-001/002`: ProductCard clamp/aspect lines FOUND (run-002 actual line `<p class="text-sm text-on-surface-variant line-clamp-3" ...>` FOUND; report's "(and run-002)" covered).
- `closure-treat-blazor/run-001/002`: `<link rel="stylesheet" href="css/app.css?v=20261016c" />` FOUND in both diffs.
- `closure-treat-arch-stock/run-001/002`: ADR-0020 heading/Status/Context/Decision/Consequences lines FOUND.
- `closure-treat-api/run-001/002`: `ProductErrorCodes` class/constants and ProductsController catch/409/`Conflict(problem)` lines FOUND; `run-003/004`: `[RequireStore]` + `[EnableRateLimiting(RateLimitPolicies.AuthenticatedApi)]` FOUND.
- `v2max-final-baseline/run-001`: `public record StockVersionResponse` / `StockVersion { get; init; }` FOUND; `v2max-treat-archapi/run-001`: `public sealed record StockVersionResponse(string StockVersion)` FOUND; REPORT-V2 product/subcategory lines (`Extensions["code"]`, merged catch, `[HttpPost...]`, 500 line) FOUND in the named runs' diffs.

### Deleted CAT4 dirs — both paths (scratch `changed/` -> repo `diff.patch`)

```text
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-001/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-api-run-001/diff.patch  (tree 20261216T145640, 2 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-002/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-api-run-002/diff.patch  (tree 20261216T145640, 2 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-003/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-api-run-003/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-004/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-api-run-004/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input/run-001/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-arch-stock-run-001/diff.patch  (tree 20261216T145640, 9 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input/run-002/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-arch-stock-run-002/diff.patch  (tree 20261216T145640, 5 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input/run-001/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-blazor-run-001/diff.patch  (tree 20261216T145640, 3 files, headers all present)
/tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input/run-002/changed  ->  evals/skills/results/20261216T145640/raw/closure-treat-blazor-run-002/diff.patch  (tree 20261216T145640, 3 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-001/changed  ->  evals/skills/results/20261216T124939/raw/v2max-final-baseline-run-001/diff.patch  (tree 20261216T124939, 4 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-002/changed  ->  evals/skills/results/20261216T124939/raw/v2max-final-baseline-run-002/diff.patch  (tree 20261216T124939, 4 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-003/changed  ->  evals/skills/results/20261216T124939/raw/v2max-final-baseline-run-003/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-004/changed  ->  evals/skills/results/20261216T124939/raw/v2max-final-baseline-run-004/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-005/changed  ->  evals/skills/results/20261216T124939/raw/v2max-final-baseline-run-005/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-006/changed  ->  evals/skills/results/20261216T124939/raw/v2max-final-baseline-run-006/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-001/changed  ->  evals/skills/results/20261216T124939/raw/v2max-treat-archapi-run-001/diff.patch  (tree 20261216T124939, 8 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-002/changed  ->  evals/skills/results/20261216T124939/raw/v2max-treat-archapi-run-002/diff.patch  (tree 20261216T124939, 8 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-003/changed  ->  evals/skills/results/20261216T124939/raw/v2max-treat-archapi-run-003/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-004/changed  ->  evals/skills/results/20261216T124939/raw/v2max-treat-archapi-run-004/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-005/changed  ->  evals/skills/results/20261216T124939/raw/v2max-treat-archapi-run-005/diff.patch  (tree 20261216T124939, 2 files, headers all present)
/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-006/changed  ->  evals/skills/results/20261216T124939/raw/v2max-treat-archapi-run-006/diff.patch  (tree 20261216T124939, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-001/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-001/diff.patch  (tree 20261216T145640, 2 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-002/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-002/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-003/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-003/diff.patch  (tree 20261216T145640, 4 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-004/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-004/diff.patch  (tree 20261216T145640, 4 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-005/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-005/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-006/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-006/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-007/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-007/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-008/changed  ->  evals/skills/results/20261216T145640/raw/v3closure-final-baseline-run-008/diff.patch  (tree 20261216T145640, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3final-baseline/grader-input/run-001/changed  ->  evals/skills/results/20261216T134954/raw/v3final-baseline-run-001/diff.patch  (tree 20261216T134954, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3final-baseline/grader-input/run-002/changed  ->  evals/skills/results/20261216T134954/raw/v3final-baseline-run-002/diff.patch  (tree 20261216T134954, 1 files, headers all present)
/tmp/opencode/skill-evals/runs/v3treat-blazor/grader-input/run-001/changed  ->  evals/skills/results/20261216T134954/raw/v3treat-blazor-run-001/diff.patch  (tree 20261216T134954, 2 files, headers all present)
/tmp/opencode/skill-evals/runs/v3treat-blazor/grader-input/run-002/changed  ->  evals/skills/results/20261216T134954/raw/v3treat-blazor-run-002/diff.patch  (tree 20261216T134954, 2 files, headers all present)
```

### Kept CAT4 strict dirs (grouped, with example paths)

- not-in-tree: 87 dirs. By batch: v2max-cal-archapi-try1×8, v2max-cal-archapi-try2×6, v2max-cal-archapi-try3×6, v2max-cal-efblazor-try1×8, v2max-cal-efblazor-try2×8, v2max-cal-efblazor-try3×6, v2max-cal-testing-try1×4, v2max-cal-testing-try2×4, v2max-cal-testing-try3×2, v3cal-blazor-try1×4, v3cal-blazor-try2×4, v3cal-blazor-try3×4, v3cal-efcore-try1×4, v3cal-efcore-try2×4, v3cal-efcore-try3×3, v3cal-testing-try1×2, v3cal-testing-try2×2, v3cal-testing-try3×4, v3rescue-cal-blazor×2, v3rescue-cal-efcore×2.
- Examples kept: `/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try1/grader-input/run-001/changed`, `/tmp/opencode/skill-evals/runs/v3cal-blazor-try1/grader-input/run-001/changed`, `/tmp/opencode/skill-evals/runs/v3rescue-cal-blazor/grader-input/run-001/changed`, `/tmp/opencode/skill-evals/runs/v3cal-efcore-try3/grader-input/run-003/changed` (REPORT-V3-RESCUE provenance citation, not in tree).
- Non-strict `changed/` under `runs/` (17: `failed-run005-diskquota`, `v2max-treat-efcore/fixture-staging/...`, `v3final-fixtures/...`) and outside `runs/` (158 dirs: v1-compat-reconstructed 24, verify-* 28, fixcheck-* 52, model-flow 8, d2/final/fixture-staging/rescue-fixtures groups, regrade-* 4 — full list in manifest `OTHERCHANGED` section) were NOT evaluated for deletion under the strict pattern in Step 3 and are kept-unknown.

## Step 4 — Deletions executed

For each manifest path, `du -sb <path>` was recorded before `rm -rf <exact path>` (manifest + deletion script re-measured; sums matched manifest exactly). Confinement was asserted again in the deletion script before each `rm`.

### Deleted per category

CAT1 — `work/` (6 paths, every `runs/<batch>/work` explicitly):

```text
2495673376	/tmp/opencode/skill-evals/runs/closure-treat-api/work
1164738178	/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/work
641747000	/tmp/opencode/skill-evals/runs/closure-treat-blazor/work
545922056	/tmp/opencode/skill-evals/runs/v3rescue-cal-blazor/work
265681956	/tmp/opencode/skill-evals/runs/v3rescue-cal-efcore/work
48171907	/tmp/opencode/skill-evals/runs/v3treat-blazor/work
CAT1 total: 5161934473 bytes, 6 dirs. Spot-check after each removal: remaining work count 5,4,3,2,1,0.
```

CAT2 — `bin/`/`obj/` standalone: 0 paths, 0 bytes. All 66 bin/obj trees (36 bin + 30 obj) were inside CAT1 `work/` trees, so they were removed with CAT1 and are not double-counted. After CAT1, `find bin|obj` count = 0/0.

CAT3 — `home/`/`.cache/` standalone: 0 paths, 0 bytes. All 6 `home/` and 6 `.cache/` dirs were inside CAT1 `work/` (per-run isolated homes), removed with CAT1, not double-counted. No standalone home/cache was found in staging/regrade dirs (`find` anywhere = inside work only). After CAT1, `find home|.cache` = 0/0.

CAT4 — gated `changed/` (32 paths):

```text
7348	/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-001/changed
7386	/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-002/changed
6223	/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-003/changed
6202	/tmp/opencode/skill-evals/runs/closure-treat-api/grader-input/run-004/changed
84101	/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input/run-001/changed
32121	/tmp/opencode/skill-evals/runs/closure-treat-arch-stock/grader-input/run-002/changed
118949	/tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input/run-001/changed
118899	/tmp/opencode/skill-evals/runs/closure-treat-blazor/grader-input/run-002/changed
33585	/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-001/changed
30868	/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-002/changed
7106	/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-003/changed
7144	/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-004/changed
6086	/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-005/changed
5968	/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-006/changed
83123	/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-001/changed
82976	/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-002/changed
7111	/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-003/changed
6808	/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-004/changed
8460	/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-005/changed
6472	/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-006/changed
114900	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-001/changed
3814	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-002/changed
33585	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-003/changed
30868	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-004/changed
7106	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-005/changed
7144	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-006/changed
6086	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-007/changed
5968	/tmp/opencode/skill-evals/runs/v3closure-final-baseline/grader-input/run-008/changed
3800	/tmp/opencode/skill-evals/runs/v3final-baseline/grader-input/run-001/changed
3814	/tmp/opencode/skill-evals/runs/v3final-baseline/grader-input/run-002/changed
114818	/tmp/opencode/skill-evals/runs/v3treat-blazor/grader-input/run-001/changed
114818	/tmp/opencode/skill-evals/runs/v3treat-blazor/grader-input/run-002/changed
CAT4 total: 1113657 bytes, 32 dirs (both-paths table in Step 3).
```

CAT5 — repo `__pycache__`: 1 path, 27709 bytes: `evals/skills/__pycache__` (absolute `/home/arggondev/.local/share/opencode/worktree/bda0ba/tidy-wolf/evals/skills/__pycache__`, containing `grader.cpython-314.pyc`). Removed; `ls` after = No such file or directory (exit 2). This is outside the scratch total.

CAT6 / backups decision — KEPT (not deleted):

```text
bash scripts/verify-skills.sh -> PASS x8, FAIL: 0, exit 0   (condition (a) MET)
grep -n 'skill-backups-preclosure|Diffs summary' REPORT-CLOSURE.md ->
  141:## Diffs summary (backup vs final, all KEPT)
  143:Backups: `/tmp/opencode/skill-backups-preclosure/<skill>/`
grep -n '@@' REPORT-CLOSURE.md -> lines 149-150 hunk headers for blazor-wasm/architecture only
grep -n '^--- |^+++ |^diff ' REPORT-CLOSURE.md -> exit 1 (no unified-diff headers found)
grep final inserted text -> lines 68 (blazor bullet), 90 (arch item 7), 122 (api Error codes heading) quoted
du -sb /tmp/opencode/skill-backups-preclosure = 37238 bytes (44K, 3 SKILL.md files)
```

Decision: condition (b) is only partially met. REPORT-CLOSURE §Diffs summary (lines 141–151) quotes hunk identifiers/line counts and the final inserted rule text, but it does not quote a full unified diff, and the replaced (deleted) lines of the `dotnet-api-endpoints` hunks are not quoted (checked: old store-scoped row and old RequireStore paragraph grep exit 1). Under preservation-first ("when in doubt, keep"; brief: if either condition unmet, keep backups), the backups are KEPT. Cost is 37238 bytes. Revisit only if a full backup-vs-final diff is quoted in REPORT-CLOSURE.md.

## Step 5 — AFTER inventory + freed

- AFTER total (pre-log, manifest present): `du -sh` = 170M; `du -sb` = 158632927 bytes.
- AFTER `runs/`: `du -sb` = 143644300 bytes (`du -sh` 151M).
- Freed (post-manifest pre-deletion 5321681057 − AFTER 158632927) = 5163048130 bytes for scratch. Per-category scratch freed (measured pre-deletion, `du -sb`): CAT1_work 5161934473, CAT4_changed_gated 1113657, CAT2 standalone 0, CAT3 standalone 0; CAT1+CAT4 = 5163048130 bytes, which matches the post-manifest→AFTER scratch difference exactly.
- Freed (Step 1 baseline 5321632096 − AFTER 158632927) = 5162999169 bytes for scratch. The 48961-byte difference between the two freed totals is exactly the manifest file created during this job and kept in scratch (5321681057 − 5321632096 = 48961). Both numbers are stated plainly; neither is reconciled by estimate.
- Repo freed outside scratch: CAT5 `__pycache__` 27709 bytes. Backups freed: 0 (kept).

### AFTER top-level children (`du -sb`, ascending)

```text
0	/tmp/opencode/skill-evals/v3-newer-skills.txt
0	/tmp/opencode/skill-evals/v3-mismatch-list.txt
0	/tmp/opencode/skill-evals/probe2.bin
0	/tmp/opencode/skill-evals/empty-config
16	/tmp/opencode/skill-evals/v3final-ts.txt
16	/tmp/opencode/skill-evals/v2-newts.txt
22	/tmp/opencode/skill-evals/final-ts.txt
67	/tmp/opencode/skill-evals/rescue-backup-latest.txt
111	/tmp/opencode/skill-evals/probe-20261216T104127
1173	/tmp/opencode/skill-evals/model-flow.log
1504	/tmp/opencode/skill-evals/banner-unit
2158	/tmp/opencode/skill-evals/reconstruct_v1_compat.py
2364	/tmp/opencode/skill-evals/rescue-quota-clean-20261216.log
3654	/tmp/opencode/skill-evals/v1-compat-report.log
7509	/tmp/opencode/skill-evals/rewrite.py
13994	/tmp/opencode/skill-evals/rewrite2.py
16961	/tmp/opencode/skill-evals/rescue-fixtures-blazor-results.json
19597	/tmp/opencode/skill-evals/rescue-backup-20261216T135802
20027	/tmp/opencode/skill-evals/fixture-staging-v3ef-results-r1.json
23232	/tmp/opencode/skill-evals/final-fixture-arch-results.json
23933	/tmp/opencode/skill-evals/fixture-staging-v3ef-results.json
24251	/tmp/opencode/skill-evals/final-fixture-api-results.json
24410	/tmp/opencode/skill-evals/fixcheck-t2b
24650	/tmp/opencode/skill-evals/rescue-fixtures-efcore-results.json
24650	/tmp/opencode/skill-evals/fixture-staging-v3ef-results-r2.json
32150	/tmp/opencode/skill-evals/final-fixture-api
42350	/tmp/opencode/skill-evals/fixtures-v3-staging-testing
46062	/tmp/opencode/skill-evals/fixcheck-t4
46198	/tmp/opencode/skill-evals/fixcheck-t3
46366	/tmp/opencode/skill-evals/fixcheck-t3b
47334	/tmp/opencode/skill-evals/fixcheck-t2
47947	/tmp/opencode/skill-evals/fixcheck-t4b
48961	/tmp/opencode/skill-evals/cleanup-manifest-20261216T150150.txt
56401	/tmp/opencode/skill-evals/d2-fixture-api
59113	/tmp/opencode/skill-evals/fixcheck-t1
70259	/tmp/opencode/skill-evals/fixture-staging-testing-orig
72584	/tmp/opencode/skill-evals/fixcheck-testing-try2
72793	/tmp/opencode/skill-evals/fixcheck-testing-try3
74177	/tmp/opencode/skill-evals/d2-fixture-arch
81563	/tmp/opencode/skill-evals/rescue-fixtures-efcore
128551	/tmp/opencode/skill-evals/rescue-fixtures-blazor
141038	/tmp/opencode/skill-evals/fixcheck-testing-try1
151961	/tmp/opencode/skill-evals/fixcheck-efblazor
154236	/tmp/opencode/skill-evals/fixcheck-efblazor2
169708	/tmp/opencode/skill-evals/regrade-testing
177403	/tmp/opencode/skill-evals/verify-ce
191521	/tmp/opencode/skill-evals/final-fixture-arch
261320	/tmp/opencode/skill-evals/fixcheck-archapi-try1
267355	/tmp/opencode/skill-evals/fixcheck-archapi-try2
271154	/tmp/opencode/skill-evals/fixcheck-archapi-try3
272096	/tmp/opencode/skill-evals/regrade-efcore
300139	/tmp/opencode/skill-evals/verify-a1e
307193	/tmp/opencode/skill-evals/verify-v3e
559722	/tmp/opencode/skill-evals/model-flow
576226	/tmp/opencode/skill-evals/model-flow-out
1885534	/tmp/opencode/skill-evals/v1-compat-reconstructed
1944820	/tmp/opencode/skill-evals/v1-compat-afterfix
1944820	/tmp/opencode/skill-evals/v1-compat
1963806	/tmp/opencode/skill-evals/v1-compat-report
2241467	/tmp/opencode/skill-evals/verify-e
143644300	/tmp/opencode/skill-evals/runs
```

### AFTER per-batch (`runs/*`, `du -sb`, ascending)

```text
227	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run008.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run003.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run004.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run005.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run006.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run003.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run004.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run005.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run006.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run001.log
237	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run002.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run001.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run002.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run001.log
253	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run002.log
377	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run003.log
377	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run004.log
378	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run007.log
378	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1-run008.log
534	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2-run007.log
670	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run005.log
879	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run005-retry1.log
879	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3-run006.log
6046	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try2-failed-run005
28211	/tmp/opencode/skill-evals/runs/v3final-baseline
32479	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try2-failed-run006
34571	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try1-failed-run007
83349	/tmp/opencode/skill-evals/runs/v2max-treat-efcore
129766	/tmp/opencode/skill-evals/runs/v2max-cal-testing-try3
149113	/tmp/opencode/skill-evals/runs/closure-treat-arch-stock
222888	/tmp/opencode/skill-evals/runs/v3cal-testing-try1
245034	/tmp/opencode/skill-evals/runs/v2max-final-baseline
254403	/tmp/opencode/skill-evals/runs/closure-treat-api
257773	/tmp/opencode/skill-evals/runs/v3cal-testing-try2
261840	/tmp/opencode/skill-evals/runs/v2max-cal-testing-try1
294075	/tmp/opencode/skill-evals/runs/v3final-fixtures
312054	/tmp/opencode/skill-evals/runs/v2max-cal-testing-try2
356157	/tmp/opencode/skill-evals/runs/v3rescue-cal-efcore
402482	/tmp/opencode/skill-evals/runs/v3rescue-cal-blazor
404344	/tmp/opencode/skill-evals/runs/v3cal-blazor-try3
419445	/tmp/opencode/skill-evals/runs/v2max-treat-archapi
528555	/tmp/opencode/skill-evals/runs/v3closure-final-baseline
534273	/tmp/opencode/skill-evals/runs/closure-treat-blazor
545899	/tmp/opencode/skill-evals/runs/v3treat-blazor
577553	/tmp/opencode/skill-evals/runs/v3cal-testing-try3
644800	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try3
719001	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try2
750753	/tmp/opencode/skill-evals/runs/v3cal-blazor-try2
883674	/tmp/opencode/skill-evals/runs/v2max-cal-archapi-try1
883822	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try1
1031256	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try2
1432226	/tmp/opencode/skill-evals/runs/v3cal-blazor-try1
2254472	/tmp/opencode/skill-evals/runs/v3cal-efcore-try2
21654738	/tmp/opencode/skill-evals/runs/v3cal-efcore-try3
40417886	/tmp/opencode/skill-evals/runs/v2max-cal-efblazor-try3
66883281	/tmp/opencode/skill-evals/runs/v3cal-efcore-try1
```

### AFTER repo split (unchanged expected — confirmed)

```text
5361615	evals/skills/results (5.7M)
222586	evals/skills/tasks (260K)
146983	evals/skills/fixtures (704K)
404202	evals/skills/fixtures-v2 (804K)
231028	evals/skills/fixtures-v3 (472K)
17104	evals/skills/run.sh ; 19539 grader.py ; 43483 merge_results.py ; 17323 README.md
evals/skills/__pycache__: absent (removed, CAT5)
37238	/tmp/opencode/skill-backups-preclosure (kept)
```

### File counts AFTER

```text
work: 0 (BEFORE 6) ; bin: 0 (66) ; obj: 0 (30)
home: 0 (6) ; .cache: 0 (6) — all zero are listed-kept-by-deletion, not kept-unknown
changed total: 262 (BEFORE 294 = 262 kept: 87 strict not-in-tree + 175 non-strict/other)
changed strict runs grader-input: 87 (BEFORE 119; 32 gated deleted, 87 kept not-in-tree)
```

Post-deletion recreation note: after CAT1 deletion, leftover MSBuild/VBCSCompiler node-reuse workers started during the closure runs (still alive, `HOME`/`PWD` inside the deleted `work/` trees, e.g. PID 477172 `HOME=/tmp/opencode/skill-evals/runs/closure-treat-api/work/dotnet-api-endpoints--v2-create-product-problemdetails--treatment/home`) recreated empty telemetry directories under `closure-treat-api/work/.../home/.dotnet/TelemetryStorageService/` (6 entries, 0 files, `du -sb` 0 bytes, scratch total unchanged at 158632927). That empty CAT1 tree was re-deleted (`rm -rf`, exit 0; counts back to work 0 / home 0). The workers were not killed — process management is outside this brief's allowed deletions — so empty telemetry dirs may reappear while they live; at 0 bytes/files they do not affect any total or evidence count above.

## KEPT inventory

### Repo evidence (never touched except CAT5)

- `evals/skills/results/` 4 trees (5361615 bytes), `tasks/` (222586), `fixtures/` (146983), `fixtures-v2/` (404202), `fixtures-v3/` (231028), harness `run.sh`/`grader.py`/`merge_results.py`/`README.md` — all byte-identical sizes BEFORE/AFTER (see splits above).
- `docs/research/skill-evals/REPORT*.md` (5 reports) and `.opencode/skills/**` — untouched (spot-checks in Step 6).
- This log is the only repo addition, under the already-untracked `docs/research/` tree.

### Small scratch evidence (kept-by-KEEP-rule, counts BEFORE = AFTER)

```text
runs maxdepth2 results.json: BEFORE 28 -> AFTER 28
runs any-depth results.json: BEFORE 31 -> AFTER 31
scratch anywhere results.json: BEFORE 53 -> AFTER 53
key.json: BEFORE 43 -> AFTER 43 ; model.txt: BEFORE 35 -> AFTER 35
runs transcript.txt: BEFORE 140 -> AFTER 140 ; runs stderr.txt: BEFORE 140 -> AFTER 140
anywhere transcript.txt: BEFORE 442 -> AFTER 442 ; anywhere stderr.txt: BEFORE 444 -> AFTER 444
Plus: grader-input diff.patch/transcript/stderr/exit_code/duration files, key-fragments/, batch logs at runs/ level, top-level *.json/*.log/*.txt evidence files — all kept.
Manifest kept: /tmp/opencode/skill-evals/cleanup-manifest-20261216T150150.txt (48961 bytes).
Backups kept: /tmp/opencode/skill-backups-preclosure (37238 bytes, CAT6 decision above) — classified kept-by-decision, not kept-unknown.
```

### Kept-unknown (attributable to no deletable category; explicit list)

Sweep command was quoted in Step 2. Kept-unknown falls in these groups (every top-level item except `runs/` and the manifest is in group U1; every `changed/` outside the strict pattern is in U2/U3; batch level-2 dirs other than `work/`/`grader-input` gated changed are in U4):

- U1 top-level scratch items (59 pre-existing): `banner-unit`, `d2-fixture-api`, `d2-fixture-arch`, `empty-config`, `final-fixture-api`, `final-fixture-api-results.json`, `final-fixture-arch`, `final-fixture-arch-results.json`, `final-ts.txt`, `fixcheck-archapi-try1/2/3`, `fixcheck-efblazor`, `fixcheck-efblazor2`, `fixcheck-t1`, `fixcheck-t2`, `fixcheck-t2b`, `fixcheck-t3`, `fixcheck-t3b`, `fixcheck-t4`, `fixcheck-t4b`, `fixcheck-testing-try1/2/3`, `fixture-staging-testing-orig`, `fixture-staging-v3ef-results.json`, `fixture-staging-v3ef-results-r1.json`, `fixture-staging-v3ef-results-r2.json`, `fixtures-v3-staging-testing`, `model-flow`, `model-flow-out`, `model-flow.log`, `probe-20261216T104127`, `probe2.bin`, `reconstruct_v1_compat.py`, `regrade-efcore`, `regrade-testing`, `rescue-backup-20261216T135802`, `rescue-backup-latest.txt`, `rescue-fixtures-blazor`, `rescue-fixtures-blazor-results.json`, `rescue-fixtures-efcore`, `rescue-fixtures-efcore-results.json`, `rescue-quota-clean-20261216.log`, `rewrite.py`, `rewrite2.py`, `v1-compat`, `v1-compat-afterfix`, `v1-compat-reconstructed`, `v1-compat-report`, `v1-compat-report.log`, `v2-newts.txt`, `v3-mismatch-list.txt`, `v3-newer-skills.txt`, `v3final-ts.txt`, `verify-a1e`, `verify-ce`, `verify-e`, `verify-v3e`. Reason: no CAT1–CAT3 standalone match (bin/obj/home/.cache outside work = 0, checked), and their internal `changed/` copies are not strict CAT4 pattern. Sizes AFTER are in the AFTER top-level table (0 to 2241467 bytes each; `verify-e` largest).
- U2 non-strict `changed/` under `runs/` (17): `v2max-cal-efblazor-try3/failed-run005-diskquota/changed`, `v2max-treat-efcore/fixture-staging/.../changed` (4), `v3final-fixtures/.../changed` (12). Reason: not `runs/<batch>/grader-input/<neutral>/changed` strict pattern; preservation-first keep.
- U3 `changed/` outside `runs/` (158): by top dir — v1-compat-reconstructed 24, verify-v3e 12, verify-a1e 8, verify-e 8, model-flow 8, fixcheck-archapi-try1/2/3 8 each, fixcheck-efblazor/efblazor2 8 each, d2-fixture-api 4, final-fixture-api 4, final-fixture-arch 4, fixcheck-testing-try1/2/3 4 each, fixtures-v3-staging-testing 4, rescue-fixtures-blazor 4, rescue-fixtures-efcore 4, d2-fixture-arch 2, fixcheck-t1/t2/t2b/t3/t3b/t4/t4b 2 each, fixture-staging-testing-orig 2, regrade-efcore 2, regrade-testing 2. (158 = 175 other − 17 under runs.) Full paths are in the manifest OTHERCHANGED section. Reason: outside strict CAT4 scope; keep.
- U4 batch level-2 dirs that are not deletable: `grader-input-run005`/`run006`/`run007` failed-batch dirs, `failed-run005-diskquota`, `v2max-treat-efcore/fixture-staging`, `v3final-fixtures/{blazor-wasm,dotnet-testing,efcore-data-access}`, and all `key-fragments/` dirs. Reason: small evidence or non-strict grader-input shapes; keep.
- U5 stray files at `runs/` level: 23 `v2max-cal-efblazor-try*-run*.log` launch logs (227–879 bytes each). Reason: launch-log evidence, keep-by-rule (listed here because they sit at batch level, not inside a batch dir).

No other kept-unknown remains: every remaining scratch path is either U1–U5 above, small evidence kept-by-rule, the manifest, or a gated-kept strict `changed/` (87, Step 3).

## Step 6 — Verification AFTER (all commands run, outputs quoted)

```bash
bash scripts/verify-skills.sh
```

```text
PASS: blazor-wasm
PASS: dotnet-api-endpoints
PASS: dotnet-architecture
PASS: dotnet-performance
PASS: dotnet-quality-gates
PASS: dotnet-testing
PASS: efcore-data-access
PASS: skill-authoring
PASS: 8 FAIL: 0
exit: 0
```

```bash
for f in evals/skills/results/*/runs.json evals/skills/results/*/summary.json; do python3 -m json.tool "$f" > /dev/null; echo "$f exit:$?"; done
```

```text
evals/skills/results/20261215T135312/runs.json exit:0
evals/skills/results/20261215T135312/summary.json exit:0
evals/skills/results/20261216T124939/runs.json exit:0
evals/skills/results/20261216T124939/summary.json exit:0
evals/skills/results/20261216T134954/runs.json exit:0
evals/skills/results/20261216T134954/summary.json exit:0
evals/skills/results/20261216T145640/runs.json exit:0
evals/skills/results/20261216T145640/summary.json exit:0
8 files, all exit 0.
```

```bash
ls evals/skills/results/
```

```text
20261215T135312
20261216T124939
20261216T134954
20261216T145640
exit: 0 (4 trees: 20261215T135312, 20261216T124939, 20261216T134954, 20261216T145640)
```

Report spot-checks (`test -f` each):

```text
EXISTS docs/research/skill-evals/REPORT-CLOSURE.md
EXISTS docs/research/skill-evals/REPORT-V3.md
EXISTS docs/research/skill-evals/REPORT-V3-RESCUE.md
EXISTS docs/research/skill-evals/REPORT.md
EXISTS docs/research/skill-evals/REPORT-V2.md
```

```bash
bash evals/skills/run.sh --help
```

```text
Usage:
  bash evals/skills/run.sh --help
  bash evals/skills/run.sh --dry-run --task <task-id> --arm baseline|treatment --model <provider/model#variant> [--neutral-id run-001] [--batch <id>] [--source <repo>] [--out-root <dir>]
  bash evals/skills/run.sh --task <task-id> --arm baseline|treatment --model <provider/model#variant> [--neutral-id run-001] [--batch <id>] [--source <repo>] [--out-root <dir>]
  bash evals/skills/run.sh --all --arm baseline|treatment --jobs <n> --model <provider/model#variant> [--batch <id>] [--source <repo>] [--out-root <dir>]

... (full help text omitted here; run completed) exit: 0
```

```bash
git status --porcelain
```

```text
?? .opencode/
?? AGENTS.md
?? docs/research/
?? evals/
?? scripts/verify-skills.sh
exit: 0
Shape unchanged from BEFORE: same 5 pre-existing untracked entries (.opencode/, AGENTS.md, docs/research/, evals/, scripts/verify-skills.sh). This log lives under already-untracked docs/research/, and __pycache__ removal is under already-untracked evals/, so the porcelain shape does not change.
```

Evidence-count comparison (BEFORE Step 1 -> AFTER Step 6): runs maxdepth2 `results.json` 28->28, runs any-depth 31->31, scratch anywhere 53->53, `key.json` 43->43, `model.txt` 35->35, runs transcripts 140->140, runs stderr 140->140. No anchor evidence orphaned: every pre-existing `runs/*/results.json` still exists (verified by count and by the per-batch AFTER table: all 28 batch dirs retain their `results.json` alongside `key.json`/`grader-input` evidence files except gated `changed/` subdirs).

## Summary

- Scratch BEFORE (Step 1) 5321632096 bytes -> AFTER 158632927 bytes; freed vs Step 1 = 5162999169 bytes; freed post-manifest->AFTER = 5163048130 bytes = CAT1 5161934473 + CAT4 1113657 exactly (difference is the 48961-byte manifest, kept).
- Deleted: CAT1 work 6 dirs (5161934473 B), CAT2 bin/obj standalone 0, CAT3 home/.cache standalone 0 (66 bin/obj + 6 home + 6 .cache removed inside CAT1), CAT4 gated changed 32 dirs (1113657 B), CAT5 __pycache__ 1 dir (27709 B, repo). Backups KEPT (37238 B, gate (b) partially met).
- Kept strict changed: 87 not-in-tree. Kept-unknown: U1–U5 above (175 non-strict/other changed + top-level staging/fixcheck/verify/v1-compat/probe/model-flow items + stray logs).
- Verification: verify-skills exit 0 (8 PASS), json.tool 8/8 exit 0, 4 results trees present, 5/5 reports exist, run.sh --help exit 0 (summary above), git status shape unchanged (5 untracked), evidence counts BEFORE=AFTER.

