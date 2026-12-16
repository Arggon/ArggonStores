#!/usr/bin/env bash
set -u

usage() {
  cat <<'EOF'
Usage:
  bash .opencode/skills/evals/skills/run.sh --help
  bash .opencode/skills/evals/skills/run.sh --dry-run --task <task-id> --arm baseline|treatment --model <provider/model#variant> [--neutral-id run-001] [--batch <id>] [--source <repo>] [--out-root <dir>]
  bash .opencode/skills/evals/skills/run.sh --task <task-id> --arm baseline|treatment --model <provider/model#variant> [--neutral-id run-001] [--batch <id>] [--source <repo>] [--out-root <dir>]
  bash .opencode/skills/evals/skills/run.sh --all --arm baseline|treatment --jobs <n> --model <provider/model#variant> [--batch <id>] [--source <repo>] [--out-root <dir>]

Options:
  --task <id>          Task id; file is .opencode/skills/evals/skills/tasks/<id>.json
  --task-file <path>   Explicit task JSON file (alternative to --task)
  --arm <arm>          baseline or treatment
  --model <provider/model#variant>
                       Agent model id (required; no built-in default). Falls back to
                       EVAL_MODEL when the flag is absent; the flag wins. Find the
                       current id with `opencode models`. The full string, including
                       any #variant, is passed to `opencode run --model` and recorded.
  --all                Run every task in .opencode/skills/evals/skills/tasks for the chosen arm
  --jobs <n>           Parallel workers for --all (default 1)
  --batch <id>         Batch directory name under out-root (default timestamp)
  --neutral-id <id>    Grader-neutral run id for a single run (default run-001)
  --source <repo>      Source repo to copy (default: worktree containing this script)
  --out-root <dir>     Run output root (default /tmp/opencode/skill-evals/runs)
  --dry-run            Print planned copy/run commands; execute nothing, write nothing
  --isolate-home       Per-run isolated HOME under work/<task>--<arm>/home; baseline has no skills in home, treatment has only the target skill in home config (opt-in; default unchanged)
  --help               Show this help and exit 0

Task JSON optional field:
  "fixture": "<name>"  Run cwd repo is seeded from .opencode/skills/evals/skills/fixtures-dotnet-bases/<name>/
                       instead of the source repo rsync (still excludes .git/bin/obj/evals).
                       Missing field keeps the existing source-repo copy unchanged.

Real-mode layout under <out-root>/<batch>/:
  model.txt  (single line: resolved provider/model#variant, variant recorded when supplied)
  grader-input/<neutral-id>/transcript.txt stderr.txt exit_code.txt duration_seconds.txt diff.patch changed/
  grader-input/<neutral-id>/model_mismatch.txt  (only when the banner assertion fails)
  key.json  (sidecar mapping neutral-id -> task_id/arm/model; lives OUTSIDE grader-input)
  key-fragments/<neutral-id>.json
  work/<task-id>--<arm>/repo/ prompt.txt meta-internal.json
The grader input directory contains no arm label in names. The grader reads
task_id only from key.json and never reads meta-internal.json.
After the agent exits, run.sh requires a `> build · <model-id>` banner line in
stderr.txt (fallback transcript.txt) for the resolved model; a missing line
writes model_mismatch.txt and makes run.sh exit nonzero (the agent exit code
is still recorded in exit_code.txt). The observed banner may carry only the
bare model id with no #variant (probe: requesting #max still showed the bare
id), so the banner proves the model id, not the variant; the full requested
string including #variant is what gets recorded. A banner naming a different
model id fails, and a banner carrying a #variant must match the requested
variant exactly when one was supplied.

P2 parallel pattern (32 runs): invoke this script once per task/arm in
parallel background jobs, sharing one --batch and distinct --neutral-id values,
or use a single --all invocation per arm with --jobs. Each run reads its
timeout_seconds from its task JSON (600 for code tasks, 300 for answer tasks).
EOF
}

json_field() {
  python3 -c "import json,sys; data=json.load(open(sys.argv[1], encoding='utf-8')); sys.stdout.write(str(data[sys.argv[2]]))" "$1" "$2"
}

json_field_optional() {
  python3 -c "import json,sys; data=json.load(open(sys.argv[1], encoding='utf-8')); value=data.get(sys.argv[2]); sys.stdout.write('' if value is None else str(value))" "$1" "$2"
}

json_prompt() {
  python3 -c "import json,sys; data=json.load(open(sys.argv[1], encoding='utf-8')); sys.stdout.write(data['prompt'])" "$1"
}

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
TASKS_DIR="$SCRIPT_DIR/tasks"
SKILLS_DIR=$(dirname "$(dirname "$SCRIPT_DIR")")
SOURCE_DIR=$(dirname "$(dirname "$SKILLS_DIR")")
OUT_ROOT="/tmp/opencode/skill-evals/runs"
BATCH_ID=""
NEUTRAL_ID="run-001"
ARM=""
MODEL_ARG="${EVAL_MODEL:-}"
TASK_ID=""
TASK_FILE=""
ALL_MODE=0
DRY_RUN=0
ISOLATE_HOME=0
ORIGINAL_HOME="$HOME"
JOBS=1

while true; do
  if [ -z "${1:-}" ]; then
    break
  fi
  case "$1" in
    --help|-h)
      usage
      exit 0
      ;;
    --dry-run)
      DRY_RUN=1
      shift
      ;;
    --isolate-home)
      ISOLATE_HOME=1
      shift
      ;;
    --all)
      ALL_MODE=1
      shift
      ;;
    --task)
      TASK_ID="$2"
      shift 2
      ;;
    --task-file)
      TASK_FILE="$2"
      shift 2
      ;;
    --arm)
      ARM="$2"
      shift 2
      ;;
    --model)
      MODEL_ARG="$2"
      shift 2
      ;;
    --jobs)
      JOBS="$2"
      shift 2
      ;;
    --batch)
      BATCH_ID="$2"
      shift 2
      ;;
    --neutral-id)
      NEUTRAL_ID="$2"
      shift 2
      ;;
    --source)
      SOURCE_DIR="$2"
      shift 2
      ;;
    --out-root)
      OUT_ROOT="$2"
      shift 2
      ;;
    *)
      echo "error: unknown argument $1" >&2
      usage >&2
      exit 2
      ;;
  esac
done

if [ -z "$MODEL_ARG" ]; then
  echo "error: no model given. Pass --model <provider/model#variant> or set EVAL_MODEL." >&2
  echo "error: find the current id with 'opencode models' and pass it as --model <provider>/<model>#<variant>, or set EVAL_MODEL." >&2
  exit 2
fi
case "$MODEL_ARG" in
  */*) ;;
  *)
    echo "error: --model must be <provider>/<model>#<variant>, got: $MODEL_ARG" >&2
    exit 2
    ;;
esac
MODEL_RESOLVED="$MODEL_ARG"
MODEL_BARE="${MODEL_ARG%%#*}"
case "$MODEL_ARG" in
  *#*) MODEL_VARIANT="${MODEL_ARG##*#}" ;;
  *) MODEL_VARIANT="" ;;
esac
MODEL_PROVIDER="${MODEL_BARE%%/*}"
MODEL_ID="${MODEL_BARE##*/}"
if [ -z "$MODEL_PROVIDER" ] || [ -z "$MODEL_ID" ]; then
  echo "error: --model must be <provider>/<model>#<variant>, got: $MODEL_ARG" >&2
  exit 2
fi

if [ -z "$BATCH_ID" ]; then
  BATCH_ID=$(date +%Y%m%d%H%M%S)
fi
BATCH_DIR="$OUT_ROOT/$BATCH_ID"
GRADER_INPUT_DIR="$BATCH_DIR/grader-input"
WORK_ROOT="$BATCH_DIR/work"
KEY_FRAGMENTS_DIR="$BATCH_DIR/key-fragments"

init_batch() {
  if [ "$DRY_RUN" = "1" ]; then
    return 0
  fi
  mkdir -p "$BATCH_DIR"
  rm -f "$BATCH_DIR/model-mismatch.txt"
  printf '%s\n' "$MODEL_RESOLVED" > "$BATCH_DIR/model.txt"
}

check_model_banner() {
  local tid="$1"
  local neutral="$2"
  local grader_dir="$3"
  local observed status
  observed=$(STDERR_FILE="$grader_dir/stderr.txt" TRANSCRIPT_FILE="$grader_dir/transcript.txt" EXPECTED_FULL="$MODEL_RESOLVED" EXPECTED_BARE="$MODEL_BARE" EXPECTED_ID="$MODEL_ID" EXPECTED_VARIANT="$MODEL_VARIANT" python3 - <<'PY'
import os
import re
from pathlib import Path

ansi = re.compile(r"\x1b\[[0-9;]*[A-Za-z]")
expected_full = os.environ["EXPECTED_FULL"]
expected_bare = os.environ["EXPECTED_BARE"]
expected_id = os.environ["EXPECTED_ID"]
expected_variant = os.environ["EXPECTED_VARIANT"]
observed = []
matched = False
for name in ("STDERR_FILE", "TRANSCRIPT_FILE"):
    path = Path(os.environ[name])
    if not path.is_file():
        continue
    for raw in path.read_text(encoding="utf-8", errors="replace").splitlines():
        line = ansi.sub("", raw).strip()
        if "> build" not in line:
            continue
        observed.append(line)
        tail = line.split("·")[-1].strip() if "·" in line else line
        token = tail.split()[0] if tail.split() else ""
        if "#" in token:
            if token == expected_full or token == expected_bare or (expected_variant and token == expected_id + "#" + expected_variant):
                matched = True
            elif not expected_variant and (token == expected_id or token.startswith(expected_id + "#") or token == expected_bare or token.startswith(expected_bare + "#")):
                matched = True
        elif token in (expected_full, expected_bare, expected_id):
            matched = True
print("\n".join(observed) if observed else "none")
raise SystemExit(0 if matched else 1)
PY
)
  status=$?
  if [ "$status" = "0" ]; then
    echo "model-check ok task=$tid arm=$ARM neutral=$neutral model=$MODEL_RESOLVED"
    return 0
  fi
  {
    echo "expected model: $MODEL_RESOLVED"
    echo "expected banner id: $MODEL_ID"
    echo "observed banner lines:"
    printf '%s\n' "$observed"
  } > "$grader_dir/model_mismatch.txt"
  printf '%s task=%s arm=%s neutral=%s expected=%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$tid" "$ARM" "$neutral" "$MODEL_RESOLVED" >> "$BATCH_DIR/model-mismatch.txt"
  echo "error: model mismatch task=$tid arm=$ARM neutral=$neutral expected=$MODEL_RESOLVED (banner id $MODEL_ID)" >&2
  return 1
}

run_one() {
  local task_file="$1"
  local neutral="$2"
  local tid skill timeout_s fixture copy_src work_dir repo grader_dir prompt_file
  tid=$(json_field "$task_file" id)
  skill=$(json_field "$task_file" skill)
  timeout_s=$(json_field "$task_file" timeout_seconds)
  fixture=$(json_field_optional "$task_file" fixture)
  if [ -n "$fixture" ]; then
    copy_src="$SCRIPT_DIR/fixtures-dotnet-bases/$fixture"
    if [ ! -d "$copy_src" ]; then
      echo "error: fixture directory not found: $copy_src" >&2
      return 2
    fi
  else
    copy_src="$SOURCE_DIR"
  fi
  work_dir="$WORK_ROOT/$tid--$ARM"
  repo="$work_dir/repo"
  grader_dir="$GRADER_INPUT_DIR/$neutral"
  prompt_file="$work_dir/prompt.txt"
  if [ "$DRY_RUN" = "1" ]; then
    echo "dry-run task=$tid skill=$skill arm=$ARM neutral=$neutral timeout=$timeout_s"
    echo "dry-run model=$MODEL_RESOLVED invoke=$MODEL_ARG"
    echo "dry-run mkdir -p $grader_dir $work_dir"
    echo "dry-run rm -rf $repo ; mkdir -p $repo"
    if [ "$ISOLATE_HOME" = "1" ]; then
      echo "dry-run rm -rf $work_dir/home ; mkdir -p $work_dir/home/.config/opencode"
    fi
    if [ -n "$fixture" ]; then
      echo "dry-run fixture=$fixture copy-source=$copy_src/"
    fi
    echo "dry-run rsync -a --exclude=.git --exclude=bin --exclude=obj --exclude=.opencode $copy_src/ $repo/"
    echo "dry-run rm -rf $repo/.opencode $repo/AGENTS.md ; find $repo -name AGENTS.md -delete"
    if [ "$ISOLATE_HOME" = "1" ]; then
      if [ "$ARM" = "treatment" ]; then
        echo "dry-run mkdir -p $work_dir/home/.config/opencode/skills/$skill ; cp -a $SOURCE_DIR/.opencode/skills/$skill/. $work_dir/home/.config/opencode/skills/$skill/"
        echo "dry-run isolate-home treatment skill placed ONLY in config home; repo gets NO .opencode/skills"
      else
        echo "dry-run mkdir -p $work_dir/home/.config/opencode (empty, no skills in home)"
        echo "dry-run isolate-home baseline no skills anywhere in home; repo gets NO .opencode/skills"
      fi
    elif [ "$ARM" = "treatment" ]; then
      echo "dry-run mkdir -p $repo/.opencode/skills/$skill ; cp -a $SOURCE_DIR/.opencode/skills/$skill/. $repo/.opencode/skills/$skill/"
    fi
    echo "dry-run git init in $repo ; git config diff.mnemonicPrefix false ; commit pristine baseline before agent run"
    echo "dry-run extract prompt to $prompt_file"
    if [ "$ISOLATE_HOME" = "1" ]; then
      echo "dry-run cd $repo && timeout $timeout_s env -u OPENCODE_SESSION_ID HOME=$work_dir/home XDG_CONFIG_HOME=$work_dir/home/.config XDG_DATA_HOME=$ORIGINAL_HOME/.local/share OPENCODE_CONFIG_DIR=$work_dir/home/.config/opencode opencode run --standalone --auto --model $MODEL_ARG <prompt> > $grader_dir/transcript.txt 2> $grader_dir/stderr.txt"
    else
      echo "dry-run cd $repo && timeout $timeout_s env -u OPENCODE_SESSION_ID XDG_CONFIG_HOME=/tmp/opencode/skill-evals/empty-config OPENCODE_CONFIG_DIR=/tmp/opencode/skill-evals/empty-config/opencode opencode run --standalone --auto --model $MODEL_ARG <prompt> > $grader_dir/transcript.txt 2> $grader_dir/stderr.txt"
    fi
    echo "dry-run git add -A ; git -c diff.mnemonicPrefix=false diff --cached > $grader_dir/diff.patch ; copy changed files into $grader_dir/changed/"
    return 0
  fi
  mkdir -p "$grader_dir" "$work_dir" "$KEY_FRAGMENTS_DIR" /tmp/opencode/skill-evals/empty-config/opencode
  rm -f "$grader_dir/model_mismatch.txt"
  rm -rf "$repo"
  mkdir -p "$repo"
  if [ "$ISOLATE_HOME" = "1" ]; then
    rm -rf "$work_dir/home"
    mkdir -p "$work_dir/home/.config/opencode"
  fi
  json_prompt "$task_file" > "$prompt_file"
  python3 -c 'import json,sys; path, neutral, task_id, arm, model = sys.argv[1:]; open(path, "w", encoding="utf-8").write(json.dumps({neutral: {"task_id": task_id, "arm": arm, "model": model}}) + "\n")' "$KEY_FRAGMENTS_DIR/$neutral.json" "$neutral" "$tid" "$ARM" "$MODEL_RESOLVED"
  python3 -c 'import json,sys; path, task_id, arm, skill, neutral, model = sys.argv[1:]; open(path, "w", encoding="utf-8").write(json.dumps({"task_id": task_id, "arm": arm, "skill": skill, "neutral_id": neutral, "model": model}) + "\n")' "$work_dir/meta-internal.json" "$tid" "$ARM" "$skill" "$neutral" "$MODEL_RESOLVED"
  rsync -a --exclude=.git --exclude=bin --exclude=obj --exclude=.opencode "$copy_src"/ "$repo"/
  rm -rf "$repo/.opencode"
  rm -f "$repo/AGENTS.md"
  find "$repo" -name AGENTS.md -delete
  if [ "$ARM" = "treatment" ]; then
    if [ "$ISOLATE_HOME" = "1" ]; then
      mkdir -p "$work_dir/home/.config/opencode/skills/$skill"
      cp -a "$SOURCE_DIR/.opencode/skills/$skill/." "$work_dir/home/.config/opencode/skills/$skill/"
    else
      mkdir -p "$repo/.opencode/skills/$skill"
      cp -a "$SOURCE_DIR/.opencode/skills/$skill/." "$repo/.opencode/skills/$skill/"
    fi
  fi
  (cd "$repo" && git init -q && git config diff.mnemonicPrefix false && git add -A && { git -c user.name=eval -c user.email=eval@local commit -qm baseline || git -c user.name=eval -c user.email=eval@local commit -q --allow-empty -m baseline; })
  local start_ts end_ts agent_exit
  start_ts=$(date +%s)
  if [ "$ISOLATE_HOME" = "1" ]; then
    (cd "$repo" && timeout "$timeout_s" env -u OPENCODE_SESSION_ID HOME="$work_dir/home" XDG_CONFIG_HOME="$work_dir/home/.config" XDG_DATA_HOME="$ORIGINAL_HOME/.local/share" OPENCODE_CONFIG_DIR="$work_dir/home/.config/opencode" opencode run --standalone --auto --model "$MODEL_ARG" "$(cat "$prompt_file")" > "$grader_dir/transcript.txt" 2> "$grader_dir/stderr.txt")
  else
    (cd "$repo" && timeout "$timeout_s" env -u OPENCODE_SESSION_ID XDG_CONFIG_HOME=/tmp/opencode/skill-evals/empty-config OPENCODE_CONFIG_DIR=/tmp/opencode/skill-evals/empty-config/opencode opencode run --standalone --auto --model "$MODEL_ARG" "$(cat "$prompt_file")" > "$grader_dir/transcript.txt" 2> "$grader_dir/stderr.txt")
  fi
  agent_exit=$?
  end_ts=$(date +%s)
  printf '%s\n' "$agent_exit" > "$grader_dir/exit_code.txt"
  printf '%s\n' "$((end_ts - start_ts))" > "$grader_dir/duration_seconds.txt"
  (cd "$repo" && git add -A && git -c diff.mnemonicPrefix=false diff --cached > "$grader_dir/diff.patch")
  local changed_list rel
  changed_list=$(mktemp)
  (cd "$repo" && git -c diff.mnemonicPrefix=false diff --cached --name-only > "$changed_list")
  while IFS= read -r rel; do
    if [ -n "$rel" ] && [ -f "$repo/$rel" ]; then
      mkdir -p "$grader_dir/changed/$(dirname "$rel")"
      cp "$repo/$rel" "$grader_dir/changed/$rel"
    fi
  done < "$changed_list"
  rm -f "$changed_list"
  local mismatch=0
  if ! check_model_banner "$tid" "$neutral" "$grader_dir"; then
    mismatch=1
  fi
  echo "done task=$tid arm=$ARM neutral=$neutral agent_exit=$agent_exit model_check=$([ "$mismatch" = "0" ] && echo ok || echo mismatch)"
  return "$mismatch"
}

merge_key() {
  if [ "$DRY_RUN" = "1" ]; then
    echo "dry-run merge key fragments into $BATCH_DIR/key.json"
    return 0
  fi
  mkdir -p "$KEY_FRAGMENTS_DIR"
  FRAG_DIR="$KEY_FRAGMENTS_DIR" OUT_KEY="$BATCH_DIR/key.json" python3 -c "import json,os,glob; merged={}; [merged.update(json.load(open(p, encoding='utf-8'))) for p in sorted(glob.glob(os.path.join(os.environ['FRAG_DIR'], '*.json')))]; open(os.environ['OUT_KEY'], 'w', encoding='utf-8').write(json.dumps(dict(sorted(merged.items())), indent=2) + chr(10))"
}

if [ "$ARM" != "baseline" ] && [ "$ARM" != "treatment" ]; then
  echo "error: --arm baseline|treatment is required" >&2
  usage >&2
  exit 2
fi

if [ "$ALL_MODE" = "1" ]; then
  case "$JOBS" in
    ''|*[!0-9]*)
      echo "error: --jobs must be a positive integer" >&2
      exit 2
      ;;
  esac
  if [ "$JOBS" -lt 1 ]; then
    echo "error: --jobs must be at least 1" >&2
    exit 2
  fi
  init_batch
  index=1
  pids=""
  running=0
  for task_path in "$TASKS_DIR"/*.json; do
    neutral=$(printf 'run-%03d' "$index")
    index=$((index + 1))
    if [ "$DRY_RUN" = "0" ] && [ "$JOBS" -gt 1 ]; then
      run_one "$task_path" "$neutral" &
      pids="$pids $!"
      running=$((running + 1))
      if [ "$running" -ge "$JOBS" ]; then
        wait
        running=0
        pids=""
      fi
    else
      run_one "$task_path" "$neutral"
    fi
  done
  if [ -n "$pids" ]; then
    wait
  fi
  merge_key
  if [ -f "$BATCH_DIR/model-mismatch.txt" ]; then
    echo "error: model banner assertion failed in at least one run; see model_mismatch.txt in each affected grader-input dir" >&2
    exit 1
  fi
  exit 0
fi

if [ -n "$TASK_FILE" ]; then
  RESOLVED_TASK_FILE="$TASK_FILE"
elif [ -n "$TASK_ID" ]; then
  RESOLVED_TASK_FILE="$TASKS_DIR/$TASK_ID.json"
else
  echo "error: pass --task <id>, --task-file <path>, or --all" >&2
  usage >&2
  exit 2
fi

if [ ! -f "$RESOLVED_TASK_FILE" ]; then
  echo "error: task file not found: $RESOLVED_TASK_FILE" >&2
  exit 2
fi

init_batch
run_one "$RESOLVED_TASK_FILE" "$NEUTRAL_ID"
merge_key
if [ -f "$BATCH_DIR/model-mismatch.txt" ]; then
  echo "error: model banner assertion failed; see model_mismatch.txt in $GRADER_INPUT_DIR/$NEUTRAL_ID" >&2
  exit 1
fi
exit 0
