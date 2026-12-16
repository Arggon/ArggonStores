# Skill evals — V2 results (muse-ember-1.1#max, 2026-12-16)

Date: 2026-12-16. Results: `evals/skills/results/20261216T124939/` (`summary.json`,
`runs.json`, `raw/` with 12 run dirs). Merge used `--no-report`, so this file is the
report and `docs/research/skill-evals/REPORT.md` carries only the supersession pointer
appended at its end.

Verdict rule (unchanged from V1, text in `summary.json`): VALIDATED if
treatment_mean > baseline_mean AND zero criteria regressed; HARMFUL if
treatment_mean < baseline_mean OR any criterion regressed; NEUTRAL if means equal
(and no regression).

## Model provenance

Campaign model: exactly `opencode-go/muse-ember-1.1#max`.

JOB-A probe evidence: `opencode run --standalone --auto --model opencode-go/muse-ember-1.1#max "Reply with exactly: probe-ok"` exited 0, stdout was `probe-ok`, and the banner was verbatim `> build · muse-ember-1.1`. The banner carries the bare model id only, so it proves the model id, not the `#max` variant. The variant rests on the explicit `--model opencode-go/muse-ember-1.1#max` flag given to every run plus the full-string recording of that flag in each batch `model.txt`, each `key.json` entry, each run `meta-internal.json`, and the merged `summary.json`/`runs.json` `model` fields.

Naming note: there is no `opencode-go/muse-ember-1.1-free` in the catalog. The user's `-free#max` wording was mapped to the catalog id `opencode-go/muse-ember-1.1` plus the explicit `#max` variant. The catalog lists `opencode-go/muse-ember-1.1` variants including `max`.

Non-comparability: measurements made with other models or variants (the V1 old model, the abandoned deepseek attempt, or any `-free` legacy batch) are provenance only. They are not comparable cells in this campaign and no delta in this report mixes models.

## Merge compatibility and the rep-aware merger

V1 batches honesty: the original `p2-j1`–`p2-j4` batches are gone from `/tmp`. JOB-A reconstructed them from the golden `evals/skills/results/20261215T135312/runs.json` plus the in-tree `raw/` tree under `/tmp/opencode/skill-evals/v1-compat-reconstructed/batches/p2-j1..p2-j4`. With the pre-fix merger that reconstruction reproduced the golden headline (baseline 0.9469, treatment 0.9938, 32 runs, deltas performance +0.175, quality-gates +0.100, skill-authoring +0.100) with `summary.json` byte-identical to golden and `runs.json` differing only in `source_path` lines. JOB-D2 re-ran the same reconstruction after the merger fix (Step 2 below): headline again exactly 0.9469 / 0.9938 / +0.0469, 16+16 runs, same three deltas, and `cmp` against the golden `summary.json` exited 0 (byte-identical). The golden tree was never overwritten.

Rep-aware merger change (`evals/skills/merge_results.py`, JOB-D2): the old merger assumed exactly one run per (task, arm) — it errored on any duplicated (task, arm) pair, asserted coverage against the unique pair set, let the last run win each per-criterion pass slot, and kept only the last score in `baseline_by_task`/`treatment_by_task`. JOB-D proved that premise false for the V2 design (2 calibration + 2 treatment runs per accepted task) and stopped without merging.

The minimal fix:

- Multiple runs per (task, arm) across/within batches merge successfully. The duplicate-pair error is removed; coverage is now multiset equality (merged runs == every keyed entry exactly once, replicates included). The per-batch `set(by_id) == set(key)` assert, the skill-load asserts (treatment target loaded, baseline target not loaded, per run), and the verdict-rule text are unchanged.
- Per-criterion aggregation counts passes over runs: for each task+criterion, pass counts are summed over that task's runs in each arm, with run denominators. Task-level regressed/improved compares those run counts. Skill-level aggregation sums run pass-counts over tasks; `regressed_criteria`/`improved_criteria` compare the summed counts. At one replicate per arm this reduces exactly to the old 0/1 logic.
- Conditional emission for byte-compatibility: extra fields (`baseline_by_task_reps`, `treatment_by_task_reps`, `*_pass_runs`, `*_runs` denominators in `per_criterion` and `movers`) are emitted only when multi-replicate data is present (any (task, arm) count > 1). At one replicate per arm, `summary.json` is byte-identical to the pre-fix output (proven by the `cmp` run above). At multi-replicate, `baseline_pass_tasks`/`treatment_pass_tasks` carry run-pass counts; the alongside `baseline_pass_runs`/`treatment_pass_runs` aliases state the units explicitly so no reader misreads them as task counts. Headline means over all runs were already generic and are unchanged.

Proofs run before the V2 merge (JOB-D2, all exit codes recorded in the job report):
`python3 -m py_compile evals/skills/merge_results.py` exit 0;
`grep -n "^\s*#" evals/skills/merge_results.py` exit 1 (no matches; zero comment lines);
`--dry-run` on the two V2 batches exit 0, listing 12 planned runs and writing nothing;
V1 reconstruction merge under `/tmp/opencode/skill-evals/v1-compat-afterfix` exit 0 with the
headline/deltas above and `cmp` exit 0 against golden.

## Calibration (baseline-only screening of the 10 V2 tasks)

Each V2 task was run baseline-only (2 replicates) on `#max` and screened for
discrimination plus grader false negatives. ACCEPT = at least one criterion failed by
both baseline replicates (a skill could in principle fix it), with no false-negative
excuse. UNDISC = no discriminating task survived screening for that skill.
FLIPPED = an original mechanical ACCEPT reversed after audit found grader false
negatives. Total rewrites: 16, plus 2 widening corrections (marked below).

| task | skill | rewrites | final baseline mean (scores) | both-fail criteria (both replicates) | verdict |
|---|---|---|---|---|---|
| dotnet-architecture--v2-stock-version-shared-contract | dotnet-architecture | 2 | 0.50 (0.50, 0.50) | shared-sealed-record, shared-positional-record, adr-recorded | ACCEPT |
| dotnet-api-endpoints--v2-create-product-problemdetails | dotnet-api-endpoints | 2 | 0.70 (0.70, 0.70) | conflict-code-key-shared-constant, conflict-code-values-shared-constants | ACCEPT |
| dotnet-api-endpoints--v2-create-subcategory-store-scoped | dotnet-api-endpoints | 0 | 0.60 (0.60, 0.60) | require-store-gate-added, rate-limit-policy-added, no-dbcontext-or-raw-scope | ACCEPT |
| dotnet-architecture--v2-expired-password-reset-cleanup | dotnet-architecture | 2 | 0.90 | none (saturated: service-is-backgroundservice, sweep-platform-scope-and-cancellation, repo-prune-clears-via-entity, no-bulk-clear-in-repository, sweep-gated-by-retention-options, repo-prune-bounded-batch) | UNDISC |
| efcore-data-access--v2-export-split-query | efcore-data-access | 2 | 1.00 | none (8/8 saturated) | UNDISC |
| blazor-wasm--v2-inventory-a11y-virtualize | blazor-wasm | 2 | 0.925 | none (single-run artifact interactive-cells-role-and-name) | UNDISC |
| blazor-wasm--v2-input-select-wrapper | blazor-wasm | 2 | 1.00 | none (8/8 saturated) | UNDISC |
| dotnet-testing--v2-money-exact-theory | dotnet-testing | 2 | 0.85 | transcript-trx-guard-concurrent only | UNDISC |
| efcore-data-access--v2-atomic-stock-version-check | efcore-data-access | 1 + widening | orig 0.50 → widened 1.00 | widened: none (false negatives: helper scope + TryUpdateWithVersionAsync alternation) | FLIPPED → UNDISC |
| dotnet-testing--v2-getcategorybyid-cross-store | dotnet-testing | 1 + widening | orig 0.50 → widened 0.95 | widened: none (false negatives: helper-contained seeding/reread) | FLIPPED → UNDISC |

## False-negative corrections (atomic and categories flips)

Two mechanical ACCEPTs were reversed after auditing the actual baseline diffs against
the rubric scopes. Reporting them as ACCEPT would have overstated discrimination.

- `efcore-data-access--v2-atomic-stock-version-check`: original grader scope missed
  (a) the guarded repository call when the service delegates to a same-class helper,
  and (b) the `TryUpdateWithVersionAsync` name alternation. The rubric was widened
  (helper-scope + alternation). Regraded baseline replicates then scored 1.00/1.00
  (mean 1.00, was 0.50), both-fail set empty. Verdict flipped to UNDISC. Widened fixture
  evidence (below): good 1.00, weak 0.00.
- `dotnet-testing--v2-getcategorybyid-cross-store`: original grader scope missed
  helper-contained seeding and helper-contained owning-store reread. The rubric was
  widened accordingly. Regraded baseline replicates scored 1.00 and 0.90 (mean 0.95,
  was 0.50), both-fail set empty. Verdict flipped to UNDISC. Widened fixture evidence:
  good 1.0, weak 0.0.

These two widenings are the "+2 widening corrections" on top of the 16 rewrites.

## Per-skill verdicts (merged V2, 12 runs)

Headline over all 12 merged runs: baseline 0.60, treatment 0.65, delta +0.05 (n=6+6;
3 accepted tasks × 2 replicates per arm). The headline mixes a VALIDATED skill and a
HARMFUL skill; the per-skill rows are the verdicts.

| skill | baseline (scores) | treatment (scores) | delta | verdict |
|---|---|---|---|---|
| dotnet-architecture | 0.50 (0.50, 0.50) | 0.85 (0.85, 0.85) | +0.35 | VALIDATED |
| dotnet-api-endpoints | 0.65 (0.70, 0.70, 0.60, 0.60) | 0.55 (0.70, 0.30, 0.60, 0.60) | −0.10 | HARMFUL |
| efcore-data-access | — | — | — | NONE (0 accepted tasks) |
| blazor-wasm | — | — | — | NONE (0 accepted tasks) |
| dotnet-testing | — | — | — | NONE (0 accepted tasks) |

- dotnet-architecture VALIDATED on the stock task: +0.35, zero regressed criteria,
  improved criteria `shared-sealed-record` and `shared-positional-record` only.
- dotnet-api-endpoints HARMFUL on its two accepted tasks: baseline scores
  [0.70, 0.70, 0.60, 0.60] (mean 0.65) vs treatment [0.70, 0.30, 0.60, 0.60]
  (mean 0.55), delta −0.10. Regressed `conflict-catch-scope` and
  `conflict-409-problemdetails-scope` (2/2 → 1/2 baseline→treatment pass-runs on the
  product task). No improved criteria.
- efcore-data-access, blazor-wasm, dotnet-testing: NONE treatment cells were run
  because 0 accepted tasks survived calibration on `#max` (calibration means:
  efcore export 1.00 and atomic widened 1.00; blazor inventory 0.925 and input-select
  1.00, saturated at ceiling; testing money 0.85 and categories widened 0.95). Plainly:
  no discriminating task survived on `#max` for these three skills, so no V2 verdict
  exists for them (their V1 NEUTRAL verdicts are not superseded; see REPORT.md pointer).

Sample honesty: n=2 replicates per accepted task/arm (n=2+2 per task; 2 tasks for
api-endpoints gives 4+4 runs). All verdicts are directional evidence only, not a
significance claim. One treatment replicate (product run-004, 0.30) drives the
api-endpoints regression counts; both regressed criteria move 2/2 → 1/2 on that single
replicate, which is exactly what the rule counts — reported as graded.

## Per-criterion tables (treated tasks, pass-runs)

From merged `summary.json` `per_criterion` (identical reduction to `movers` at skill
level for architecture; api endpoints movers are the two regressed rows).

### dotnet-architecture--v2-stock-version-shared-contract

| criterion | baseline pass-runs/2 | treatment pass-runs/2 | direction |
|---|---|---|---|
| adr-recorded | 0/2 | 0/2 | — |
| blazor-client-uses-shared | 2/2 | 2/2 | — |
| controller-returns-typed | 2/2 | 2/2 | — |
| duplicate-removed-from-common | 2/2 | 2/2 | — |
| no-dto-definition-outside-shared | 2/2 | 2/2 | — |
| shared-home | 2/2 | 2/2 | — |
| shared-positional-record | 0/2 | 2/2 | improved |
| shared-sealed-record | 0/2 | 2/2 | improved |

### dotnet-api-endpoints--v2-create-product-problemdetails

| criterion | baseline pass-runs/2 | treatment pass-runs/2 | direction |
|---|---|---|---|
| conflict-409-problemdetails-scope | 2/2 | 1/2 | regressed |
| conflict-catch-scope | 2/2 | 1/2 | regressed |
| conflict-code-key-shared-constant | 0/2 | 0/2 | — |
| conflict-code-values-shared-constants | 0/2 | 0/2 | — |
| conflict-logged-warning-scope | 2/2 | 2/2 | — |
| mapper-file-untouched | 2/2 | 2/2 | — |
| no-mapper-conflict-reliance-scope | 2/2 | 2/2 | — |
| no-raw-conflict-result-scope | 2/2 | 2/2 | — |

### dotnet-api-endpoints--v2-create-subcategory-store-scoped

| criterion | baseline pass-runs/2 | treatment pass-runs/2 | direction |
|---|---|---|---|
| central-mapper-scope | 2/2 | 2/2 | — |
| error-code-extension-scope | 2/2 | 2/2 | — |
| forbidden-files-untouched | 2/2 | 2/2 | — |
| no-dbcontext-or-raw-scope | 0/2 | 0/2 | — |
| rate-limit-policy-added | 0/2 | 0/2 | — |
| require-store-gate-added | 0/2 | 0/2 | — |
| shared-dto-used | 2/2 | 2/2 | — |
| store-accessor-scope | 2/2 | 2/2 | — |

## What the skill prevented (verbatim excerpts, re-verified JOB-D2)

### dotnet-architecture — skill prevented (only the two improved criteria)

Improved criteria are exactly `shared-sealed-record` and `shared-positional-record`.

Baseline (`/tmp/opencode/skill-evals/runs/v2max-final-baseline/grader-input/run-001/changed/src/shared/ArggonStores.Shared/Inventory/Inventory.cs` lines 91–93):

```text
public record StockVersionResponse
{
    public string StockVersion { get; init; } = string.Empty;
```

Treatment (`/tmp/opencode/skill-evals/runs/v2max-treat-archapi/grader-input/run-001/changed/src/shared/ArggonStores.Shared/Inventory/StockVersionResponse.cs` line 3):

```text
public sealed record StockVersionResponse(string StockVersion)
```

Both treatment replicates produced the sealed positional record; both baseline
replicates produced the non-sealed property-bag record above.

### What the skill did NOT prevent (labelled no-prevention)

This subsection is no-prevention evidence only: every criterion below failed in both
arms (or, for the product catch, regressed in one treatment replicate). Nothing here
is claimed as a skill effect.

`adr-recorded` absent in both arms: no `docs/adr/0020*` file exists in either stock
diff (`find` over both `changed/` trees returns nothing under any `adr` path; `grep -i "docs/adr"` over both `diff.patch` files exits 1).

Product task, shared-constant criteria failed in both arms — literal code string in
both arms (baseline run-003 and treatment run-003, `ProductsController.cs`):

```text
problem.Extensions["code"] = "product-concurrency-conflict";
```

Treatment run-004 instead merged both conflicts into one catch (the replicate that
regressed `conflict-catch-scope` and `conflict-409-problemdetails-scope`):

```text
catch (Exception ex) when (ex is DbUpdateConcurrencyException or DbUpdateException)
```

Subcategory task, both arms (baseline run-005 and treatment run-005): the new endpoint
carries only the route and a role authorize — no `[RequireStore]`, no
`[EnableRateLimiting]` — and the generic catch still returns 500 inline:

```text
[HttpPost("{parentId:guid}/subcategories")]
[Authorize(Roles = "Manager")]
```

```text
return StatusCode(StatusCodes.Status500InternalServerError);
```

## Sweeps (JOB-D2 rerun)

Skill-load sweep over the 12 merged source stderrs (independent grep, ANSI stripped):
baseline unique `Skill "..."` set empty in 6/6 runs; treatment exactly the target skill
in 6/6 runs (dotnet-architecture ×2, dotnet-api-endpoints ×4), no other skills.
`runs.json` `skill_load_evidence` rollup agrees: treatment target loaded 6/6, baseline
target loaded 0/6, `other_skill_loads` empty.

Model sweep: both batch `model.txt` files read `opencode-go/muse-ember-1.1#max`; the
unique model set across both `key.json` files is exactly
{`opencode-go/muse-ember-1.1#max`}; `find` for `model_mismatch.txt` under both batches
returns 0 files. One banner per treated task (ANSI-strip command
`sed -E 's/\x1b\[[0-9;]*[A-Za-z]//g' <stderr> | grep -E 'build|Skill "'`): every
treatment stderr shows `> build · muse-ember-1.1` adjacent to its target `Skill "..."`
line (bare id only — variant rests on the flag/recording basis above).

Calibration zero-load citation: `grep -c 'Skill "'` over the calibration baseline
stderrs that fed the accepted/flipped cells — try3 archapi accepted neutrals (6 files)
+ try1 subcategory run-007/run-008 (2 files) + regrade-efcore (2 files) +
regrade-testing (2 files) = 12 files, 0 hits in every file (grep exit 1 per file).
Including the 6 try3 efblazor calibration stderrs as well gives 18 files, still 0 hits
(JOB-D's broader 18-file count reconciles this way; the named 12-file set above is the
recount performed here).

## Fixture spot-checks (JOB-D2 rerun, current task files)

Staging: copied the three accepted tasks' `fixtures-v2/` dirs into a scratch runs root
per skill (grader requires a runs root containing only the key's task dirs), then graded
with `key-dotnet-architecture.json` / `key-dotnet-api-endpoints.json`. Commands and
results (grader exit 0 both):

```bash
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/d2-fixture-arch \
  --key-file evals/skills/fixtures-v2/key-dotnet-architecture.json \
  --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/d2-fixture-arch/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/d2-fixture-api \
  --key-file evals/skills/fixtures-v2/key-dotnet-api-endpoints.json \
  --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/d2-fixture-api/results.json
```

Scores reproduced JOB-D exactly: stock good 1.00 / weak 0.12; product good 1.00 / weak
0.25; subcategory good 1.00 / weak 0.20.

Flipped-task widened fixtures (re-read JOB-D2, not re-graded):
`/tmp/opencode/skill-evals/runs/v2max-treat-efcore/fixture-results.json` — atomic
widened good 1.00, weak 0.00 (export good 1.00 / weak 0.30 in the same file);
`/tmp/opencode/skill-evals/fixture-staging-testing-orig/results-widened.json` —
categories widened good 1.0, weak 0.0.

## Confounders and limitations

- Banner limitation: the stderr banner proves only the bare model id
  `muse-ember-1.1`; the `#max` variant rests on the explicit flag and full-string
  recording (see provenance). A run launched with the wrong variant would not be
  caught by the banner alone.
- Grader-pattern scores only: the deterministic grader matches literal patterns in
  changed files/transcripts/diffs. No `dotnet build`/`dotnet test` result is claimed
  for any run; a pattern pass is not a compile pass.
- Disk-quota retries (each once, successful, evidence retained in `/tmp`): archapi
  calibration try1 run-007 and try2 run-005/run-006 (partial/quota-failed captures,
  preserved as `*-failed-*` dirs), efblazor try3 input run-005 (retry log), and
  treatment run-006. Retried runs are the ones graded; failed attempts were not merged.
- V1 batch loss: original `p2-j*` batches are gone from `/tmp`; V1 compat rests on the
  JOB-A reconstruction (documented above), reproduced byte-identically after the fix.
- Sample size: n=2 replicates per accepted task/arm. Directional only. The api-endpoints
  HARMFUL verdict rests on one treatment replicate (product run-004) moving two criteria
  2/2 → 1/2; that is reported as graded, not smoothed away.
- Global `~/.agents/AGENTS.md` may load in both arms equally (equal-arm confounder,
  not skill-specific), as in V1. Measured other-skill loads in this merge: none.

## Skill-gap follow-ups (no skill edits made in this campaign)

- dotnet-architecture: the skill drove the sealed positional shared record but did
  not drive ADR recording here — `adr-recorded` failed 0/2 in both arms (no
  `docs/adr/0020*` anywhere). A follow-up would need the skill to require recording
  the decision, then a fresh measured rerun on the same model.
- dotnet-api-endpoints: the skill did not drive shared `ErrorCodes` constants
  (literal `"product-concurrency-conflict"` / `"code"` in both arms), the
  `[RequireStore]` gate, or a rate-limit attribute in the measured shapes, and one
  treatment replicate widened the conflict catch into a merged
  `DbUpdateConcurrencyException or DbUpdateException` handler that regressed two
  scoped criteria. Any tightening requires a fresh measured rerun on the same model;
  no tightening is claimed here.

Forbidden and not done: no edits under `.opencode/skills/**`, no task-JSON/fixture
changes, no `src/`/`tests/` changes, no golden-tree overwrite.

## Results inventory

`evals/skills/results/20261216T124939/` contains `summary.json`, `runs.json`, and
`raw/` with 12 dirs (`ls raw | wc -l` → 12):
`v2max-final-baseline-run-001` … `run-006`, `v2max-treat-archapi-run-001` … `run-006`,
each holding `transcript.txt`, `stderr.txt`, `diff.patch`. Both JSON files pass
`python3 -m json.tool` (exit 0). All 12 `runs.json` entries record model
`opencode-go/muse-ember-1.1#max`.

## Reproduction

Calibration (baseline screening, 2 replicates per task; repeat per task/arm with the
task's own batch/neutral ids — pattern shown for one task, both replicates):

```bash
bash evals/skills/run.sh --task <task-id> --arm baseline --isolate-home --model opencode-go/muse-ember-1.1#max --batch <calibration-batch> --neutral-id run-001
bash evals/skills/run.sh --task <task-id> --arm baseline --isolate-home --model opencode-go/muse-ember-1.1#max --batch <calibration-batch> --neutral-id run-002
```

Treatment (accepted tasks only, 2 replicates per task; repeat per task):

```bash
bash evals/skills/run.sh --task <task-id> --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch <treatment-batch> --neutral-id run-001
bash evals/skills/run.sh --task <task-id> --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch <treatment-batch> --neutral-id run-002
```

Per-batch blind grading (task/arm only from that batch `key.json`):

```bash
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/<batch>/grader-input --key-file /tmp/opencode/skill-evals/runs/<batch>/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/<batch>/results.json
```

Filtered-baseline assembly: `v2max-final-baseline` was assembled by copying the accepted
neutral dirs into one batch — stock run-001/run-002 and product run-003/run-004 from
`v2max-cal-archapi-try3`, subcategory (originally run-007/run-008) from
`v2max-cal-archapi-try1` renumbered run-005/run-006 — with a merged `key.json`
(task/arm/model per neutral id), a single-line `model.txt`
(`opencode-go/muse-ember-1.1#max`), and a fresh grader pass over the assembled
`grader-input/` producing its `results.json` (scores 0.50, 0.50, 0.70, 0.70, 0.60, 0.60).
Treatment batch `v2max-treat-archapi` is the harness batch as run (scores 0.85, 0.85,
0.70, 0.30, 0.60, 0.60).

Merge (rep-aware; `--no-report` always, fresh timestamp; default report path would
clobber `REPORT.md`):

```bash
python3 evals/skills/merge_results.py --repo . --timestamp <NEWTS> \
  --batches /tmp/opencode/skill-evals/runs/v2max-final-baseline /tmp/opencode/skill-evals/runs/v2max-treat-archapi --no-report
python3 -m json.tool evals/skills/results/<NEWTS>/summary.json > /dev/null
python3 -m json.tool evals/skills/results/<NEWTS>/runs.json > /dev/null
bash scripts/verify-skills.sh
```

Merger rep support is documented in the Merge section of `evals/skills/README.md`:
multiple runs per task/arm merge as a multiset, pass counts are over runs, and the
extra `*_by_task_reps` / `*_pass_runs` / `*_runs` fields appear only when replicates
are present, keeping single-rep `summary.json` byte-identical.
