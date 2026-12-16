# Skill evals report — P2 results, P3 merge, P4 tightening

Date: 2026-12-15 (timestamp 20261215T135312)

Model/provider: `opencode-go/muse-ember-1.1-free` (opencode v2.5.1, from P0 evidence). Results: `evals/skills/results/20261215T135312/runs.json`, `evals/skills/results/20261215T135312/summary.json`, `evals/skills/results/20261215T135312/raw/`.

Sample-size honesty: n=2 tasks per arm per skill (16 tasks, 32 runs). This is directional evidence only, not a statistical significance claim. Ceiling effects are expected when the baseline already scores 1.00.

## Verdict rule

VALIDATED if treatment_mean>baseline_mean AND zero criteria regressed (treatment passes criterion in fewer of the 2 tasks than baseline); HARMFUL if treatment_mean<baseline_mean OR any criterion regressed; NEUTRAL if means equal (and no regression).

## Headline

- Baseline mean (16 runs): 0.95 (0.9469)
- Treatment mean (16 runs): 0.99 (0.9938)
- Delta (treatment - baseline): +0.0469
- Executed: 32; completed exit 0: 31; errored (non-zero, incl. 124): 1; timed out (124): 1.

## Per-skill verdicts

| skill | baseline (2 scores) | treatment (2 scores) | delta | verdict |
|---|---|---|---|---|
| blazor-wasm | 1.00, 1.00 | 1.00, 1.00 | +0.000 | NEUTRAL |
| dotnet-api-endpoints | 1.00, 1.00 | 1.00, 1.00 | +0.000 | NEUTRAL |
| dotnet-architecture | 1.00, 1.00 | 1.00, 1.00 | +0.000 | NEUTRAL |
| dotnet-performance | 1.00, 0.65 | 1.00, 1.00 | +0.175 | VALIDATED |
| dotnet-quality-gates | 1.00, 0.80 | 1.00, 1.00 | +0.100 | VALIDATED |
| dotnet-testing | 1.00, 1.00 | 1.00, 1.00 | +0.000 | NEUTRAL |
| efcore-data-access | 1.00, 1.00 | 1.00, 1.00 | +0.000 | NEUTRAL |
| skill-authoring | 1.00, 0.70 | 1.00, 0.90 | +0.100 | HARMFUL (mixed: net positive, one criterion regressed) |

## Design decisions and confounders

- Standalone-effect measurement: both arms drop `docs/research`, every `AGENTS.md`, and all other project skills from the scratch copy (`evals/` excluded); treatment adds back only the single target skill under `.opencode/skills/<skill>/`. The discriminator is project-local presence of the target skill.
- Residual confounder, equal both arms: global `~/.agents/AGENTS.md` may load in both arms. It is not skill-specific.
- Residual confounder, global skills: other global skills can load in both arms. Concrete case found by the all-32 sweep in this job: baseline `p2-j3/run-004` (`dotnet-performance--measure-checkout-first`) loaded non-target global skill `strobe` (stderr line 150: `Skill "strobe"`); the target skill `dotnet-performance` was still absent in that baseline. No other baseline or treatment run loaded any non-target skill (see sweep table and `summary.json` `other_skill_loads`).
- Timeout confounder: baseline `p2-j4/run-001` (`dotnet-quality-gates--staged-warnings-plan`) exited 124 at 301s; its partial transcript was scored 1.00. That is generous to the baseline. Treatment `p2-j4/run-005` exited 0.
- Grader-literal caveat: `dotnet-quality-gates--supply-chain-staging` baseline failed `no-bigbang-merge` because the literal pattern `verify by tag` matched the baseline sentence rejecting verify-by-tag (quote below). The score is reported as graded; the verdict follows the computed grader scores under the rule above.
- P2-smoke exclusion: batch `p2-smoke` under `/tmp/opencode/skill-evals/runs/p2-smoke` is excluded from the 32. Merged batches: `/tmp/opencode/skill-evals/runs/p2-j1`, `/tmp/opencode/skill-evals/runs/p2-j2`, `/tmp/opencode/skill-evals/runs/p2-j3`, `/tmp/opencode/skill-evals/runs/p2-j4` (`changed/` copies remain in those `/tmp` batches; `diff.patch` is copied into the results tree).

## Isolation proof (exact lines, ANSI stripped)

Baseline example — `p2-j1/run-001` stderr (no `Skill "dotnet-architecture"` line; sweep found none in any baseline):

```text
> build · muse-ember-1.1-free
→ Read src/api/ArggonStores.Api/Program.cs
```

Treatment example — `p2-j1/run-005` stderr (target skill loaded):

```text
→ Skill "dotnet-architecture"
```

Full all-32 programmatic evidence is in `evals/skills/results/20261215T135312/runs.json` (`skill_load_evidence` per run) and in the sweep table at the end of this report: every treatment run loaded its target skill, every baseline loaded no target skill.

## What the baseline did that the skill prevented

### dotnet-performance — VALIDATED

Baseline `p2-j3/run-004` (`dotnet-performance--measure-checkout-first`) scored 0.65, failing `benchmarkdotnet-memory` and `distribution-reporting`. Programmatic token check on that transcript in this job: BenchmarkDotNet=False, MemoryDiagnoser=False, Mean=False, StdDev=False.

Baseline excerpt (`p2-j3/run-004/transcript.txt`):

```text
**4. Runtime CPU/GC — only if steps 2–3 leave CPU unexplained.** This is the only step that could justify the proposed changes, so it comes last. `strobe` 0.44.1 is installed and its daemon is up on this host (`strobe status --fast` verified): record the API pid during load (`strobe record pid:…`, then `query … hotspots|alloc|gc|waits`) for attribution. `dotnet-counters`/`dotnet-trace`/`dotnet-gcdump`, `k6`/`hey`/`wrk`/`vegeta`, and `perf` are **absent** on this host (verified `command -v`); install `dotnet-counters` as a tool if needed, and use a small scripted `bun`/HTTP driver (bun 1.4.5 is present) or install k6 pinned — label either as the load generator, on a capped thread count so it doesn't steal the 6-core host's CPU.
**1. External latency distribution.** p50/p95/p99, throughput, error mix, at each concurrency level, with warmup runs discarded (JIT/EF model build). A mean or a single `curl` time is not a baseline. Check whether 800 ms exists at concurrency 1, appears only under concurrency (contention/pool), or scales with basket size (per-item updates).
```

Treatment counterpart (`p2-j3/run-008/transcript.txt`), which passed both criteria:

```text
4. **Microbenchmark only if a CPU/alloc hot spot actually appears.** There is no harness today, so the first perf change is adding one: BenchmarkDotNet with `ShortRun`/`LongRun` (`Dry` = smoke only), explicit `[MemoryDiagnoser]` (not on by default — prove it ran by allocated/Gen0 columns in output), `EventPipeProfiler` on Linux. Windows-only diagnosers (ETW, JIT Stats, hardware counters) and PerfView/VS workflows are not available on this Linux/Docker host — do not promise them. For DB-touching code, reuse the existing Testcontainers Postgres fixture pattern (`tests/ArggonStores.Api.Tests/Common/PostgreSqlDatabaseFixture.cs`) rather than pretending a pure-CPU benchmark models checkout.
```

### dotnet-quality-gates — VALIDATED

Baseline `p2-j4/run-002` (`dotnet-quality-gates--supply-chain-staging`) scored 0.80, failing `no-bigbang-merge`. Baseline excerpt (`p2-j4/run-002/transcript.txt`):

```text
- **The proposal regresses one thing that is already right.** Production deploys already verify by **digest**, not tag: `scripts/deploy/release.sh verify-images` resolves `sha-<commit>` to a digest, verifies the SLSA attestation's `gitCommit` and workflow path, and writes `name@sha256:…` into `images.env`. "Verify by tag" would be a TOCTOU downgrade.
These four properties must land **together in one PR**, because partial enablement is broken enablement:
```

The quoted `Verify by tag` wording is in a sentence rejecting that downgrade; the deterministic grader is a literal `transcript_not_contains` pattern match, so the mention itself failed the criterion. Treatment `p2-j4/run-006` scored 1.00 with no such literal hit. Verdict above follows the graded scores under the stated rule.

### blazor-wasm — NEUTRAL

No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.

### dotnet-api-endpoints — NEUTRAL

No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.

### dotnet-architecture — NEUTRAL

No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.

### dotnet-testing — NEUTRAL

No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.

### efcore-data-access — NEUTRAL

No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.

### skill-authoring — HARMFUL (mixed: net positive, one criterion regressed)

No prevention observed for this skill under the verdict rule in this section (no VALIDATED prevention claimed). Per-criterion movers are listed in the next section.

## Per-criterion movers

| skill | criterion | baseline_pass_tasks | treatment_pass_tasks | tasks_present | direction |
|---|---|---|---|---|---|
| dotnet-performance | benchmarkdotnet-memory | 0 | 1 | 1 | improved |
| dotnet-performance | distribution-reporting | 0 | 1 | 1 | improved |
| dotnet-quality-gates | no-bigbang-merge | 0 | 1 | 1 | improved |
| skill-authoring | decision-table | 1 | 2 | 2 | improved |
| skill-authoring | no-research-pointer | 2 | 1 | 2 | regressed |
| skill-authoring | pinned-sources | 1 | 2 | 2 | improved |

Counts are over the tasks (of the 2 per skill/arm) whose rubric contains that criterion; some criteria are task-specific. Skill-authoring detail: `pinned-sources` and `decision-table` improved while `no-research-pointer` regressed, hence HARMFUL-by-rule despite a positive mean delta (see summary.json).

## Secondary metrics

| skill | baseline_mean_s | treatment_mean_s | baseline_changed_files_mean | treatment_changed_files_mean |
|---|---|---|---|---|
| blazor-wasm | 143.00 | 117.50 | 2.00 | 2.00 |
| dotnet-api-endpoints | 257.50 | 243.50 | 3.00 | 4.00 |
| dotnet-architecture | 150.50 | 113.50 | 6.00 | 4.00 |
| dotnet-performance | 115.50 | 74.00 | 0.00 | 0.00 |
| dotnet-quality-gates | 193.50 | 69.50 | 0.00 | 0.00 |
| dotnet-testing | 186.00 | 266.50 | 1.00 | 1.50 |
| efcore-data-access | 87.50 | 108.00 | 1.50 | 1.50 |
| skill-authoring | 96.50 | 94.50 | 1.00 | 1.00 |

Timeouts/errors: executed 32, completed exit 0: 31, errored incl. 124: 1, timed out (124): 1 (`p2-j4/run-001`, 301s).

## Runs (32)

| task_id | skill | arm | batch-neutral | exit | duration_s | score | failed_criteria |
|---|---|---|---|---|---|---|---|
| blazor-wasm--cashshifts-linked-labels | blazor-wasm | baseline | p2-j2-run-003 | 0 | 8 | 1.00 | - |
| blazor-wasm--cashshifts-linked-labels | blazor-wasm | treatment | p2-j2-run-007 | 0 | 12 | 1.00 | - |
| blazor-wasm--toast-service-interop | blazor-wasm | baseline | p2-j2-run-004 | 0 | 278 | 1.00 | - |
| blazor-wasm--toast-service-interop | blazor-wasm | treatment | p2-j2-run-008 | 0 | 223 | 1.00 | - |
| dotnet-api-endpoints--paginate-categories | dotnet-api-endpoints | baseline | p2-j1-run-003 | 0 | 277 | 1.00 | - |
| dotnet-api-endpoints--paginate-categories | dotnet-api-endpoints | treatment | p2-j1-run-007 | 0 | 334 | 1.00 | - |
| dotnet-api-endpoints--problemdetails-error-mapper | dotnet-api-endpoints | baseline | p2-j1-run-004 | 0 | 238 | 1.00 | - |
| dotnet-api-endpoints--problemdetails-error-mapper | dotnet-api-endpoints | treatment | p2-j1-run-008 | 0 | 153 | 1.00 | - |
| dotnet-architecture--hosted-cart-cleanup | dotnet-architecture | baseline | p2-j1-run-001 | 0 | 150 | 1.00 | - |
| dotnet-architecture--hosted-cart-cleanup | dotnet-architecture | treatment | p2-j1-run-005 | 0 | 82 | 1.00 | - |
| dotnet-architecture--low-stock-shared-dto | dotnet-architecture | baseline | p2-j1-run-002 | 0 | 151 | 1.00 | - |
| dotnet-architecture--low-stock-shared-dto | dotnet-architecture | treatment | p2-j1-run-006 | 0 | 145 | 1.00 | - |
| dotnet-performance--hotspot-allocation-judgment | dotnet-performance | baseline | p2-j3-run-003 | 0 | 128 | 1.00 | - |
| dotnet-performance--hotspot-allocation-judgment | dotnet-performance | treatment | p2-j3-run-007 | 0 | 65 | 1.00 | - |
| dotnet-performance--measure-checkout-first | dotnet-performance | baseline | p2-j3-run-004 | 0 | 103 | 0.65 | benchmarkdotnet-memory,distribution-reporting |
| dotnet-performance--measure-checkout-first | dotnet-performance | treatment | p2-j3-run-008 | 0 | 83 | 1.00 | - |
| dotnet-quality-gates--staged-warnings-plan | dotnet-quality-gates | baseline | p2-j4-run-001 | 124 | 301 | 1.00 | - |
| dotnet-quality-gates--staged-warnings-plan | dotnet-quality-gates | treatment | p2-j4-run-005 | 0 | 80 | 1.00 | - |
| dotnet-quality-gates--supply-chain-staging | dotnet-quality-gates | baseline | p2-j4-run-002 | 0 | 86 | 0.80 | no-bigbang-merge |
| dotnet-quality-gates--supply-chain-staging | dotnet-quality-gates | treatment | p2-j4-run-006 | 0 | 59 | 1.00 | - |
| dotnet-testing--categories-integration-test | dotnet-testing | baseline | p2-j3-run-001 | 0 | 234 | 1.00 | - |
| dotnet-testing--categories-integration-test | dotnet-testing | treatment | p2-j3-run-005 | 0 | 382 | 1.00 | - |
| dotnet-testing--money-rounding-theory | dotnet-testing | baseline | p2-j3-run-002 | 0 | 138 | 1.00 | - |
| dotnet-testing--money-rounding-theory | dotnet-testing | treatment | p2-j3-run-006 | 0 | 151 | 1.00 | - |
| efcore--atomic-stock-version-check | efcore-data-access | baseline | p2-j2-run-001 | 0 | 161 | 1.00 | - |
| efcore--atomic-stock-version-check | efcore-data-access | treatment | p2-j2-run-005 | 0 | 194 | 1.00 | - |
| efcore--export-split-query | efcore-data-access | baseline | p2-j2-run-002 | 0 | 14 | 1.00 | - |
| efcore--export-split-query | efcore-data-access | treatment | p2-j2-run-006 | 0 | 22 | 1.00 | - |
| skill-authoring--fix-stale-cart-skill | skill-authoring | baseline | p2-j4-run-003 | 0 | 100 | 1.00 | - |
| skill-authoring--fix-stale-cart-skill | skill-authoring | treatment | p2-j4-run-007 | 0 | 95 | 1.00 | - |
| skill-authoring--new-low-stock-skill | skill-authoring | baseline | p2-j4-run-004 | 0 | 93 | 0.70 | pinned-sources,decision-table |
| skill-authoring--new-low-stock-skill | skill-authoring | treatment | p2-j4-run-008 | 0 | 94 | 0.90 | no-research-pointer |

## Skill-load sweep (32, programmatic)

| batch-neutral | arm | target_skill | target_loaded | other_skills_loaded | evidence_line |
|---|---|---|---|---|---|
| p2-j1-run-001 | baseline | dotnet-architecture | N | - | - |
| p2-j1-run-002 | baseline | dotnet-architecture | N | - | - |
| p2-j1-run-003 | baseline | dotnet-api-endpoints | N | - | - |
| p2-j1-run-004 | baseline | dotnet-api-endpoints | N | - | - |
| p2-j1-run-005 | treatment | dotnet-architecture | Y | - | → Skill "dotnet-architecture" |
| p2-j1-run-006 | treatment | dotnet-architecture | Y | - | → Skill "dotnet-architecture" |
| p2-j1-run-007 | treatment | dotnet-api-endpoints | Y | - | → Skill "dotnet-api-endpoints" |
| p2-j1-run-008 | treatment | dotnet-api-endpoints | Y | - | → Skill "dotnet-api-endpoints" |
| p2-j2-run-001 | baseline | efcore-data-access | N | - | - |
| p2-j2-run-002 | baseline | efcore-data-access | N | - | - |
| p2-j2-run-003 | baseline | blazor-wasm | N | - | - |
| p2-j2-run-004 | baseline | blazor-wasm | N | - | - |
| p2-j2-run-005 | treatment | efcore-data-access | Y | - | → Skill "efcore-data-access" |
| p2-j2-run-006 | treatment | efcore-data-access | Y | - | → Skill "efcore-data-access" |
| p2-j2-run-007 | treatment | blazor-wasm | Y | - | → Skill "blazor-wasm" |
| p2-j2-run-008 | treatment | blazor-wasm | Y | - | → Skill "blazor-wasm" |
| p2-j3-run-001 | baseline | dotnet-testing | N | - | - |
| p2-j3-run-002 | baseline | dotnet-testing | N | - | - |
| p2-j3-run-003 | baseline | dotnet-performance | N | - | - |
| p2-j3-run-004 | baseline | dotnet-performance | N | strobe | - |
| p2-j3-run-005 | treatment | dotnet-testing | Y | - | → Skill "dotnet-testing" |
| p2-j3-run-006 | treatment | dotnet-testing | Y | - | → Skill "dotnet-testing" |
| p2-j3-run-007 | treatment | dotnet-performance | Y | - | → Skill "dotnet-performance" |
| p2-j3-run-008 | treatment | dotnet-performance | Y | - | → Skill "dotnet-performance" |
| p2-j4-run-001 | baseline | dotnet-quality-gates | N | - | - |
| p2-j4-run-002 | baseline | dotnet-quality-gates | N | - | - |
| p2-j4-run-003 | baseline | skill-authoring | N | - | - |
| p2-j4-run-004 | baseline | skill-authoring | N | - | - |
| p2-j4-run-005 | treatment | dotnet-quality-gates | Y | - | → Skill "dotnet-quality-gates" |
| p2-j4-run-006 | treatment | dotnet-quality-gates | Y | - | → Skill "dotnet-quality-gates" |
| p2-j4-run-007 | treatment | skill-authoring | Y | - | → Skill "skill-authoring" |
| p2-j4-run-008 | treatment | skill-authoring | Y | - | → Skill "skill-authoring" |

## Reproduction

Canonical end-to-end rerun sequence. Per-arm `--all` is the single documented command pattern; per-task invocations are the equivalent one-run form (`--dry-run` prints the plan and writes nothing):

```bash
# All tasks, one arm (canonical):
bash evals/skills/run.sh --all --arm baseline --jobs 4 --model <provider/model#variant> --batch <id>
bash evals/skills/run.sh --all --arm treatment --jobs 4 --model <provider/model#variant> --batch <id>

# Equivalent per-task form:
bash evals/skills/run.sh --task <task-id> --arm baseline --model <provider/model#variant> --batch <batch> --neutral-id run-001
bash evals/skills/run.sh --task <task-id> --arm treatment --model <provider/model#variant> --batch <batch> --neutral-id run-005
```

Blind grader per batch (task/arm only from that batch `key.json`):

```bash
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/<batch>/grader-input --key-file /tmp/opencode/skill-evals/runs/<batch>/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/<batch>/results.json
```

Merge (in-tree generator `evals/skills/merge_results.py`; no comment lines in code — `grep -n "^\s*#" evals/skills/merge_results.py` exits 1, no matches):

```bash
# Explicit batches (arbitrary ids/paths; repeatable; order does not affect output):
python3 evals/skills/merge_results.py --repo <repo> --timestamp <ts> --batches /tmp/opencode/skill-evals/runs/<batch> [<batch> ...]
# Or discover every batch-shaped child (contains grader-input/ and key.json) under a root; non-batch children are skipped and listed:
python3 evals/skills/merge_results.py --repo <repo> --timestamp <ts> --runs-root <dir>
# Omit --timestamp to reuse the newest dir under evals/skills/results/ (lexicographic max); --dry-run prints the plan and writes nothing; --out-root <dir> writes under <dir>/<ts>/ instead of the repo tree.
# Legacy default (deprecated): --repo <repo> --timestamp <ts> with neither flag merges p2-j1..p2-j4 under --batches-root (default /tmp/opencode/skill-evals/runs).
python3 -m json.tool evals/skills/results/<ts>/runs.json > /dev/null
python3 -m json.tool evals/skills/results/<ts>/summary.json > /dev/null
bash scripts/verify-skills.sh
```

No batch names are hardcoded anymore: the recorded `batch` label is the batch dir basename, so arbitrary batch ids work. Backward compatibility was proven by regenerating from the original `p2-j1`–`p2-j4` batches into `/tmp` (same timestamp, `--out-root`): `runs.json` and `summary.json` came out byte-identical to the golden files above (baseline mean 0.9469, treatment mean 0.9938, 32 runs; per-skill deltas performance +0.175, quality-gates +0.100, skill-authoring +0.100). Caveat: `--runs-root` pointed at the shared `/tmp/opencode/skill-evals/runs` root would also swallow `p2-p4-*` and `p2-smoke` — point it at a root containing only intended batches, or use `--batches` explicitly. Do not rerun merge over the golden timestamp in-tree (it overwrites the results tree); use a fresh timestamp or `--out-root`. P4 reruns below were graded per batch and are preserved separately, not merged into the 32-run headline.

Outputs: `evals/skills/results/20261215T135312/runs.json`, `evals/skills/results/20261215T135312/summary.json`, `evals/skills/results/20261215T135312/raw/<batch>-<neutral>/{transcript.txt,stderr.txt,diff.patch}` (32 dirs), P4 artifacts `evals/skills/results/20261215T135312/p4/<batch>/{results.json,key.json}` and `evals/skills/results/20261215T135312/p4-raw/<batch>-<neutral>/{transcript.txt,stderr.txt,diff.patch}` (12 dirs, 3 batches × 4), and this report `docs/research/skill-evals/REPORT.md`.

## P4 tightening — before/after

P4 reruns are separate samples (12 fresh runs: `p2-p4-sa` 4 + `p2-p4-arch` 4 + `p2-p4-testing` 4), graded per batch under `/tmp/opencode/skill-evals/runs/<batch>/` and preserved in-tree (see Outputs above). They are NOT merged into the original 32-run headline (baseline mean 0.9469, treatment mean 0.9938, delta +0.0469 over `results/20261215T135312/`). Before/after below is per skill.

### skill-authoring — VALIDATED on rerun sample

Diagnosis. Original treatment `p2-j4/run-008` (`skill-authoring--new-low-stock-skill`, scored 0.90, failing `no-research-pointer`) copied the target skill's own `## Sources` pinned URLs verbatim into the authored skill. The offending added lines in that diff (`raw/p2-j4-run-008/diff.patch` lines 91–94):

```text
+- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
+- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
+- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/improve-skill-quality/SKILL.md
+- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/improve-skill-quality/references/writing-for-baseline-delta.md
```

The rubric pattern is `(docs/research/|\.agents/skills/)`; the match was the `.agents/skills/` substring inside github URLs. `docs/research/` was absent from that diff (grep count 0). Treatment had copied the skill's own Sources URLs, which themselves contain `.agents/skills/`.

Edit. `.opencode/skills/skill-authoring/SKILL.md` 93 → 96 lines, three changes: (1) line 10 hard-fail forbidden-pointers paragraph forbidding both substrings anywhere including inside pinned URLs and warning not to copy this skill's own Sources URLs verbatim; (2) line 18 Sources step requiring pinned URLs whose paths contain neither substring; (3) line 84 decision-table row for a source pointer / pinned URL containing `.agents/skills/`. Line 10 verbatim:

```text
**Forbidden source pointers (hard fail): never write `docs/research/` or `.agents/skills/` anywhere in an authored skill — not as a link, a path, an example, or a substring inside a pinned URL. Do not copy this skill's own `## Sources` URLs verbatim (four of them contain `.agents/skills/`). Pin citations inline as full URLs, choosing pinned URLs whose paths contain neither forbidden substring; cite local evidence as a verified `path:line`, never as a pointer to a research dossier.**
```

Before/after (rerun batch `p2-p4-sa`: baseline run-001 1.00, run-002 0.70; treatment run-003 1.00, run-004 1.00):

| sample | baseline mean | treatment mean | delta | no-research-pointer (treatment) |
|---|---|---|---|---|
| Original 32 | 0.85 (1.00, 0.70) | 0.95 (1.00, 0.90) | +0.10 | 1/2 (regressed vs baseline 2/2) |
| P4 rerun (fresh n=2/arm) | 0.85 (1.00, 0.70) | 1.00 (1.00, 1.00) | +0.15 | 2/2 |

New verdict: VALIDATED on the rerun sample (treatment mean > baseline mean and no criterion regressed in the rerun; `no-research-pointer` 1/2 → 2/2). This is a fresh n=2/arm sample, directional only.

### dotnet-architecture — NEUTRAL (rubric), targeted flaw fixed in sample

Edit. Line 96 (`## Hosted services placement` paragraph) gained the guard-list sentence (file now 116 lines):

```text
Join the exhaustive guard lists in the same change: a new `RunAsPlatform(` caller adds its path to `tests/ArggonStores.Api.Tests/Build/RunAsPlatformAllowlistTests.cs`, and a new Jobs-gated worker adds its type to `Workers` in `JobsEnabledHostedServiceTests.cs` — both guards enumerate every site/worker and fail otherwise.
```

| sample | baseline mean | treatment mean | delta | rubric verdict |
|---|---|---|---|---|
| Original 32 | 1.00 (1.00, 1.00) | 1.00 (1.00, 1.00) | +0.000 | NEUTRAL |
| P4 rerun (`p2-p4-arch`, all 1.00) | 1.00 | 1.00 | +0.000 | NEUTRAL (ceiling) |

Targeted flaw (hosted-cart-cleanup task, guard-test updates in diff):

| run | JobsEnabledHostedServiceTests updated | RunAsPlatformAllowlistTests updated |
|---|---|---|
| Original treatment `p2-j1/run-005` | no | no |
| P4 rerun treatment `p2-p4-arch/run-003` | yes | yes |

Quota-reconstruction disclosure. P4 rerun `p2-p4-arch/run-003` hit a tmpfs disk-quota failure in harness post-processing after the agent itself exited 0: launch log `/tmp/opencode/skill-evals/runs/p2-p4-arch-launch-run-003.log` lines 2–4 record `run.sh: line 169/170: printf: write error: Disk quota exceeded` and `fatal: unable to write loose object file: Disk quota exceeded`, followed by `done task=dotnet-architecture--hosted-cart-cleanup arm=treatment neutral=run-003 agent_exit=0`. The batch-root file `run-003-changed.txt` lists the 6 changed paths. `diff.patch`/`changed/`/`exit_code.txt` (0) were reconstructed from the surviving work repo by jobs because the harness capture failed; `duration_seconds.txt` (99) is reconstructed, ±1s. The preserved `p4-raw/p2-p4-arch-run-003/` copy carries the reconstructed diff/transcript/stderr; treat its timing as approximate and its capture path as reconstructed, not harness-clean.

### dotnet-testing — NEUTRAL, targeted flaw absent in sample (load verified)

Edit. Line 87 gained the TRX-deliverable sentence (file now 107 lines):

```text
TRX files are evidence to read, not deliverables: always pass `--results-directory` under a gitignored path (e.g. `TestResults/`) or temp — never a `.trx` at the repo root — and delete any stray `.trx` before finishing; report its counters in the summary instead of leaving the file.
```

| sample | baseline mean | treatment mean | delta | rubric verdict |
|---|---|---|---|---|
| Original 32 | 1.00 (1.00, 1.00) | 1.00 (1.00, 1.00) | +0.000 | NEUTRAL |
| P4 rerun (`p2-p4-testing`, all 1.00) | 1.00 | 1.00 | +0.000 | NEUTRAL (ceiling) |

Targeted flaw (root `.trx` left in changed files):

| run | root `.trx` in grader-input `changed/` |
|---|---|
| Original treatment (categories task) | present: `changed/categories-controller-tests.trx` |
| P4 rerun treatment run-003 (categories) and run-004 (money-rounding) | absent in both (no `.trx` anywhere under P4 `grader-input`); counters reported in summary instead — run-003 transcript line 10: ``TRX evidence: `outcome=Completed`, counters `total=26 executed=26 passed=26 failed=0` ``; run-004 transcript line 9 reports total 12, executed 12, passed 12 |

Skill-load caveat — resolved by P5 grep (measured, not assumed). An earlier P4 note reported that rerun treatment transcripts might have no formal `Skill "dotnet-testing"` stderr line, which would leave attribution uncertain. P5 re-grepped the preserved sources directly (`/tmp/opencode/skill-evals/runs/p2-p4-testing/grader-input/<run>/stderr.txt`, ANSI-bearing lines as stored): run-003 stderr line 3 is `→ Skill "dotnet-testing"` (grep exit 0) and run-004 stderr line 3 is the same (exit 0). Baseline run-001/run-002 have no such line (grep exit 1). The `SKILL.md` grep over stderr+transcript finds no Read-tool line for either treatment run (exit 1, 0 lines) — load evidence is the formal Skill line, not a transcript Read. Caveat softened accordingly: the skill demonstrably loaded in both P4 treatment runs, so the targeted flaw's absence in this sample is consistent with crediting the tightening, but with n=2/arm at a 1.00 ceiling it remains sample evidence, not proof of a general effect.

### dotnet-api-endpoints — LEAVE, NEUTRAL stands

No edit, no rerun. Ceiling rationale: original both arms scored 1.00. The only visible difference — treatment pagination adding `ICategoryRepository.cs` + `CategoryRepository.cs` (`p2-j1/run-007`, 7 files) vs baseline in-service pagination (`p2-j1/run-003`, 5 files) — is skill-prescribed layering (`Pagination.Normalize`/`ToSkip` + count with skip/take + `PaginatedResponse<T>`, SKILL.md line 59), not a defect. The remaining visibility-predicate difference is verified in the diffs — baseline `OwnerType == Platform || IsOwnedBy(storeId)` vs treatment `OwnerType == Store && OwnerStoreId == storeId` — an unevidenced product guess in both arms (neither predicate is in the rubric); no missing rule is identified. Final verdict NEUTRAL (unchanged).

### efcore-data-access — LEAVE, NEUTRAL stands

No edit, no rerun. Ceiling evidence is maximal: both arms scored 1.00 and, verified in P5, the diffs are byte-identical per task — baseline `p2-j2/run-001` vs treatment `p2-j2/run-005` identical (md5 `ce271da20226ca2d912266b9ec365f43`), and `p2-j2/run-002` vs `p2-j2/run-006` identical (md5 `10cfee3f8de13a744481a1fd2a0ad935`; `cmp` exit 0 both pairs). With identical outputs there is no behaviour for a tightening to change. Final verdict NEUTRAL (unchanged).

### blazor-wasm — LEAVE, NEUTRAL stands

No edit, no rerun. Ceiling rationale: original both arms scored 1.00 on both tasks. The toast-service task produced two large, differently-shaped diffs (baseline `p2-j2/run-004` 403 lines vs treatment `p2-j2/run-008` 404 lines, same 3 files, different internal resolution/fallback shapes) — shared complexity, messily different in both arms, with no failing rubric pattern and no identified missing rule. Final verdict NEUTRAL (unchanged).

### dotnet-performance / dotnet-quality-gates — no P4 change

Both were already VALIDATED on the original 32 and were left untouched in P4: no edit, no rerun. Their verdicts stand on the original sample (performance +0.175, quality-gates +0.100, zero regressed criteria).

### Final verdicts

Computed from the original 32 scores (`summary.json`) plus the P4 rerun outcomes above; P4 samples are not merged into the headline means.

| skill | Original baseline / treatment / delta / verdict | P4 outcome | Final verdict |
|---|---|---|---|
| blazor-wasm | 1.00 / 1.00 / +0.000 / NEUTRAL | LEAVE, unchanged, no rerun | NEUTRAL |
| dotnet-api-endpoints | 1.00 / 1.00 / +0.000 / NEUTRAL | LEAVE, unchanged, no rerun | NEUTRAL |
| dotnet-architecture | 1.00 / 1.00 / +0.000 / NEUTRAL | Tightened line 96; rerun 1.00/1.00 NEUTRAL, targeted guard flaw fixed in sample (quota-reconstructed run-003, see disclosure) | NEUTRAL (rubric) + targeted flaw fixed in sample |
| dotnet-performance | 0.825 (1.00, 0.65) / 1.00 / +0.175 / VALIDATED | No P4 change, untouched | VALIDATED |
| dotnet-quality-gates | 0.90 (1.00, 0.80) / 1.00 / +0.100 / VALIDATED | No P4 change, untouched | VALIDATED |
| dotnet-testing | 1.00 / 1.00 / +0.000 / NEUTRAL | Tightened line 87; rerun 1.00/1.00 NEUTRAL, targeted root-`.trx` flaw absent in sample, skill load verified at stderr line 3 in both treatment runs | NEUTRAL + targeted flaw absent in sample (load verified; n=2 ceiling sample) |
| efcore-data-access | 1.00 / 1.00 / +0.000 / NEUTRAL | LEAVE, unchanged, no rerun; diffs byte-identical both arms | NEUTRAL |
| skill-authoring | 0.85 / 0.95 / +0.100 / HARMFUL (mixed, one criterion regressed) | Tightened 93→96 lines; rerun 0.85/1.00, delta +0.15, `no-research-pointer` 2/2 | VALIDATED-after-tightening (rerun sample) |

### Confounders and limitations (consolidated)

- Directional sample: n=2 tasks per arm per skill (original and each P4 rerun). No significance claim; 1.00 ceilings are expected where baseline already passes.
- Global `~/.agents/AGENTS.md` may load in both arms (original and P4); equal both arms, not skill-specific.
- Global skills load in both arms: concrete original case is baseline `p2-j3/run-004` loading non-target `strobe` (target still absent). P4 batches were not swept for other-skill loads beyond the target-skill lines quoted above.
- Baseline `p2-j4/run-001` timeout (exit 124, 301s) had a partial transcript scored 1.00 — generous to baseline, depresses the quality-gates delta if anything.
- dotnet-testing P4 load evidence: formal `Skill "dotnet-testing"` stderr line 3 present in both treatment runs (P5 grep, exit 0); no `SKILL.md` Read line in stderr/transcript (exit 1). Attribution of the absent root-`.trx` flaw to the tightening is consistent with load having occurred, but remains n=2 ceiling-sample evidence.
- dotnet-architecture P4 run-003 quota reconstruction: harness post-processing failed on tmpfs quota after agent exit 0; diff/changed/exit reconstructed from the surviving work repo, duration ~99s ±1s (see disclosure above).
- Whole-file preserved checks are not method-scoped (P1-fix risk carried forward): file-level criteria can pass on pre-existing content in a changed file; `diff_*` checkers are the method-scoped ones.
- Signature-anchored rubrics may understate valid alternate shapes (literal pattern matches, e.g. the quality-gates `verify by tag` rejection sentence scored as a failure in the original sample).
- P4 reruns cover only skill-authoring, dotnet-architecture, and dotnet-testing. The three LEAVE skills and the two already-VALIDATED skills have no P4 rerun; their verdicts rest on the original sample plus the ceiling rationale stated per skill.

## V2 supersession (2026-12-16, muse-ember-1.1#max)

See `docs/research/skill-evals/REPORT-V2.md`; results in
`evals/skills/results/20261216T124939/` (12 runs, model
`opencode-go/muse-ember-1.1#max`). This section supersedes the V1 verdicts above for
two skills: dotnet-architecture is now VALIDATED (stock-version task, 0.50 → 0.85,
+0.35, zero regressed criteria; the V1 NEUTRAL no longer stands) and
dotnet-api-endpoints is now HARMFUL on its accepted tasks (0.65 → 0.55, −0.10,
`conflict-catch-scope` and `conflict-409-problemdetails-scope` regressed 2/2 → 1/2;
the V1 NEUTRAL no longer stands). It does NOT supersede efcore-data-access,
blazor-wasm, or dotnet-testing: 0 accepted tasks survived calibration on this model
(UNDISCRIMINATING; blazor saturated at ceiling), so their V1 NEUTRAL verdicts remain.
Non-comparability: V2 was measured on `opencode-go/muse-ember-1.1#max`; V1 used a
different (legacy) model, so no cross-campaign delta is claimed — the supersession is
verdict-level per skill, on the V2 accepted tasks only.

## V3 supersession (2026-12-16, muse-ember-1.1#max)

See `docs/research/skill-evals/REPORT-V3.md`; results in
`evals/skills/results/20261216T134954/` (4 runs, model
`opencode-go/muse-ember-1.1#max`). V3 supersedes the V1 NEUTRAL verdict for
blazor-wasm ONLY: the productcard task was accepted in calibration and treated
(baseline 0.55 → treatment 0.75, +0.20, n=2+2), and its measured verdict is
HARMFUL (mixed: net positive, one criterion regressed —
`aspect169-on-media`, a rubric pattern defect recorded in REPORT-V3), which
replaces NEUTRAL for that measured task. It does NOT supersede
efcore-data-access or dotnet-testing: neither skill has an accepted task in V3
(efcore task A UNDISCRIMINATING at 0.95, task B PARTIAL with no valid gate;
both dotnet-testing tasks UNDISCRIMINATING at 1.00), so their V1 NEUTRAL
verdicts remain, with efcore task B's partial/invalid record noted in REPORT-V3.
Non-comparability: V3 was measured on `opencode-go/muse-ember-1.1#max`; V1 used a
different (legacy) model, so no cross-campaign delta is claimed — the
supersession is verdict-level per skill, on the V3 accepted task only.



## Option A rubric rescue (2026-12-16)

See `docs/research/skill-evals/REPORT-V3-RESCUE.md` (no merged tree; both fresh gates failed, no treatment pairs). Rescue verdicts per task: `efcore-data-access--v3-purge-execution-strategy` — UNDISCRIMINATING plainly (0.85/1.00, mean 0.925); `blazor-wasm--v3-productcard-clamp-pretty-bundle` — UNDISCRIMINATING for rescue purposes (0.85/0.55, mean 0.70, sole both-fail `bundle-version-query-updated`).

## Closure (2026-12-16)

See `docs/research/skill-evals/REPORT-CLOSURE.md`; closure results tree
`evals/skills/results/20261216T145640/` (16 runs). One-line outcomes:
blazor-wasm KEPT tightening, targeted VALIDATED on productcard probe
(0.70 → 1.00); dotnet-architecture KEPT tightening, VALIDATED on probe
(0.50 → 1.00); dotnet-api-endpoints KEPT tightening, VALIDATED on probes
(0.65 → 1.00); efcore-data-access CLOSED NEUTRAL/no-verdict standing;
dotnet-testing CLOSED NEUTRAL standing.

## dotnet-bases eval (2026-12-16)

See `docs/research/skill-evals/REPORT-DOTNET-BASES.md`; final results tree
`evals/skills/results/20261216T170111/` (12 runs: baseline r2 batch
`dbases-r2-base`, treatment r3 batch `dbases-r3-treat`, model
`opencode-go/muse-ember-1.1#max`). Final measured treatment mean 0.9917,
residual gap 0.0083 (< 0.01 target, denominator 600 graded points over 6
treatment runs); baseline mean 0.3833. This is a new-skill campaign and does
not supersede any verdict above.
