#!/usr/bin/env bash
set -uo pipefail

usage() {
  printf '%s\n' \
    'Usage: scripts/test-with-trx-guard.sh [--results-dir DIR] [dotnet test args...]' \
    'Runs dotnet test with a TRX logger and fails when any TRX records an aborted,' \
    'failed or incomplete run, even if the console prints Passed! and dotnet exits 0.'
}

results_dir=""
while [ "$#" -gt 0 ]; do
  case "$1" in
    --results-dir)
      [ "$#" -ge 2 ] || { usage >&2; exit 3; }
      results_dir="$2"
      shift 2
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    --)
      shift
      break
      ;;
    *)
      break
      ;;
  esac
done

if [ -z "$results_dir" ]; then
  results_dir="TestResults/trx-guard-$(date +%Y%m%dT%H%M%S)"
fi
mkdir -p "$results_dir" || exit 3

dotnet test --results-directory "$results_dir" --logger trx "$@"
test_rc=$?

mapfile -d '' trx_files < <(find "$results_dir" -type f -name '*.trx' -print0 | sort -z)
if [ "${#trx_files[@]}" -eq 0 ]; then
  printf 'trx-guard: BLOCKED: no TRX under %s\n' "$results_dir" >&2
  exit 1
fi

python3 - "${trx_files[@]}" <<'PY'
import sys
import xml.etree.ElementTree as ET

ns = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"
names = ("total", "executed", "failed", "error", "timeout", "aborted", "passedButRunAborted", "notExecuted")
problems = []
for path in sys.argv[1:]:
    try:
        summary = ET.parse(path).getroot().find(f"{ns}ResultSummary")
    except (ET.ParseError, OSError) as exc:
        problems.append(f"{path}: cannot read TRX ({exc})")
        continue
    if summary is None:
        problems.append(f"{path}: no ResultSummary")
        continue
    counters = summary.find(f"{ns}Counters")
    counts = {}
    for name in names:
        value = counters.get(name, "0") if counters is not None else "0"
        counts[name] = int(value) if value.isdigit() else -1
    texts = [node.text or "" for node in summary.findall(f"{ns}RunInfos/{ns}RunInfo/{ns}Text")]
    aborting = [text for text in texts if "aborting" in text.lower()]
    outcome = summary.get("outcome", "missing")
    reasons = []
    if aborting:
        reasons.append("abort RunInfo: " + " | ".join(aborting))
    if outcome != "Completed":
        reasons.append("outcome=" + outcome)
    bad = [f"{name}={counts[name]}" for name in names[3:] if counts[name] != 0]
    if counts["executed"] < counts["total"]:
        bad.append(f"executed={counts['executed']} of total={counts['total']}")
    if any(counts[name] < 0 for name in names):
        bad.append("unreadable Counters")
    if bad:
        reasons.append("counters: " + ", ".join(bad))
    if reasons:
        problems.append(f"{path}: " + "; ".join(reasons))

if problems:
    print("trx-guard: BLOCKED - truncated or failed run", file=sys.stderr)
    for problem in problems:
        print("  " + problem, file=sys.stderr)
    sys.exit(1)
print(f"trx-guard: PASS - {len(sys.argv) - 1} TRX file(s) complete")
PY
guard_rc=$?

printf 'trx-guard: TRX under %s\n' "$results_dir"
if [ "$test_rc" -ne 0 ]; then
  printf 'trx-guard: dotnet test exited %d\n' "$test_rc" >&2
fi
if [ "$test_rc" -ne 0 ] || [ "$guard_rc" -ne 0 ]; then
  exit 1
fi
