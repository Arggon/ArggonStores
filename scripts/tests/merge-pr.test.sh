#!/usr/bin/env bash


































set -uo pipefail

ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
GATE="$ROOT/scripts/merge-pr.sh"
HEAD_WEB='aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
HEAD_STALE='3333333333333333333333333333333333333333'
TREE_OK='1111111111111111111111111111111111111111'
TREE_STALE='2222222222222222222222222222222222222222'

if [ ! -x "$GATE" ]; then
  echo "merge-pr.test.sh: $GATE is missing or not executable" >&2
  exit 1
fi
if ! command -v jq >/dev/null 2>&1; then
  echo "merge-pr.test.sh: 'jq' not found in PATH (the fake gh does not need a real one)" >&2
  exit 1
fi

TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/merge-pr-test.XXXXXX")"

trap 'rm -rf -- "$TMPROOT"' EXIT
SHIM_DIR="$TMPROOT/bin"
mkdir -p "$SHIM_DIR"





cat >"$SHIM_DIR/gh" <<'SHIM'
#!/usr/bin/env bash
case "$1 $2" in
  "auth status") exit 0 ;;
  "pr view")
    cat "$CASE_DIR/pr.json"
    exit 0
    ;;
  "pr checks")
    [ -f "$CASE_DIR/checks.stdout" ] && cat "$CASE_DIR/checks.stdout"
    [ -f "$CASE_DIR/checks.stderr" ] && cat "$CASE_DIR/checks.stderr" >&2
    exit "$(cat "$CASE_DIR/checks.exit" 2>/dev/null || echo 0)"
    ;;
  "pr merge")
    shift 2
    printf '%s\n' "$*" >>"$MERGE_LOG"
    exit 0
    ;;
  api\ *)
    cat "$CASE_DIR/tree.json"
    exit 0
    ;;
esac
echo "fake gh: unhandled: $*" >&2
exit 1
SHIM
chmod +x "$SHIM_DIR/gh"

TOTAL=0
PASSED=0
FAILED_CASES=()

mk_case() {
  local name="$1" pr_json="$2" stdout="$3" rc="$4" stderr="$5"
  CASE_DIR="$TMPROOT/cases/$name"
  mkdir -p "$CASE_DIR"
  printf '%s' "$pr_json" >"$CASE_DIR/pr.json"
  printf '%s' "$stdout" >"$CASE_DIR/checks.stdout"
  printf '%s\n' "$rc" >"$CASE_DIR/checks.exit"
  printf '%s' "$stderr" >"$CASE_DIR/checks.stderr"
  printf '{"tree":{"sha":"%s"}}\n' "$TREE_OK" >"$CASE_DIR/tree.json"
}

mk_local_manifest() {
  local name="$1" head="$2" tree="$3" result="${4:-pass}"
  local dir="$TMPROOT/cases/$name/repo/artifacts/local-ci/$head"
  mkdir -p "$dir"
  printf '{"schemaVersion":1,"head":"%s","tree":"%s","branch":"dev","result":"%s","steps":[{"name":"build","status":"pass","durationSec":42}],"toolVersions":{"dotnet":"10.0.100"},"e2e":"skipped","createdAt":"2026-11-25T20:00:00Z"}\n' \
    "$head" "$tree" "$result" >"$dir/manifest.json"
  printf 'artifacts/local-ci/%s/manifest.json' "$head"
}

run() {
  local name="$1" expect="$2"
  shift 2
  TOTAL=$((TOTAL + 1))

  local gate_link="$TMPROOT/cases/$name/repo/scripts/merge-pr.sh"
  mkdir -p "$(dirname "$gate_link")"
  ln -sf "$GATE" "$gate_link"

  local merge_log="$TMPROOT/merge.log"
  : >"$merge_log"
  local out rc merged="no" problems=""
  out="$(CASE_DIR="$TMPROOT/cases/$name" MERGE_LOG="$merge_log" \
    PATH="$SHIM_DIR:$PATH" "$gate_link" "$@" 900 2>&1)"
  rc=$?
  [ -s "$merge_log" ] && merged="$(cat "$merge_log")"

  [ "$rc" != "$expect" ] && problems="exit $rc != expected $expect"

  if [ "$expect" != "0" ] && [ "$merged" != "no" ]; then
    problems="$problems; MERGED WHILE BLOCKED ($merged)"
  fi

  printf '\n=== %s (expect exit %s) ===\n%s\n' "$name" "$expect" "$(sed 's/^/  /' <<<"$out")"
  if [ -z "$problems" ]; then
    printf '  merged: %s\n  PASS\n' "$merged"
    PASSED=$((PASSED + 1))
  else
    printf '  merged: %s\n  FAIL: %s\n' "$merged" "$problems"
    FAILED_CASES+=("$name: $problems")
  fi
}

PASS_ALL='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"},{"bucket":"pass","name":"css-bundle","state":"SUCCESS","workflow":"css-bundle","link":"l"}]'
CSS_FAIL='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"},{"bucket":"fail","name":"css-bundle","state":"FAILURE","workflow":"css-bundle","link":"l"}]'
CSS_PENDING='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"},{"bucket":"pending","name":"css-bundle","state":"","workflow":"css-bundle","link":"l"}]'
NO_CSS='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"}]'
TRACKER_FAIL='[{"bucket":"fail","name":"tasks-validate","state":"FAILURE","workflow":"arggon","link":"l"}]'
RELEASE_OK='[{"bucket":"pass","name":"ci","state":"SUCCESS","workflow":"ci","link":"l"},{"bucket":"skipping","name":"deploy","state":"SKIPPED","workflow":"ci","link":"l"}]'
HARNESS_PASS_ALL='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"},{"bucket":"pass","name":"merge-pr-harness","state":"SUCCESS","workflow":"merge-pr-harness","link":"l"}]'
HARNESS_FAIL='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"},{"bucket":"fail","name":"merge-pr-harness","state":"FAILURE","workflow":"merge-pr-harness","link":"l"}]'
HARNESS_PENDING='[{"bucket":"pass","name":"tasks-validate","state":"SUCCESS","workflow":"arggon","link":"l"},{"bucket":"pending","name":"merge-pr-harness","state":"","workflow":"merge-pr-harness","link":"l"}]'
AZP_PASS_WEB='[{"bucket":"pass","name":"ArggonStores","state":"SUCCESS","workflow":"","link":"l"},{"bucket":"pass","name":"ArggonStores (tasks-validate)","state":"SUCCESS","workflow":"","link":"l"},{"bucket":"pass","name":"ArggonStores (css-bundle)","state":"SUCCESS","workflow":"","link":"l"}]'
AZP_FAIL_WEB='[{"bucket":"fail","name":"ArggonStores","state":"FAILURE","workflow":"","link":"l"},{"bucket":"fail","name":"ArggonStores (Checks css-bundle)","state":"FAILURE","workflow":"","link":"l"}]'
AZP_SKIP_HARNESS='[{"bucket":"pass","name":"ArggonStores","state":"SUCCESS","workflow":"","link":"l"},{"bucket":"skipping","name":"ArggonStores (merge-pr-harness)","state":"SKIPPED","workflow":"","link":"l"}]'
AZP_PASS_HARNESS='[{"bucket":"pass","name":"ArggonStores","state":"SUCCESS","workflow":"","link":"l"},{"bucket":"pass","name":"ArggonStores (merge-pr-harness)","state":"SUCCESS","workflow":"","link":"l"}]'

pr_open_web() {
  printf '{"number":900,"title":"web change","url":"u","state":"OPEN","isDraft":false,"baseRefName":"dev","headRefName":"feat/x","headRefOid":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","files":[{"path":"src/blazor/ArggonStores.Web/Pages/Inventory.razor"}]}'
}
pr_open_tracker() {
  printf '{"number":901,"title":"tracker only","url":"u","state":"OPEN","isDraft":false,"baseRefName":"dev","headRefName":"chore/y","headRefOid":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","files":[{"path":"ArggonManager/docs/engineering.md"}]}'
}
pr_open_release() {
  printf '{"number":902,"title":"release dev -> master","url":"u","state":"OPEN","isDraft":false,"baseRefName":"master","headRefName":"dev","headRefOid":"cccccccccccccccccccccccccccccccccccccccc","files":[{"path":"src/api/x.cs"}]}'
}
pr_draft() {
  printf '{"number":903,"title":"draft","url":"u","state":"OPEN","isDraft":true,"baseRefName":"dev","headRefName":"feat/z","headRefOid":"dddddddddddddddddddddddddddddddddddddddd","files":[{"path":"README.md"}]}'
}
pr_open_script() {
  printf '{"number":904,"title":"gate change","url":"u","state":"OPEN","isDraft":false,"baseRefName":"dev","headRefName":"feat/g","headRefOid":"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee","files":[{"path":"scripts/merge-pr.sh"}]}'
}


mk_case red-css-on-web "$(pr_open_web)" "$CSS_FAIL" 0 ""
mk_case pending-css-on-web "$(pr_open_web)" "$CSS_PENDING" 0 ""
mk_case css-never-ran-on-web "$(pr_open_web)" "$NO_CSS" 0 ""
mk_case green-web "$(pr_open_web)" "$PASS_ALL" 0 ""
mk_case red-tracker-only "$(pr_open_tracker)" "$TRACKER_FAIL" 0 ""
mk_case release-with-skips "$(pr_open_release)" "$RELEASE_OK" 0 ""
mk_case draft "$(pr_draft)" "$PASS_ALL" 0 ""
run red-css-on-web 2 --check-only
run pending-css-on-web 2 --check-only
run css-never-ran-on-web 2 --check-only
run green-web 0 --check-only
run red-tracker-only 2 --check-only
run release-with-skips 0 --check-only
run draft 2 --check-only


mk_case azp-green-web "$(pr_open_web)" "$AZP_PASS_WEB" 0 ""
mk_case azp-red-css-staged "$(pr_open_web)" "$AZP_FAIL_WEB" 0 ""
mk_case azp-skipped-harness-on-script "$(pr_open_script)" "$AZP_SKIP_HARNESS" 0 ""
mk_case azp-green-harness-on-script "$(pr_open_script)" "$AZP_PASS_HARNESS" 0 ""
run azp-green-web 0 --check-only
run azp-red-css-staged 2 --check-only
run azp-skipped-harness-on-script 2 --check-only
run azp-green-harness-on-script 0 --check-only


mk_case no-checks-tracker "$(pr_open_tracker)" "" 1 "no checks reported on the 'chore/y' branch"
mk_case no-checks-web "$(pr_open_web)" "" 1 "no checks reported on the 'feat/x' branch"
mk_case no-checks-script "$(pr_open_script)" "" 1 "no checks reported on the 'feat/g' branch"
run no-checks-tracker 0 --check-only
run no-checks-web 2 --check-only
run no-checks-script 2 --check-only



mk_case harness-never-ran-on-script "$(pr_open_script)" "$NO_CSS" 0 ""
mk_case red-harness-on-script "$(pr_open_script)" "$HARNESS_FAIL" 0 ""
mk_case pending-harness-on-script "$(pr_open_script)" "$HARNESS_PENDING" 0 ""
mk_case green-script-change "$(pr_open_script)" "$HARNESS_PASS_ALL" 0 ""
mk_case script-unchanged-no-harness "$(pr_open_tracker)" "$NO_CSS" 0 ""
run harness-never-ran-on-script 2 --check-only
run red-harness-on-script 2 --check-only
run pending-harness-on-script 2 --check-only
run green-script-change 0 --check-only
run script-unchanged-no-harness 0 --check-only


mk_case local-match "$(pr_open_web)" "$PASS_ALL" 0 ""
local_match_path="$(mk_local_manifest local-match "$HEAD_WEB" "$TREE_OK")"
run local-match 0 --check-only --check-local "$local_match_path"
run local-match 0 --check-local "$local_match_path"

mk_case local-stale-head "$(pr_open_web)" "$PASS_ALL" 0 ""
local_stale_head_path="$(mk_local_manifest local-stale-head "$HEAD_STALE" "$TREE_OK")"
run local-stale-head 2 --check-only --check-local "$local_stale_head_path"

mk_case local-stale-tree "$(pr_open_web)" "$PASS_ALL" 0 ""
local_stale_tree_path="$(mk_local_manifest local-stale-tree "$HEAD_WEB" "$TREE_STALE")"
printf '{"tree":{"sha":"%s"}}\n' "$TREE_OK" >"$TMPROOT/cases/local-stale-tree/tree.json"
run local-stale-tree 2 --check-only --check-local "$local_stale_tree_path"

mk_case local-red "$(pr_open_web)" "$PASS_ALL" 0 ""
local_red_path="$(mk_local_manifest local-red "$HEAD_WEB" "$TREE_OK" fail)"
run local-red 2 --check-only --check-local "$local_red_path"

mk_case local-failed-step "$(pr_open_web)" "$PASS_ALL" 0 ""
local_failed_step_path="$(mk_local_manifest local-failed-step "$HEAD_WEB" "$TREE_OK")"
local_failed_step_file="$TMPROOT/cases/local-failed-step/repo/$local_failed_step_path"
jq '.steps[0].status = "fail"' "$local_failed_step_file" >"$local_failed_step_file.new"
mv "$local_failed_step_file.new" "$local_failed_step_file"
run local-failed-step 2 --check-only --check-local "$local_failed_step_path"

mk_case local-missing "$(pr_open_web)" "$PASS_ALL" 0 ""
run local-missing 2 --check-only --check-local "artifacts/local-ci/$HEAD_WEB/manifest.json"

mk_case local-malformed "$(pr_open_web)" "$PASS_ALL" 0 ""
local_malformed_path="$(mk_local_manifest local-malformed "$HEAD_WEB" "$TREE_OK")"
printf 'not json at all\n' >"$TMPROOT/cases/local-malformed/repo/$local_malformed_path"
run local-malformed 3 --check-only --check-local "$local_malformed_path"

mk_case local-outside "$(pr_open_web)" "$PASS_ALL" 0 ""
mkdir -p "$TMPROOT/outside"
printf '{"schemaVersion":1,"head":"%s","tree":"%s","result":"pass"}\n' "$HEAD_WEB" "$TREE_OK" >"$TMPROOT/outside/manifest.json"
run local-outside 3 --check-only --check-local "$TMPROOT/outside/manifest.json"
run local-outside 3 --check-only --check-local "../../../outside/manifest.json"


mk_case read-500-tracker "$(pr_open_tracker)" "" 1 "HTTP 500: Internal Server Error (https://api.github.com/graphql)"
mk_case read-401-tracker "$(pr_open_tracker)" "" 1 "HTTP 401: Bad credentials (https://api.github.com/graphql)
Try authenticating with:  gh auth login -h github.com"
mk_case read-garbage-web "$(pr_open_web)" "not json at all" 0 ""
mk_case read-empty-web "$(pr_open_web)" "" 0 ""
run read-500-tracker 3 --check-only
run read-401-tracker 3 --check-only
run read-garbage-web 3 --check-only
run read-empty-web 3 --check-only
run read-500-tracker 3
run read-401-tracker 3


run green-web 0
run green-web 0 --method squash --delete-branch
run green-script-change 0




TOTAL=$((TOTAL + 1))
if grep -q 'checks 2/12/13/14/15 still apply' "$GATE" \
  && grep -q 'environment production: 2 Approval, 12 Branch control master, 15 ExclusiveLock' "$GATE" \
  && grep -q 'service connection arggonstores-prod-azure: 13 Approval, plus Branch control 4' "$GATE" \
  && grep -q 'variable group arggonstores-prod: 14 Approval, plus Branch control 6' "$GATE"; then
  printf '\n=== stale-env-check-ids (static) ===\n  PASS\n'
  PASSED=$((PASSED + 1))
else
  printf '\n=== stale-env-check-ids (static) ===\n  FAIL: merge-pr.sh must split checks 2/12/13/14/15 by resource (environment production 2 Approval / 12 Branch control master / 15 ExclusiveLock; service connection arggonstores-prod-azure 13 Approval plus Branch control 4; variable group arggonstores-prod 14 Approval plus Branch control 6)\n'
  FAILED_CASES+=("stale-env-check-ids")
fi

printf '\nmerge-pr.test.sh: %d cases, %d passed, %d failed\n' "$TOTAL" "$PASSED" "$((${#FAILED_CASES[@]}))"
for failure in "${FAILED_CASES[@]}"; do
  printf '  FAILED %s\n' "$failure"
done
[ "$TOTAL" -gt 0 ] && [ "${#FAILED_CASES[@]}" -eq 0 ]
