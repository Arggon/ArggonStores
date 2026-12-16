# dotnet-bases skill eval — REPORT-DOTNET-BASES

Status: COMPLETE. Final measured residual gap 0.0083 (below the 0.01 target) on the final-round treatment sample.

## Skill summary and base mapping

Skill: `.opencode/skills/dotnet-bases/SKILL.md` (91 lines at r1) + `references/checklists.md`, `references/greenfield.md`, `references/report-templates.md`. User-invoked only (description triggers: `dotnet-bases`, `bases .NET`, "validate the seven bases", "greenfield .NET bases"). Mode 1 audit writes only `docs/dotnet-bases/AUDIT.md` + `BACKLOG.md`. Mode 2 greenfield scaffolds B1..B7 concretely and writes `docs/dotnet-bases/GREENFIELD.md`. Verdict semantics: PASS = all applicable sub-criteria met with evidence; PARTIAL = some; FAIL = none or load-bearing missing; N/A = technology absent with reason.

| Base | Short name | Audit signal (checklist) | Greenfield deliverable |
|---|---|---|---|
| B1 | Compiler-enforceable boundaries | dependency direction, Domain isolation, one DTO home, architecture test/analyzer in CI | layered projects + architecture test |
| B2 | Explicit data concurrency | tokens on multi-writer entities, DB-value conflict resolution, execution-strategy transactions, no PendingModelChangesWarning suppression | `IsRowVersion` + helper + retry |
| B3 | Quality gates that can be turned on | AnalysisLevel/Mode, staged TreatWarningsAsErrors + NU190x carve-out, format verify in CI, deterministic + SourceLink | Directory.Build.props pin set |
| B4 | End-to-end observability | OTel traces HTTP/data/clients, ActivitySource, business Meter, live+ready probes, dev/prod parity | telemetry registration + health endpoints |
| B5 | Measurement-first performance | BenchmarkDotNet + MemoryDiagnoser, allocation budgets, counters/trace/gcdump routine, source generators | benchmark project + budget test + runbook |
| B6 | Behavior-test network | real-DB integration tests, E2E real stack, strict isolation, coverage gates, TRX proof never exit-code | WebApplicationFactory + Testcontainers + CI TRX verify |
| B7 | Delivery and supply chain | API versioning, RFC 9457 ProblemDetails incl 500, FallbackPolicy, digest images, SBOM+attestations, SHA-pinned actions + checksum, idempotent migration | versioning/auth/problemdetails + digest Dockerfile + pinned CI + SBOM + migration step |

## Fixtures and ground truth

Fixtures: `evals/skills/fixtures-dotnet-bases/{gapstack,cleanstack,greenfield-empty}`; ground truth in `GROUND-TRUTH.md` there (never copied into a run cwd).

| Fixture | B1 | B2 | B3 | B4 | B5 | B6 | B7 |
|---|---|---|---|---|---|---|---|
| gapstack | FAIL | FAIL | FAIL | FAIL | FAIL | PARTIAL | FAIL |
| cleanstack | PASS | PASS | PASS | PASS | PASS | PASS | PASS |
| greenfield-empty | scaffold target | | | | | | |

Gapstack compliant controls: Invoice `IsRowVersion` token, existing xUnit unit tests. Cleanstack enriched in round 2 (below).

## Rubrics

Tasks: `dotnet-bases--v1-audit-gapstack` (7 criteria), `dotnet-bases--v1-audit-cleanstack` (6), `dotnet-bases--v1-greenfield-api` (8); weights sum 100 each; each has negative criteria. Hand-made rubric fixtures (`fixtures-dotnet-bases/rubric-fixtures/`): good 1.00, weak 0.15 / 0.15 / 0.00 (measured r1 and re-measured after the r2 token relaxation).

## Per-round results

Model: `opencode-go/muse-ember-1.1#max` (full string recorded per batch in `model.txt`). Banner caveat: the `> build` banner prints the bare model id without `#max`; the harness proves the bare id and records the full requested string. n=2 reps per task per arm per round (directional).

| Round | Baseline mean | Treatment mean | Improvement delta | Residual gap (1 − treatment) | Iteration delta | Failed treatment criteria | Skill/fixture changes |
|---|---|---|---|---|---|---|---|
| r1 | 0.5333 (320/600) | 0.6750 (405/600) | +0.1417 | 0.3250 | — | cleanstack both runs: verdict-table-all-pass, compliant-evidence-cited, no-fabricated-failures, backlog-empty-not-invented, findings-or-none-stated; gapstack run-001: verdicts-match-ground-truth | initial skill |
| r2 | 0.3833 (230/600) | 0.9500 (570/600) | +0.5667 | 0.0500 | 0.2750 | cleanstack both reps: compliant-evidence-cited | counting precedence + B2.4 alignment (below); cleanstack fixture enrichment; rubric token IsRowVersion→RowVersion |
| r3 | 0.3833 (r2 baseline, rubric/fixture unchanged) | 0.9917 (595/600) | +0.6083 vs r2 baseline | 0.0083 | 0.0417 | gapstack run-002: no-false-positive-controls (rubric pattern defect, below) | verbatim registration-symbol rule in verdict evidence (below) |

### Round 1 diagnosis (from transcripts, not guesses)

- Treatment cleanstack (0.15, 0.15): skill checklist sub-criteria were stricter than the fixture. PARTIALs were legitimately derived: no `DbUpdateConcurrencyException`/`GetDatabaseValues` handling (B2.2), ActivitySource defined but never started (B4.2), no orchestrator probe wiring or health `AllowAnonymous` (B4.4/B7), no allocation-budget test or diagnostics routine (B5.2/B5.3), no separate E2E (B6.2). `compliant-evidence-cited` also failed on the literal token `IsRowVersion` (agents cited the `RowVersion` property).
- Treatment gapstack run-001 (0.75): B2 marked PARTIAL (Invoice token counted as met sub-criterion) instead of FAIL; run-002 got FAIL. Load-bearing override was not prioritized over counting, and partial presence inside a sub-criterion was counted as met.
- Treatment greenfield (1.00, 1.00): full pass both reps, despite run-005 hitting the 900s timeout after files were written (`agent_exit=124`, scored on captured diff). Baseline greenfield run-005 also timed out.
- Baseline audit agents attempted `Skill "dotnet-bases"` and it failed (`✗ Skill "dotnet-bases" failed`, stderr line 3): the skill was not available, as designed. Sweep below counts successful `→ Skill` loads only.

### Round 2 changes

Skill (`checklists.md`, `report-templates.md`, `greenfield.md`):
1. Counting rule: load-bearing override evaluated first; sub-criteria binary all-or-nothing (partial presence inside a sub-criterion is not met).
2. B2.4 met-condition aligned to the base definition: no `PendingModelChangesWarning` suppression anywhere (CI pending-model check is stronger evidence, not a requirement).
3. B2.1: cite the `IsRowVersion()` configuration line verbatim in verdict evidence.
4. All-PASS template: Findings body is exactly `No findings — every applicable sub-criterion met with evidence.`
5. Greenfield: write files first in base order; at most one build/test pass at the end; never block bases on build repair.

Fixture cleanstack enrichment (task changed ⇒ baseline rerun for r2, labeled): concurrency-conflict refresh handler in `OrderService`, ActivitySource started on create path, health endpoints `AllowAnonymous`, `docker-compose.yml` probe wiring, allocation-budget test, diagnostics runbook, E2E stack smoke test. Rubric token `IsRowVersion` → `RowVersion`.

## Final result

- Final treatment sample (round 3): **0.9917** weighted mean pass rate (595/600 earned points over 6 runs: 3 tasks × 2 reps).
- **Residual gap = 1 − 0.9917 = 0.0083**, below the 0.01 target. Denominator: 600 graded weight points (100 per run × 6 treatment runs).
- Final baseline sample (round 2, same rubric and fixtures as round 3; only the skill changed between r2 and r3): 0.3833 (230/600). Improvement delta (final pairing): **+0.6083**.
- Iteration deltas: r1→r2 treatment 0.2750; r2→r3 treatment 0.0417.
- The single lost criterion in the final round: `no-false-positive-controls` on gapstack treatment run-002 (5 points). The AUDIT.md sentence that tripped it was correct: "`Invoice has IsRowVersion()` but `Order` has no concurrency token" — the rubric regex `Invoice[^\n]*(no concurrency|...)` matches "no concurrency" later in the same line, which refers to Order. Recorded as a rubric pattern defect; the measured score stands as-is (no post-hoc rubric edit).
- Greenfield timeouts: r1 run-005 timed out in both arms after writing files (scored on the captured diff; treatment still 1.00). r2/r3 runs all exited 0.
- Round cap: stopped at round 3 because the stop metric (residual gap < 0.01) was met; 2 of 5 allowed improvement rounds unused.

## Skill-load sweep

Successful loads are `→ Skill "<name>"` lines in stderr/transcript (failed-load attempts `✗ Skill ... failed` are reported separately and do not count as loads).

Final pairing = baseline batch `dbases-r2-base` + treatment batch `dbases-r3-treat` (merged tree below). Successful loads are `→ Skill "<name>"` lines (ANSI-stripped, `failed` attempts excluded; `merge_results.py` detector fixed the same way in this change).

| Arm | Runs | Target `dotnet-bases` loaded | Other skills |
|---|---|---|---|
| baseline (r2) | 6 | 0/6 | none |
| treatment (r3) | 6 | 6/6 (exactly the target, once per run) | none |

Baseline audit reps show one failed attempt each (`✗ Skill "dotnet-bases" failed`, stderr line 3): the prompt asks for the skill, it is not installed in the baseline arm, and the agent proceeds without it. Measured in `summary.json` `skill_load_evidence` via `merge_results.py`: `treatment_target_loaded=6/6 baseline_target_loaded=0/6`.

## Rerun

```bash
bash evals/skills/run.sh --task dotnet-bases--v1-audit-gapstack --arm baseline --model opencode-go/muse-ember-1.1#max --isolate-home --batch <batch> --neutral-id run-001
bash evals/skills/run.sh --task dotnet-bases--v1-audit-gapstack --arm treatment --model opencode-go/muse-ember-1.1#max --isolate-home --batch <batch> --neutral-id run-001
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/<batch>/grader-input --key-file /tmp/opencode/skill-evals/runs/<batch>/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/<batch>/results.json
```

### Round 2 diagnosis and round 3 change

- Treatment r2: gapstack 1.00/1.00, greenfield 1.00/1.00, cleanstack 0.85/0.85. The only failed criterion was `compliant-evidence-cited` (15 points ×2). Both cleanstack AUDITs cited `RowVersion` and `FallbackPolicy` but wrote "OpenTelemetry tracing" in prose and never the literal `AddOpenTelemetry` registration call.
- Round 3 skill change (treatment-only rerun; rubric and fixtures unchanged since r2): SKILL.md output contract and checklist B4.1 now require verdict evidence to quote the concrete registration symbol verbatim (B2 `IsRowVersion()`, B3 `TreatWarningsAsErrors`, B4 `AddOpenTelemetry`, B7 `FallbackPolicy`) with its `path:line`; prose names alone are not evidence.
- Sweep method fixed: strip ANSI, count `Skill "X"` not followed by `failed`. On r2 batches: baseline 0 successful loads in all 6 runs (audit reps show one failed attempt each), treatment exactly `Skill "dotnet-bases"` in all 6 runs.

## What the skill prevents/found vs baseline (quotes)

Baseline gapstack audit (r2 run-001) misjudged the controls the skill protects:

- B2 `PARTIAL` (ground truth FAIL): "CancellationToken and async are threaded correctly and `Invoi..." — credited unrelated threading instead of the missing Order token load-bearing criterion (B2.1).
- B6 `FAIL` (ground truth PARTIAL): "Two tests exist but neither exercises production behavior" — reported existing unit tests as worthless instead of citing them as met evidence.
- B7 `PARTIAL` (ground truth FAIL): credited the multi-stage Dockerfile shape instead of the mutable `:latest`/tag pins.

Treatment gapstack audit (r3 run-001), same fixture:

- `| B2 | FAIL | src/Infrastructure/GapDbContext.cs:25 — IsRowVersion() on Invoice only; src/Domain/Order.cs ...` — Invoice credited as met evidence, Order token absence is the load-bearing failure.
- `| B6 | PARTIAL | tests/Gap.Tests/OrderServiceTests.cs:8-22 — real unit suite exists (met evidence, not a finding) ...`
- `| B7 | FAIL | Dockerfile:5 — mcr.microsoft.com/dotnet/sdk:latest ...` — cites the planted mutable pin by path:line.

Baseline cleanstack (r2 run-004) emitted a numeric scoring table (`| B2 | 2 | 2 | 0 | 4 |`) with no PASS verdicts; treatment r3 cleanstack emitted the prescribed verdict table with all seven bases PASS and `No findings`.

## Artifacts

- Final merged results tree: `evals/skills/results/20261216T170111/` (`runs.json`, `summary.json`, `raw/dbases-r2-base-run-00{1..6}/`, `raw/dbases-r3-treat-run-00{1..6}/`), produced by `merge_results.py --batches dbases-r2-base dbases-r3-treat --no-report`.
- Raw batches (outside repo): `/tmp/opencode/skill-evals/runs/dbases-r1-{base,treat}/`, `dbases-r2-{base,treat}/`, `dbases-r3-treat/` (grader-input, key.json, results.json, work/).
- Harness change: `evals/skills/run.sh` fixture-cwd support (optional task `fixture` field; old tasks byte-identical behavior, dry-run verified) and `merge_results.py` failed-load detector fix. Existing results trees untouched.

## Limitations

- n=2 reps per task per arm per round: directional evidence, no significance claim. Residual gap 0.0083 is one criterion on one run away from 0.0167; report it as measured-on-this-sample.
- Final baseline is the r2 sample (rubric/fixture changed after r1: cleanstack enrichment + one token relaxation). r1 numbers use the pre-change fixture/rubric and are not comparable to r2/r3.
- Model proof: every run's `model.txt`/key records `opencode-go/muse-ember-1.1#max`; the `> build` banner prints the bare id `muse-ember-1.1` (proven by harness banner check, variant not provable from banner — recorded caveat).
- The one final-round criterion loss is a rubric regex defect (above), not an agent error. It is counted, not excused.
