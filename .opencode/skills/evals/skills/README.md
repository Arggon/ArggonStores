# Skill evals — P1 harness, grader, fixtures

16 V1 tasks (2 per target skill) plus 10 V2 task files, a blind deterministic
grader, a P2-ready run harness, and hand-made good/weak fixtures proving every
rubric discriminates. No real agent runs were executed for P1; P2 runs the 32
real runs. V2 fixtures live in `.opencode/skills/evals/skills/fixtures-v2/` (one key file per
skill); V1 fixtures remain in `.opencode/skills/evals/skills/fixtures/`.

## Design decisions

- Standalone-effect measurement (from P0): each run executes `opencode run
  --standalone --auto --model <provider/model#variant>` in an isolated scratch copy
  with an empty config dir. The model is supplied per invocation (see Harness
  below); V1 batches were produced with
  `opencode-go/muse-ember-1.1-free` (historical V1 provenance only; the
  harness no longer hardcodes any model). Project-local presence of the single
  target skill under `.opencode/skills/<skill>/` is the discriminator; the 8
  target skills are absent from global skill dirs.
- Both arms drop the same things from the scratch copy: `.opencode/` (skills,
  eval rubrics and research), and every `AGENTS.md` (so rubrics never leak to
  the agent). Treatment then adds back only `.opencode/skills/<skill>/**`.
- Residual confounder: global `~/.agents/AGENTS.md` may load in both arms
  equally. It is not skill-specific and does not favour either arm.
- Sample size is n=2 per skill: directional evidence only, not a significance
  claim.
- Timeouts are per task in the task JSON and read by the harness: 600 s for
  `code` tasks (repo edits plus optional test runs need more than the 180 s
  P0 probe), 300 s for `answer` tasks (final message only).

## Task files

`.opencode/skills/evals/skills/tasks/<skill>--<slug>.json`, one JSON object each with `id`,
`skill`, `title`, `prompt`, `kind` (`code`|`answer`), `timeout_seconds`,
`why_it_discriminates`, `repo_files_referenced` (verified to exist), and
`rubric` (≤8 criteria, weights sum to 100, ≥1 negative criterion each).

Prompts are self-contained and user-shaped: they name real files/types and the
deliverable channel, without asking the agent to check for a skill and without
listing the rubric's rules as a checklist. `code` prompts say to edit files in
the cwd repo and end with a short summary; `answer` prompts forbid edits and
make the final message the deliverable.

A task JSON may include `"fixture": "<name>"`: the run cwd repo is then seeded
from `.opencode/skills/evals/skills/fixtures-dotnet-bases/<name>/` (rsync still excludes
`.git`, `bin`, `obj`, `evals`) instead of the source repo. The `dotnet-bases`
tasks use `gapstack`, `cleanstack`, and the empty `greenfield-empty` fixture;
ground truth lives in `.opencode/skills/evals/skills/fixtures-dotnet-bases/GROUND-TRUTH.md` and
hand-made good/weak runs in `.opencode/skills/evals/skills/fixtures-dotnet-bases/rubric-fixtures/`
(own `key.json`). When the field is absent, behavior is unchanged.

## Run-dir layout (canonical)

Real runs, written by `run.sh` under `<out-root>/<batch>/`:

```
grader-input/<neutral-id>/
  transcript.txt  stderr.txt  exit_code.txt  duration_seconds.txt
  diff.patch      changed/<repo-relative path>...
key.json          (sidecar OUTSIDE grader-input: neutral-id -> {task_id, arm})
key-fragments/<neutral-id>.json
work/<task-id>--<arm>/repo/   prompt.txt   meta-internal.json
```

The scratch repo has no `.git` from the source copy; `run.sh` runs
`git init` + a pristine baseline commit inside the scratch copy before the
agent, then `git add -A && git diff --cached` after the run produces
`diff.patch`, and copies each changed file into `changed/`.

Fixtures use the same files under `.opencode/skills/evals/skills/fixtures/<task-id>/good|weak/`
with `.opencode/skills/evals/skills/fixtures/key.json`. Arm values there are `fixture-good` /
`fixture-weak` for dry-run bookkeeping only.

## Grader (blind contract)

```bash
python3 .opencode/skills/evals/skills/grader.py --runs-dir <dir> --key-file <key.json> \
  --tasks-dir .opencode/skills/evals/skills/tasks --out <results.json>
```

- Python 3 stdlib only. It recursively finds run dirs (those containing
  `transcript.txt`); a run id is the path relative to `--runs-dir`.
- `task_id` comes **only** from the key file. The grader never reads
  `meta.json`/`meta-internal.json`, arm, or model fields — renaming a run dir
  and updating only the key changes nothing about its score (see P1 blind
  proof). Grader-input names carry no arm label; transcript text is not
  censored (a treatment transcript may mention the skill path it loaded —
  that is evidence content, not a label field).
- Criterion types: `file_contains`, `file_not_contains` (non-vacuous: fails
  when no file matches the path), `file_max_lines`, `transcript_contains`,
  `transcript_not_contains`, `diff_contains`, `diff_not_contains`,
  `qualitative` (reported `ungraded`, excluded from the headline score),
  `method_contains`, `method_not_contains`, `type_contains`,
  `type_not_contains`.
- Method/type scopes (V2): `method_*` takes `path` + `method` (regex matched
  against a declaration line); `type_*` takes `path` + `type_pattern` (regex
  for the type declaration; `type_regex` accepted as alias — the field cannot
  be named `type` because that key already holds the criterion kind). The
  scope is the declaration line through its brace-balanced body (signature
  line included, nested members included for types). Brace matching ignores
  braces inside string/char literals, line/block comments, verbatim strings
  (`@"..."`, `""` escapes) and raw strings (`"""..."""`); interpolation holes
  are treated as string content. Limits: expression-bodied members
  (`=> ...;`) and declarations ending in `;` have no brace scope and count as
  not found; unbalanced braces yield no scope; anchor the declaration regex
  or a call site followed by a `{` can define a false scope. If multiple
  declarations match, the criterion passes when ANY matching scope satisfies
  it. Non-vacuous: no matching scope fails both positive and negative
  scoped criteria. For `.razor` paths, methods/types are searched inside
  each `@code { ... }` block (brace-balanced); if none is found there, the
  whole file is the fallback scope. Evidence quotes the scoped matched line
  on passes and, on fails, states file + declaration regex + scope line
  count (also emitted as an additive `scope` JSON field on scoped criteria).
- `alternatives` (any contains/not-contains criterion): a list of regexes.
  Positive checkers pass when the primary `pattern` (or `tokens` under its
  ALL/ANY mode) OR any alternative matches in scope; negative checkers fail
  when the primary OR any alternative matches in scope. Ignored on
  `qualitative` and `file_max_lines`. Criteria without `alternatives`
  behave exactly as before (V1 fixtures re-grade byte-identical).
  `pattern` is a case-insensitive regex; `tokens` with `mode` ALL/ANY is a
  substring alternative. `diff_*` checkers search added lines only (lines
  starting with `+`, including `+++` file headers), so removed lines and
  pre-existing baseline tokens cannot pass or fail a criterion — this is what
  makes file-level positives discriminating on real runs. Missing
  `transcript.txt`/`diff.patch` fails transcript/diff criteria rather than
  passing vacuously.
- No build/test criteria: the grader never runs `dotnet`. Where a proof run
  matters (testing tasks), the agent is asked to run it and the criterion
  checks the transcript for Passed/TRX evidence.
- Score = passed weights / graded weights per run, emitted as JSON
  (`run_id`, `task_id`, per-criterion pass/evidence, `failed_criteria`) plus a
  stdout table. Exit 0 on successful grading; non-zero only on grader errors
  (missing task, bad/missing key entry, unreadable input).

## Harness (`run.sh`)

```bash
bash .opencode/skills/evals/skills/run.sh --help
bash .opencode/skills/evals/skills/run.sh --dry-run --task <task-id> --arm baseline|treatment --model <provider/model#variant>
bash .opencode/skills/evals/skills/run.sh --task <task-id> --arm treatment --model <provider/model#variant> --batch p2 --neutral-id run-001
bash .opencode/skills/evals/skills/run.sh --all --arm baseline --jobs 4 --model <provider/model#variant> --batch p2
# EVAL_MODEL=opencode-go/muse-ember-1.1#max is the env fallback when --model is absent.
```

`--model <provider/model#variant>` is required and has no built-in default:
`EVAL_MODEL` is the fallback when the flag is absent, and the flag wins when
both are set. With neither, `run.sh` exits 2 before writing anything and says
to find the current id with `opencode models`. The value must contain `/`;
the full string, including any `#variant`, is passed to `opencode run
--model` and recorded. The bare id (provider/model without the variant) is
kept only for banner matching. Current example (not a default):
`opencode-go/muse-ember-1.1#max`.

Real mode per run: rsync the source repo (excluding `.git`, `bin`, `obj`,
`.opencode`) into scratch, strip `.opencode`/`AGENTS.md`,
treatment adds only the target skill, `git init` + baseline commit, then the
P0 template with the task's own timeout:

```
cd <scratch>/repo && timeout <timeout_seconds> env -u OPENCODE_SESSION_ID \
  XDG_CONFIG_HOME=/tmp/opencode/skill-evals/empty-config \
  OPENCODE_CONFIG_DIR=/tmp/opencode/skill-evals/empty-config/opencode \
  opencode run --standalone --auto --model <provider/model#variant> "<prompt>"
```

The resolved model (full string, `#variant` recorded when supplied) is
recorded in each run's `work/<task-id>--<arm>/meta-internal.json` as `model`,
in each `key-fragments/<neutral-id>.json` and merged `key.json` entry as
`model`, and once per batch in `model.txt` (single line). Dry-run prints the
resolved model. After the agent exits, the harness requires an ANSI-tolerant
`> build · <model-id>` banner line for that model in
`grader-input/<neutral-id>/stderr.txt` (fallback `transcript.txt`). The
observed banner may carry only the bare model id (probe: requesting
`opencode-go/muse-ember-1.1#max` still showed `> build · muse-ember-1.1`), so
the banner proves the model id, not the variant; a banner naming a different
model id fails, and a banner carrying a `#variant` must match the requested
variant exactly when one was supplied. A missing match writes
`grader-input/<neutral-id>/model_mismatch.txt` with the expected model and
observed banner lines, and `run.sh` exits nonzero after finishing the run
(and, under `--all`, the remaining runs); the agent's own exit code stays
recorded in `exit_code.txt`.

It then captures transcript/stderr/exit code/duration, `diff.patch`, and
`changed/` copies into the neutral grader-input dir, and merges key fragments
into `<batch>/key.json`. Harness exit 0 means capture completed and the banner
matched; the agent's own exit code is recorded in `exit_code.txt`. Each run first removes the
per-run scratch `repo/` (and `home/` under `--isolate-home`) and recreates it,
so a second run of the same task+arm starts pristine; the scratch repo sets
`diff.mnemonicPrefix=false` and diff commands pass
`-c diff.mnemonicPrefix=false`, so `diff.patch` uses `a/` `b/` headers in
both modes.

`--isolate-home` (opt-in; default behaviour unchanged): each run gets an
isolated `HOME` at `work/<task-id>--<arm>/home` (outside grader-input) with
`XDG_CONFIG_HOME=<home>/.config` and
`OPENCODE_CONFIG_DIR=<home>/.config/opencode`, while
`XDG_DATA_HOME=<original HOME>/.local/share` is captured from `$HOME` before
any override. The session/auth data DB is therefore still shared exactly as
in V1; what isolation removes is the skill/config surface discovered from the
real home (e.g. `~/.agents/skills` global skills such as `strobe` that the
V1 empty-config env still loaded). Baseline creates an empty
`home/.config/opencode` (no skills anywhere in home); treatment copies only
the target skill into `home/.config/opencode/skills/<skill>/` and the repo
copy gets NO `.opencode/skills` in this mode. Everything else (rsync strips,
baseline commit, timeout, capture, neutral dirs, key fragments) is unchanged;
dry-run prints the isolated env and per-arm placement. Probed before
implementation (manual variant runs, then end-to-end through this flag):
auth/models survive via the shared data dir with `--standalone` (without it
the managed service on port 49374 collides with the live session); baseline
stderr has zero `Skill "` lines and no `strobe`/`dotnet-architecture`,
treatment loads exactly `Skill "dotnet-architecture"` from the config home.

Canonical rerun pattern (single command per arm), then grade each batch with
its own key — neutral ids must be unique across a merged key, so separate
batches per arm/job are the safe shape:

```bash
bash .opencode/skills/evals/skills/run.sh --all --arm baseline --jobs 4 --model <provider/model#variant> --batch <id>
bash .opencode/skills/evals/skills/run.sh --all --arm treatment --jobs 4 --model <provider/model#variant> --batch <id>
# Or set EVAL_MODEL=<provider/model#variant> once and omit --model.
python3 .opencode/skills/evals/skills/grader.py --runs-dir /tmp/opencode/skill-evals/runs/<id>/grader-input \
  --key-file /tmp/opencode/skill-evals/runs/<id>/key.json \
  --tasks-dir .opencode/skills/evals/skills/tasks --out /tmp/opencode/skill-evals/runs/<id>/results.json
```

`--jobs N` parallelises within an arm. Do not grade a directory that still
contains `work/` arm paths as the runs dir: point `--runs-dir` at
`grader-input/` (real) or `fixtures/` (dry-run). P2 used four batches
(`p2-j1`–`p2-j4`, 8 runs each, merged by `merge_results.py` below); P4 used
separate per-skill batches (`p2-p4-sa`, `p2-p4-arch`, `p2-p4-testing`, 4 runs
each) graded per batch and preserved under
`results/20261215T135312/p4/<batch>/` + `p4-raw/` — P4 samples are not merged
into the 32-run headline.

## Merge (`merge_results.py`)

```bash
# Explicit batches (arbitrary ids/paths; repeatable; order does not affect output):
python3 .opencode/skills/evals/skills/merge_results.py --repo <repo> --timestamp <ts> \
  --batches /tmp/opencode/skill-evals/runs/<batch> [<batch> ...]
# Or discover every batch-shaped child dir of a root (contains grader-input/
# and key.json; other children such as logs are skipped and listed):
python3 .opencode/skills/evals/skills/merge_results.py --repo <repo> --timestamp <ts> --runs-root <dir>
# Omit --timestamp to reuse the newest dir under .opencode/skills/evals/skills/results/
# (lexicographic max); --dry-run prints the planned pairing and writes nothing;
# --out-root <dir> writes under <dir>/<ts>/ instead of the repo tree.
# Legacy default (deprecated): --repo <repo> --timestamp <ts> with neither
# --batches nor --runs-root merges p2-j1..p2-j4 under --batches-root
# (default /tmp/opencode/skill-evals/runs). `--help` exits 0.
```

No batch names are hardcoded (the legacy default above is the only place the
`p2-j*` names remain): the recorded `batch` label is the batch dir basename,
so arbitrary batch ids round-trip into `runs.json`/`summary.json` and
`raw/<batch>-<neutral>/`. The file has zero `#` comment lines. It writes the
timestamped results tree (`runs.json`, `summary.json`,
`raw/<batch>-<neutral>/...`) — do not rerun it over an existing timestamp you
intend to preserve (use a fresh timestamp or `--out-root` instead).

Model label: `--model` wins; otherwise the batch `model.txt` (or key entry
`model`) is used when all merged batches agree; batches with no model evidence
are labeled `unknown (legacy batch)`. Coverage assertions use the union of
task/arm pairs in the merged key files, not every task JSON under
`.opencode/skills/evals/skills/tasks`, so a legacy 16-task batch set still merges while V2 task
files are present. Each run carries `model` in `runs.json`; `summary.json`
records it once.

Warning: `--runs-root` swallows every batch-shaped sibling, so point it only
at a root containing the intended batches — not the shared
`/tmp/opencode/skill-evals/runs`, which also holds `p2-p4-*` and `p2-smoke`
— or pass `--batches` explicitly.

Multiple runs per task/arm (replicates) merge as a multiset: per-criterion
pass counts are over runs, and the extra `*_by_task_reps`, `*_pass_runs`, and
`*_runs` denominator fields are emitted only in that case, so single-rep
merges keep `summary.json` byte-identical to the pre-rep-aware output. In
multi-rep summaries `baseline_pass_tasks`/`treatment_pass_tasks` carry
run-pass counts (see the `*_pass_runs` aliases for the units).

## Dry-run discrimination proof

Fixtures are hand-made minimal runs (no agents were run): a plausible
with-skill answer and a plausible without-skill answer per task.

```bash
python3 .opencode/skills/evals/skills/grader.py --runs-dir .opencode/skills/evals/skills/fixtures \
  --key-file .opencode/skills/evals/skills/fixtures/key.json \
  --out /tmp/opencode/skill-evals/p1-fixtures-results.json
```

Kept evidence: `.opencode/skills/evals/skills/fixtures/results.json` (same command with that
`--out`) and `/tmp/opencode/skill-evals/p1-fixtures-results.json`. P1 result:
good = 1.00 and weak ≤ 0.40 on all 16 tasks (weak scores: 0.00 ×7, 0.10 ×3,
0.15 ×2, 0.20, 0.25, 0.30, 0.40). These are fixture scores, not agent scores.

V2 fixtures live in `.opencode/skills/evals/skills/fixtures-v2/`, one `key-<skill>.json` per
skill covering that skill's two task dirs. Point the grader at a runs root
containing only the key's task dirs (for example a temp copy of those two
dirs); pointing `--runs-dir` at the whole `fixtures-v2/` root fails because
the other skills' fixture runs have no entries in that key. V2 result:
good = 1.00 and weak ≤ 0.40 on all 10 tasks.

## Adding a task

1. Verify every `repo_files_referenced` path exists; ground the prompt in
   real types/files and state the deliverable channel unambiguously.
2. Add `.opencode/skills/evals/skills/tasks/<skill>--<slug>.json` with ≤8 criteria, weights
   summing to 100, at least one negative criterion, `timeout_seconds` 600
   (`code`) or 300 (`answer`).
3. Hand-make `fixtures/<task-id>/good` and `weak` run dirs, extend
   `fixtures/key.json`, and re-run the grader command above: good must beat
   weak (aim good ≥ 0.8, weak ≤ 0.5) or fix the rubric/fixture.
4. Validate all task JSON parses before committing.
