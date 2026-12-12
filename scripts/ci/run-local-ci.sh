#!/usr/bin/env bash

set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
repo="${LOCAL_CI_REPO:-$root}"
out=""
pr=""
include_e2e=false
verify=""
list_steps=false
steps_file="${LOCAL_CI_STEPS_FILE:-}"
pr_head_override="${LOCAL_CI_PR_HEAD:-}"
arggon_version="${ARGGON_VERSION:-0.10.0}"

while [ "$#" -gt 0 ]; do
  case "$1" in
    --pr)
      if [ "$#" -lt 2 ]; then echo "run-local-ci: --pr needs a value" >&2; exit 2; fi
      pr="$2"; shift 2 ;;
    --include-e2e)
      include_e2e=true; shift ;;
    --out)
      if [ "$#" -lt 2 ]; then echo "run-local-ci: --out needs a directory" >&2; exit 2; fi
      out="$2"; shift 2 ;;
    --verify-manifest)
      if [ "$#" -lt 2 ]; then echo "run-local-ci: --verify-manifest needs a path" >&2; exit 2; fi
      verify="$2"; shift 2 ;;
    --list-steps)
      list_steps=true; shift ;;
    *)
      echo "run-local-ci: unknown argument: $1" >&2; exit 2 ;;
  esac
done

canonical_steps() {
  printf '%s\n' credentials seam-drift arggon-validate build api-tests web-tests coverage format merge-harnesses tailwind
  if [ "$include_e2e" = true ]; then printf '%s\n' e2e; fi
}

if [ "$list_steps" = true ]; then
  canonical_steps
  exit 0
fi

git_at() { git -C "$repo" "$@"; }

if [ -n "$verify" ]; then
  expected_head="${pr_head_override:-$(git_at rev-parse HEAD)}"
  expected_tree="$(git_at rev-parse "${expected_head}^{tree}")"
  VERIFY_PATH="$verify" VERIFY_HEAD="$expected_head" VERIFY_TREE="$expected_tree" python3 - <<'PY'
import json
import os
import sys

path = os.environ["VERIFY_PATH"]
try:
    with open(path, encoding="utf-8") as handle:
        manifest = json.load(handle)
except (OSError, ValueError) as exc:
    print("run-local-ci: manifest is not readable JSON: %s" % exc, file=sys.stderr)
    sys.exit(1)

if not isinstance(manifest, dict):
    print("run-local-ci: manifest is not an object", file=sys.stderr)
    sys.exit(1)

required = ("schemaVersion", "head", "tree", "branch", "result", "steps", "toolVersions", "hostLoad1", "e2e", "createdAt")
missing = [key for key in required if key not in manifest]
if missing:
    print("run-local-ci: manifest misses %s" % ",".join(missing), file=sys.stderr)
    sys.exit(1)

problems = []
if manifest["schemaVersion"] != 1:
    problems.append("schemaVersion")
if manifest["head"] != os.environ["VERIFY_HEAD"]:
    problems.append("head")
if manifest["tree"] != os.environ["VERIFY_TREE"]:
    problems.append("tree")
if manifest["result"] != "pass":
    problems.append("result")
if not isinstance(manifest["steps"], list) or not manifest["steps"]:
    problems.append("steps")
else:
    for step in manifest["steps"]:
        if not isinstance(step, dict) or not {"name", "status", "durationSec"} <= set(step):
            problems.append("step shape")
        elif step["status"] not in ("pass", "skip"):
            problems.append("step status")
if not isinstance(manifest["toolVersions"], dict) or not manifest["toolVersions"]:
    problems.append("toolVersions")
if not isinstance(manifest["hostLoad1"], (int, float)):
    problems.append("hostLoad1")
if manifest["e2e"] not in ("skipped", "pass"):
    problems.append("e2e")
if problems:
    print("run-local-ci: manifest rejected: %s" % ",".join(problems), file=sys.stderr)
    sys.exit(1)
print("manifest OK: %s" % path)
PY
  exit $?
fi

if [ -z "$pr" ]; then
  echo "run-local-ci: --pr is required" >&2
  exit 2
fi
case "$pr" in
  '' | *[!0-9]*) echo "run-local-ci: --pr must be a number" >&2; exit 2 ;;
esac

pr_head="$pr_head_override"
if [ -z "$pr_head" ]; then
  pr_head="$(gh pr view "$pr" --json headRefOid --jq .headRefOid 2>/dev/null || true)"
fi
if [ -z "$pr_head" ]; then
  echo "run-local-ci: cannot resolve the head of PR $pr" >&2
  exit 2
fi

local_head="$(git_at rev-parse HEAD)"
tree="$(git_at rev-parse "${pr_head}^{tree}" 2>/dev/null || true)"
branch="$(git_at rev-parse --abbrev-ref HEAD)"
created_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"

dotnet_version="$(dotnet --version 2>/dev/null || true)"
[ -n "$dotnet_version" ] || dotnet_version=unavailable
aspire_version="$(aspire --version 2>/dev/null | sed -n '1p' || true)"
[ -n "$aspire_version" ] || aspire_version=unavailable
node_version="$(node --version 2>/dev/null || true)"
[ -n "$node_version" ] || node_version=unavailable
host_load1="$(awk '{print $1}' /proc/loadavg 2>/dev/null || true)"
[ -n "$host_load1" ] || host_load1=0

if [ -z "$out" ]; then out="$root/artifacts/local-ci"; fi
tmp="$(mktemp -d)"
scratch_paths=()
cleanup() {
  rm -rf "$tmp"
  for path in "${scratch_paths[@]}"; do rm -f "$path"; done
}
trap cleanup EXIT
logs="$tmp/logs"
mkdir -p "$logs"
results_dir="${RESULTS_DIR:-$tmp/trx}"
mkdir -p "$results_dir"
e2e_results_dir="${E2E_RESULTS_DIR:-$tmp/trx-e2e}"
steps_tsv="$tmp/steps.tsv"
: > "$steps_tsv"
e2e_state=skipped

write_manifest() {
  local result="$1"
  local target_dir="$out/$pr_head"
  local target="$target_dir/manifest.json"
  local scratch
  mkdir -p "$target_dir"
  scratch="$(mktemp "$target_dir/.manifest.XXXXXX")"
  scratch_paths+=("$scratch")
  STEPS_TSV="$steps_tsv" MANIFEST_HEAD="$pr_head" MANIFEST_TREE="$tree" MANIFEST_BRANCH="$branch" \
    MANIFEST_PR="$pr" MANIFEST_RESULT="$result" MANIFEST_E2E="$e2e_state" MANIFEST_CREATED="$created_at" \
    MANIFEST_DOTNET="$dotnet_version" MANIFEST_ASPIRE="$aspire_version" MANIFEST_NODE="$node_version" \
    MANIFEST_LOAD="$host_load1" python3 - <<'PY' > "$scratch"
import json
import os
import sys

steps = []
with open(os.environ["STEPS_TSV"], encoding="utf-8") as handle:
    for line in handle:
        parts = line.rstrip("\n").split("\t")
        if len(parts) == 3:
            steps.append({"name": parts[0], "status": parts[1], "durationSec": int(parts[2])})

manifest = {
    "schemaVersion": 1,
    "head": os.environ["MANIFEST_HEAD"],
    "tree": os.environ["MANIFEST_TREE"],
    "branch": os.environ["MANIFEST_BRANCH"],
    "pr": int(os.environ["MANIFEST_PR"]),
    "result": os.environ["MANIFEST_RESULT"],
    "steps": steps,
    "toolVersions": {
        "dotnet": os.environ["MANIFEST_DOTNET"],
        "aspire": os.environ["MANIFEST_ASPIRE"],
        "node": os.environ["MANIFEST_NODE"],
    },
    "hostLoad1": float(os.environ["MANIFEST_LOAD"] or 0),
    "e2e": os.environ["MANIFEST_E2E"],
    "createdAt": os.environ["MANIFEST_CREATED"],
}
json.dump(manifest, sys.stdout, indent=2)
print()
PY
  mv -f "$scratch" "$target"
}

preflight=""
if [ "$local_head" != "$pr_head" ]; then
  preflight="local HEAD $local_head does not match PR head $pr_head"
fi
if [ -z "$tree" ]; then
  preflight="PR head $pr_head is not present in this clone"
fi
if [ -z "$preflight" ]; then
  dirty="$(git_at status --porcelain -- . ':(exclude)artifacts/**')"
  if [ -n "$dirty" ]; then preflight="working tree has uncommitted changes"; fi
fi
if [ -n "$preflight" ]; then
  echo "run-local-ci: $preflight" >&2
  printf 'preflight\tfail\t0\n' > "$steps_tsv"
  write_manifest fail
  echo "run-local-ci: manifest $out/$pr_head/manifest.json (result=fail)" >&2
  exit 1
fi

step_credentials() {
  if git_at config --local --get-regexp 'extraheader' >/dev/null 2>&1; then
    echo "a credential (extraheader) persisted in .git/config" >&2
    return 1
  fi
}

step_seam_drift() {
  if ! git_at grep -q --fixed-strings "arggon:generated" -- . 2>/dev/null; then
    return 0
  fi
  state=""
  for candidate in ArggonManager/.convention.yml tasks/.convention.yml; do
    if git_at cat-file -e "HEAD:$candidate" 2>/dev/null; then state="$candidate"; break; fi
  done
  if [ -z "$state" ] && ! command -v arggon >/dev/null 2>&1; then
    return 0
  fi
  if [ -n "$state" ]; then
    newest="$(git_at show "HEAD:$state" | grep -oE 'arggonVersion: "[0-9]+\.[0-9]+\.[0-9]+"' | grep -oE '[0-9]+\.[0-9]+\.[0-9]+' | sort -V | tail -1 || true)"
    if [ -n "$newest" ] && [ "$(printf '%s\n%s\n' "$newest" "$arggon_version" | sort -V | tail -1)" != "$arggon_version" ]; then
      echo "ARGGON_VERSION ($arggon_version) lags the committed arggon seam ($newest)" >&2
      return 1
    fi
  fi
  arggon init --no-commit
  dirty="$(git_at status --porcelain -- . ':(exclude)ArggonManager/.convention.yml' ':(exclude)tasks/.convention.yml' ':(exclude).github/workflows/arggon.yml' ':(exclude)artifacts/**')"
  if [ -n "$dirty" ]; then
    echo "the committed arggon seam does not match $arggon_version" >&2
    printf '%s\n' "$dirty" >&2
    return 1
  fi
}

step_arggon_validate() {
  command -v arggon >/dev/null 2>&1 || return 0
  arggon validate --json
}

step_build() {
  dotnet build ArggonStores.slnx ${ARGGON_MSBUILD_MAXCPU:+-m:$ARGGON_MSBUILD_MAXCPU}
}

step_api_tests() {
  find tests -type d -name TestResults -prune -exec rm -rf {} +
  rm -rf "$results_dir"
  mkdir -p "$results_dir"
  dotnet test tests/ArggonStores.Api.Tests/ArggonStores.Tests.csproj --no-build --no-restore --settings coverlet.runsettings --results-directory "$results_dir" --logger "trx;LogFileName=$results_dir/api.trx"
}

step_web_tests() {
  dotnet test tests/ArggonStores.Web.Tests/ArggonStores.Web.Tests.csproj --no-build --no-restore --settings coverlet.runsettings --results-directory "$results_dir" --logger "trx;LogFileName=$results_dir/web.trx"
}

step_coverage() {
  COVERAGE_RESULTS_DIR="$results_dir" python3 - <<'PY'
import glob
import os
import sys
import xml.etree.ElementTree as ET

ASSEMBLIES = {
    "ArggonStores.Domain": 0.70,
    "ArggonStores.Application": 0.50,
}

def belongs_to_assembly(class_name, assembly):
    return class_name == assembly or class_name.startswith(assembly + ".")

reports = sorted(glob.glob("**/TestResults/*/coverage.cobertura.xml", recursive=True))
results_dir = os.environ.get("COVERAGE_RESULTS_DIR", "")
if results_dir:
    reports += sorted(glob.glob(os.path.join(results_dir, "*/coverage.cobertura.xml")))
if not reports:
    print("ERROR: no coverage.cobertura.xml reports found", file=sys.stderr)
    sys.exit(1)

totals = {assembly: {"covered": 0, "valid": 0} for assembly in ASSEMBLIES}
for report in reports:
    root = ET.parse(report).getroot()
    for cls in root.iter("class"):
        class_name = cls.get("name") or ""
        for assembly in ASSEMBLIES:
            if belongs_to_assembly(class_name, assembly):
                lines = cls.find("lines")
                class_lines = list(lines) if lines is not None else []
                totals[assembly]["covered"] += sum(
                    1 for line in class_lines if int(line.get("hits") or 0) > 0
                )
                totals[assembly]["valid"] += len(class_lines)
                break

failed = False
for assembly, minimum in ASSEMBLIES.items():
    covered = totals[assembly]["covered"]
    valid = totals[assembly]["valid"]
    if valid == 0:
        print(f"ERROR: no lines measured for {assembly}", file=sys.stderr)
        failed = True
        continue
    rate = covered / valid
    status = "PASS" if rate >= minimum else "FAIL"
    print(f"{status}: {assembly} line coverage = {rate * 100:.1f}% ({covered}/{valid}, min {minimum * 100:.0f}%)")
    if rate < minimum:
        failed = True

sys.exit(1 if failed else 0)
PY
}

step_format() {
  dotnet format ArggonStores.slnx --verify-no-changes --no-restore
}

step_merge_harnesses() {
  scripts/ci/run-merge-harnesses.sh
}

step_tailwind() {
  (
    cd src/blazor/ArggonStores.Web
    npm ci
    npm run build:css
    git diff --quiet -- wwwroot/css/app.css
    git checkout -- wwwroot/css/app.css
  )
}

step_e2e() {
  pw=tests/ArggonStores.E2E.Tests/bin/Debug/net10.0
  browsers="${PLAYWRIGHT_BROWSERS_PATH:-$HOME/.cache/ms-playwright}"
  verdict="$(./scripts/ci/playwright-chromium-ready.sh "$pw/.playwright/package/browsers.json" "$browsers")"
  printf '%s\n' "$verdict"
  if [ "$verdict" != "ready=true" ]; then
    node "$pw/.playwright/package/cli.js" install chromium
  fi
  ./scripts/ci/playwright-chromium-ready.sh --verify-libs "$pw/.playwright/package/browsers.json" "$browsers"
  docker pull postgres:18.3
  mkdir -p "$e2e_results_dir"
  dotnet test tests/ArggonStores.E2E.Tests --no-build --logger "trx;LogFileName=$e2e_results_dir/e2e.trx"
}

cd "$root"
mapfile -t names < <(canonical_steps)
declare -a statuses=()
declare -a durations=()
for i in "${!names[@]}"; do
  statuses[$i]=skip
  durations[$i]=0
done

overall=pass
for i in "${!names[@]}"; do
  name="${names[$i]}"
  start=$SECONDS
  rc=0
  log="$logs/$name.log"
  if [ -n "$steps_file" ]; then
    cmd="$(awk -F '\t' -v n="$name" '$1==n {print $2; exit}' "$steps_file")"
    if [ -n "$cmd" ]; then
      bash -c "$cmd" >"$log" 2>&1 || rc=$?
    else
      printf 'no stub command for %s\n' "$name" >"$log"
      rc=1
    fi
  else
    "step_${name//-/_}" >"$log" 2>&1 || rc=$?
  fi
  durations[$i]=$((SECONDS - start))
  if [ "$rc" -eq 0 ]; then statuses[$i]=pass; else statuses[$i]=fail; overall=fail; fi
  if [ "$rc" -ne 0 ]; then
    printf 'run-local-ci: %s failed (exit %s)\n' "$name" "$rc" >&2
    cat "$log" >&2
    break
  fi
  if [ "$name" = e2e ]; then e2e_state=pass; fi
done

for i in "${!names[@]}"; do
  printf '%s\t%s\t%s\n' "${names[$i]}" "${statuses[$i]}" "${durations[$i]}" >> "$steps_tsv"
done

write_manifest "$overall"
printf 'run-local-ci: manifest %s (result=%s)\n' "$out/$pr_head/manifest.json" "$overall"
if [ "$overall" != pass ]; then exit 1; fi
exit 0
