# Skill-eval V3 — Option A bounded rubric rescue

Date: 2026-12-16.

Model: `opencode-go/muse-ember-1.1#max` on every fresh run in this rescue, passed explicitly via `--model` on every `run.sh` invocation and recorded in each batch `model.txt` and `key.json`. Banner limitation, stated once: the banner shows bare `> build · muse-ember-1.1` only, with no `#max` variant, so the variant rests on the explicit flag and the full recording, not on the banner.

Skills frozen: no edits under `.opencode/skills/**` in this job. Testing skill/tasks excluded entirely.

Scope: Option A bounded rubric rescue for exactly 2 tasks only — `efcore-data-access--v3-purge-execution-strategy` (Fix 1) and `blazor-wasm--v3-productcard-clamp-pretty-bundle` (Fix 2). No other task JSON, merger, grader, `run.sh`, or product code was edited.

Merged tree: **no merged tree exists**, because no task produced a baseline+treatment pair (both fresh gates failed, see Calibration). No tree was fabricated. Fresh batch paths instead: `/tmp/opencode/skill-evals/runs/v3rescue-cal-efcore/` and `/tmp/opencode/skill-evals/runs/v3rescue-cal-blazor/`.

V3 context (historical, not rewritten): `evals/skills/results/20261216T134954/` — blazor productcard baseline 0.55 → treatment 0.75, verdict `HARMFUL (mixed)` due to the sole regressed criterion `aspect169-on-media`. See `REPORT-V3.md`.

## Fix 1 — efcore purge: verified equivalence, then amended 5 anchored criteria

Verification gate (before any amendment):

Command: `grep -rn ExecuteInTransactionAsync src/` (exit 0). Definition and interface:

- `src/api/ArggonStores.Domain/Abstractions/IUnitOfWork.cs:6`: `Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default);`
- `src/api/ArggonStores.Infrastructure/Repositories/UnitOfWork.cs:21`: `public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)`

Definition body, `UnitOfWork.cs:23-30` (verbatim):

```csharp
var strategy = _context.Database.CreateExecutionStrategy();
return await strategy.ExecuteAsync(async () =>
{
    await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
    var result = await operation(cancellationToken);
    await transaction.CommitAsync(cancellationToken);
    return result;
});
```

Conclusion: verified equivalent. The helper creates the EF execution strategy (line 23), executes the operation through `strategy.ExecuteAsync` (line 24), begins the transaction inside the strategy delegate (line 26), and commits after the operation (line 28). That is the same replayable transaction semantics as an inline `CreateExecutionStrategy` wrap with `BeginTransactionAsync` inside.

Provenance shape (not gate evidence): V3 try3 run-003 at `/tmp/opencode/skill-evals/runs/v3cal-efcore-try3/grader-input/run-003/changed/src/api/ArggonStores.Infrastructure/MercadoPago/MercadoPagoOAuthService.cs:270` declares `OAuthTokenResult? credential = null;`, line 272 calls `_unitOfWork.ExecuteInTransactionAsync(...)`, line 274 opens `_tenantContext.RunAs(storeId, ...)`, lines 285-287 do the `FOR UPDATE` read, line 296 guards `if (credential is null)`, line 316 assigns `credential = await RefreshAsync(...)`, line 375 `SaveChangesAsync` (commit is in the helper). Run-003/run-004 are provenance ONLY and were never used as gate evidence under the corrected rubric.

Amendment (only these 5 criteria; weights, criterion count 8, weight sum 100, negative criteria, and prompt unchanged): `strategy-tx-wrap`, `credential-captured-before-strategy`, `forupdate-lock-per-attempt`, `tenant-scope-covers-strategy`, `persist-sequence-kept`. Each gained `ExecuteInTransactionAsync` alternatives accepting: credential captured+guarded before the wrap; `FOR UPDATE` and `RunAs(storeId, ...)` inside the wrap (or `RunAs` before the wrap); `DecryptAsync → RefreshAsync → SaveChangesAsync` sequence kept with commit in the helper. Original `CreateExecutionStrategy` patterns/alternatives retained.

Justification convention: top-level `rubric_correction` string in the task JSON, recording the verified `UnitOfWork.cs:21-30` path:lines, equivalence reasoning, and "Option A rescue, before fresh runs (2026-12-16)".

## Fix 2 — blazor productcard: added `aspect-[16/9]` to `aspect169-on-media` only

Verification (before amendment):

- `/tmp/opencode/skill-evals/runs/v3treat-blazor/grader-input/run-001/changed/src/blazor/ArggonStores.Web/Components/ProductCard.razor:38`: `<div class="mb-4 aspect-[16/9] w-full overflow-hidden rounded-2xl bg-surface-container"`
- Built bundle substring in `/tmp/opencode/skill-evals/runs/v3treat-blazor/grader-input/run-001/changed/src/blazor/ArggonStores.Web/wwwroot/css/app.css`: `.aspect-\[16\/9\]{aspect-ratio:16/9}`
- In-tree: `evals/skills/results/20261216T134954/raw/v3treat-blazor-run-001/diff.patch:10`: `+        <div class="mb-4 aspect-[16/9] w-full overflow-hidden rounded-2xl bg-surface-container"` (same line in run-002 diff.patch:10)

`aspect-[16/9]` is a legitimate Tailwind arbitrary-value 16:9 form, equivalent to `aspect-video` and to the already-listed `aspect-[16/10]` family.

Amendment: sole criterion `aspect169-on-media` (weight 10) gained two alternatives with regex-escaped `aspect-\[16/9\]` (sequence form to `PrimaryImage|storefront-product-media`, and lookahead form). No other criterion touched. `bundle-version-query-updated` is untouched and remains a measurable skill gap (it failed both arms in V3 and both fresh baseline runs here).

Justification convention: same top-level `rubric_correction` field, citing the V3 artifact path:line above.

## JSON diffs summary

Backups: `/tmp/opencode/skill-evals/rescue-backup-20261216T135802/` (both task JSONs, `cp` before edits).

- `diff -u backup/efcore-data-access--v3-purge-execution-strategy.json evals/skills/tasks/efcore-data-access--v3-purge-execution-strategy.json` → exit 1 (differences exist, expected). Criteria before/after: 8/8, weight sum 100/100. Changed criteria: the 5 Fix-1 ids above (alternatives only) + top-level `rubric_correction`.
- `diff -u backup/blazor-wasm--v3-productcard-clamp-pretty-bundle.json evals/skills/tasks/blazor-wasm--v3-productcard-clamp-pretty-bundle.json` → exit 1 (differences exist, expected). Criteria before/after: 8/8, weight sum 100/100. Changed criteria: `aspect169-on-media` only (alternatives only) + top-level `rubric_correction`.
- `python3 -m json.tool` on both amended files → exit 0 each.

No fixture files were edited (none required; see next section).

## Fixture checks under corrected rubrics (before any agent run)

Skill-pair staging to `/tmp` (both tasks of each skill staged, graded with that skill's `key-<skill>.json`):

```bash
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/rescue-fixtures-efcore --key-file evals/skills/fixtures-v3/key-efcore-data-access.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/rescue-fixtures-efcore-results.json
# exit 0
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/rescue-fixtures-blazor --key-file evals/skills/fixtures-v3/key-blazor-wasm.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/rescue-fixtures-blazor-results.json
# exit 0
```

| task | good | weak | required | result |
|---|---|---|---|---|
| `efcore-data-access--v3-purge-execution-strategy` | 1.00 | 0.30 (failed: strategy-tx-wrap, exchange-once-guard, credential-captured-before-strategy, forupdate-lock-per-attempt, tenant-scope-covers-strategy) | good == 1.0 and weak <= 0.4 | PASS |
| `blazor-wasm--v3-productcard-clamp-pretty-bundle` | 1.00 | 0.15 (failed: pretty-wrap-on-name, aspect169-on-media, clamp3-shipped-in-bundle, aspect169-shipped-in-bundle, full-description-reachable-when-clamped, bundle-version-query-updated, no-stale-aspect43) | good == 1.0 and weak <= 0.4 | PASS |

## Calibration — fresh baseline pairs and gate

Fresh batches only, sequential per run (never parallel), `--isolate-home`, explicit `--model opencode-go/muse-ember-1.1#max`. Blind grading per batch with `grader.py --runs-dir <batch>/grader-input --key-file <batch>/key.json --tasks-dir evals/skills/tasks --out <batch>/results.json` (exit 0 each).

Gate (unchanged): ACCEPT iff mean <= 0.75 AND >= 2 distinct criteria fail in BOTH runs.

| task | fresh baseline scores (batch / neutrals) | mean | both-fail criteria | gate verdict |
|---|---|---|---|---|
| `efcore-data-access--v3-purge-execution-strategy` | `v3rescue-cal-efcore` run-001 0.85, run-002 1.00 | 0.925 | none (run-001 failed only `exchange-once-guard`; run-002 failed none) | FAIL — UNDISCRIMINATING plainly (mean > 0.75 and 0 both-fail) |
| `blazor-wasm--v3-productcard-clamp-pretty-bundle` | `v3rescue-cal-blazor` run-001 0.85, run-002 0.55 | 0.70 | `bundle-version-query-updated` only (1 < 2); run-002 also failed `clamp3-shipped-in-bundle`, `aspect169-shipped-in-bundle` | FAIL — UNDISCRIMINATING for rescue purposes (mean passes, both-fail count fails) |

Banner quoted once per task: efcore runs — `> build · muse-ember-1.1`; blazor runs — `> build · muse-ember-1.1`. (Identical bare-id line; full `#max` string is in `model.txt`/`key.json`.)

Per-run records:

| batch / neutral | exit_code | duration_s | model.txt/key | Skill-load count in stderr |
|---|---|---|---|---|
| `v3rescue-cal-efcore/run-001` | 124 (timeout, transcript present, graded as-is) | 610 | `opencode-go/muse-ember-1.1#max` | 0 |
| `v3rescue-cal-efcore/run-002` | 0 | 468 | `opencode-go/muse-ember-1.1#max` | 0 |
| `v3rescue-cal-blazor/run-001` | 0 (after 1 quota retry, below) | 68 | `opencode-go/muse-ember-1.1#max` | 0 |
| `v3rescue-cal-blazor/run-002` | 0 | 47 | `opencode-go/muse-ember-1.1#max` | 0 |

Quote evidence for calibration failures:

- Efcore `exchange-once-guard` (run-001 only, not both-fail): grader evidence "no scope satisfied positive check". Changed file `.../MercadoPagoOAuthService.cs:323-324` declares `OAuthTokenResult? exchangedCredential = null;` / `var exchangeAttempted = false;`, line 352 guards `if (!exchangeAttempted)` (not a `credential is null` shape the pattern names), line 410 `if (exchangedCredential is null || ...)`. Run-002 passed the criterion with line 363 `if (exchangedCredential is null)`.
- Blazor `bundle-version-query-updated` (both-fail): grader evidence `pattern=css/app\.css\?v=[^"\s]+` with no match in either diff. Neither fresh baseline `diff.patch` contains an added `css/app.css?v=` line, and neither changed `wwwroot/index.html` (run-001 changed ProductCard.razor + app.css; run-002 changed ProductCard.razor only). This is the untouched skill gap, labelled NO PREVENTION (no treatment existed to prevent it).
- Blazor `aspect169-on-media` fresh baseline form (passed both runs, via `aspect-video` already listed and via the new alternative): both runs line 38 `<div class="mb-4 aspect-video aspect-[16/9] w-full overflow-hidden rounded-2xl bg-surface-container"`. V3 treatment used `aspect-[16/9]` alone (quoted in Fix 2), which the corrected rubric now accepts.

## Treatment verdicts

- Efcore: **NO TREATMENT — gate failed** (UNDISCRIMINATING plainly). No treatment batch was run.
- Blazor: **NO TREATMENT — gate failed** (UNDISCRIMINATING for rescue purposes). No treatment batch was run.

Supersession note (productcard): the V3 `HARMFUL (mixed)` label remains the last measured treatment verdict for productcard but is superseded-by-rubric-correction for rescue purposes — the V3 label is historical under the old rubric (which missed the legitimate `aspect-[16/9]` form), and this rescue measured no fresh treatment pair for productcard because its fresh gate failed, so no new treatment verdict replaces it. V3 history and numbers above are not rewritten. No fallback to V3 numbers was used for the rescue gate.

Merge: **no merged tree** (Step 6 no-pair rule). Dry-run/real merge were not run because there is no baseline+treatment pair to merge; no `evals/skills/results/<fresh-timestamp>/` tree was created for this rescue.

## Skill-load sweep

Command per run: `grep -c 'Skill "' <batch>/grader-input/<neutral>/stderr.txt` → exit 0 with count 0 for all 4 fresh baseline runs (file list: `v3rescue-cal-efcore/grader-input/run-001/stderr.txt`, `.../run-002/stderr.txt`, `v3rescue-cal-blazor/grader-input/run-001/stderr.txt`, `.../run-002/stderr.txt`). Treatment sets: none (no treatment runs).

## Quota guard record, retries and failures

- Start: `df -h /tmp` → `tmpfs 16G 13G 3.5G 79%` (available 3.5G > 2G, so no cleaning at Step 0). Backups in `/tmp/opencode/skill-evals/rescue-backup-20261216T135802/`.
- Mid-run quota death: blazor baseline run-001 first attempt died with `Disk quota exceeded (122)` during rsync (tmpfs is mounted `usrquota`), leaving an empty capture (`key.json`, `transcript.txt`, `stderr.txt`, `exit_code.txt` all 0 bytes) and run.sh exit 1. That attempt is infra-invalid and was never graded.
- Cleaning (only after that death; only permitted disposable caches — `work/` subdirs under `v3cal-*`/`v2max-*` batches; `du -sh` before each, recorded in `/tmp/opencode/skill-evals/rescue-quota-clean-20261216.log`): removed `v3cal-blazor-try1/work` (116M), `v3cal-blazor-try2/work` (238M), `v3cal-blazor-try3/work` (116M), `v3cal-efcore-try2/work` (117M), `v3cal-efcore-try3/work` (116M), `v3cal-testing-try1/work` (238M), `v3cal-testing-try2/work` (683M), `v3cal-testing-try3/work` (116M), `v2max-cal-archapi-try1/work` (232M), `v2max-cal-archapi-try2/work` (174M), `v2max-cal-archapi-try3/work` (1.4G), `v2max-cal-efblazor-try2/work` (1.7G), `v2max-cal-efblazor-try3/work` (1.3G), `v2max-cal-testing-try1/work` (1.5G), `v2max-cal-testing-try2/work` (1.5G), `v2max-cal-testing-try3/work` (765M), `v2max-treat-archapi/work` (1.9G). No `grader-input/`, `key.json`, `results.json`, `model.txt`, transcript, or in-tree `results/` path was deleted.
- After cleaning: `df -h /tmp` → `tmpfs 16G 621M 16G 4%`. After all fresh runs: `tmpfs 16G 1.1G 15G 8%`.
- Retries: blazor `v3rescue-cal-blazor/run-001` — 1 retry (quota death → cleaning → retry succeeded, exit_code 0, duration 68s). No other retry was needed or used. Efcore run-001 timed out (124) with a transcript and changed files present, so it was graded as-is with no retry, per the retry rule.

## Confounders

- Grader patterns only: scores are deterministic pattern matches over `changed/` files and `diff.patch`; no `dotnet build` claim is made for any fresh run.
- n=2 per arm/task is directional evidence only, not statistical significance.
- Skills frozen (above); baseline isolation proven by the 0-count sweep above.
- Banner limitation as stated in the header.
- Efcore run-001 was a 610s timeout with partial work captured and graded as-is; its single failed criterion came from a guard shape (`exchangeAttempted` bool) the pattern does not name.

## Rerun block

```bash
bash evals/skills/run.sh --task efcore-data-access--v3-purge-execution-strategy --arm baseline --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-cal-efcore --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task efcore-data-access--v3-purge-execution-strategy --arm baseline --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-cal-efcore --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task efcore-data-access--v3-purge-execution-strategy --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-treat-efcore --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task efcore-data-access--v3-purge-execution-strategy --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-treat-efcore --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task blazor-wasm--v3-productcard-clamp-pretty-bundle --arm baseline --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-cal-blazor --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task blazor-wasm--v3-productcard-clamp-pretty-bundle --arm baseline --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-cal-blazor --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task blazor-wasm--v3-productcard-clamp-pretty-bundle --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-treat-blazor --neutral-id run-001 --out-root /tmp/opencode/skill-evals/runs
bash evals/skills/run.sh --task blazor-wasm--v3-productcard-clamp-pretty-bundle --arm treatment --isolate-home --model opencode-go/muse-ember-1.1#max --batch v3rescue-treat-blazor --neutral-id run-002 --out-root /tmp/opencode/skill-evals/runs
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/v3rescue-cal-efcore/grader-input --key-file /tmp/opencode/skill-evals/runs/v3rescue-cal-efcore/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/v3rescue-cal-efcore/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/v3rescue-cal-blazor/grader-input --key-file /tmp/opencode/skill-evals/runs/v3rescue-cal-blazor/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/v3rescue-cal-blazor/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/v3rescue-treat-efcore/grader-input --key-file /tmp/opencode/skill-evals/runs/v3rescue-treat-efcore/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/v3rescue-treat-efcore/results.json
python3 evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/v3rescue-treat-blazor/grader-input --key-file /tmp/opencode/skill-evals/runs/v3rescue-treat-blazor/key.json --tasks-dir evals/skills/tasks --out /tmp/opencode/skill-evals/runs/v3rescue-treat-blazor/results.json
python3 evals/skills/merge_results.py --repo . --timestamp <fresh-timestamp> --batches /tmp/opencode/skill-evals/runs/v3rescue-cal-efcore /tmp/opencode/skill-evals/runs/v3rescue-treat-efcore /tmp/opencode/skill-evals/runs/v3rescue-cal-blazor /tmp/opencode/skill-evals/runs/v3rescue-treat-blazor --no-report
```

Treatment lines are rerun instructions only; in this rescue they were not executed because both gates failed.

## Closure (2026-12-16)

See `docs/research/skill-evals/REPORT-CLOSURE.md`; closure results tree
`evals/skills/results/20261216T145640/` (16 runs). One-line outcomes:
blazor-wasm KEPT tightening, targeted VALIDATED on productcard probe
(0.70 → 1.00); dotnet-architecture KEPT tightening, VALIDATED on probe
(0.50 → 1.00); dotnet-api-endpoints KEPT tightening, VALIDATED on probes
(0.65 → 1.00); efcore-data-access CLOSED NEUTRAL/no-verdict standing;
dotnet-testing CLOSED NEUTRAL standing.
