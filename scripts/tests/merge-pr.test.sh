#!/usr/bin/env bash
# Behaviour tests for scripts/merge-pr.sh — the merge gate
# (bug-css-bundle-gate-not-enforced-at-merge).
#
# Run from anywhere:
#   scripts/tests/merge-pr.test.sh            # optional arg: path to the repo root
#
# The gate exists because this repository cannot enforce required checks
# server-side, so its own logic is the enforcement point — untested, it would rot
# into a gate that merges what it was written to refuse. Every branch it decides on
# is exercised here:
#
#   * verdicts from the rollup: red, cancelled-ish buckets, pending, skipped jobs;
#   * a Blazor-web change with no `css-bundle` run at all (blocked);
#   * the self-gate: a `scripts/merge-pr.sh` change with no `merge-pr-harness`
#     run at all (blocked), a red or pending one (blocked), a green one
#     (passes), and the script unchanged (no harness required);
#   * the legitimate empty rollup (`gh pr checks` exits 1 with
#     "no checks reported" — accepted, with a loud note);
#   * read failures (HTTP 500/401, garbage or empty output at exit 0) → fail
#     closed, exit 3, nothing merged;
#   * the merge itself: strategy flags and the pinned `--match-head-commit`.
#
# Hermetic by construction: a fake `gh` shim on PATH replays canned
# stdout/stderr/exit per case (no network, no gh auth, no GitHub state), every
# fixture lives under a mktemp dir removed on exit, nothing is written outside
# it, and each case asserts that a non-zero gate verdict never reached
# `gh pr merge`. Needs only bash + jq.
#
# Deliberately no `set -e`: a battery that aborts halfway hides how far it got.
# Every case runs, failures are listed, and the exit code is 1 if any failed.
#
# To add a case: mk_case <name> <pr.json> <checks.stdout> <checks.exit> <checks.stderr>
# then run <name> <expected-exit> [--check-only].

set -uo pipefail

ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
GATE="$ROOT/scripts/merge-pr.sh"

if [ ! -x "$GATE" ]; then
  echo "merge-pr.test.sh: $GATE is missing or not executable" >&2
  exit 1
fi
if ! command -v jq >/dev/null 2>&1; then
  echo "merge-pr.test.sh: 'jq' not found in PATH (the fake gh does not need a real one)" >&2
  exit 1
fi

TMPROOT="$(mktemp -d "${TMPDIR:-/tmp}/merge-pr-test.XXXXXX")"
# shellcheck disable=SC2064  # expand TMPROOT now, not at trap time
trap 'rm -rf -- "$TMPROOT"' EXIT
SHIM_DIR="$TMPROOT/bin"
mkdir -p "$SHIM_DIR"

# The fake gh: `auth status` always succeeds, `pr view` replays the PR fixture,
# `pr checks` replays stdout/stderr/exit separately (they are indistinguishable
# by exit code alone — that is the whole point of the fail-closed rule), and
# `pr merge` records its arguments instead of merging.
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
esac
echo "fake gh: unhandled: $*" >&2
exit 1
SHIM
chmod +x "$SHIM_DIR/gh"

TOTAL=0
PASSED=0
FAILED_CASES=()

mk_case() { # name, pr.json, checks.stdout, checks.exit, checks.stderr
  local name="$1" pr_json="$2" stdout="$3" rc="$4" stderr="$5"
  CASE_DIR="$TMPROOT/cases/$name"
  mkdir -p "$CASE_DIR"
  printf '%s' "$pr_json" >"$CASE_DIR/pr.json"
  printf '%s' "$stdout" >"$CASE_DIR/checks.stdout"
  printf '%s\n' "$rc" >"$CASE_DIR/checks.exit"
  printf '%s' "$stderr" >"$CASE_DIR/checks.stderr"
}

run() { # case, expect_exit, args...
  local name="$1" expect="$2"
  shift 2
  TOTAL=$((TOTAL + 1))

  local merge_log="$TMPROOT/merge.log"
  : >"$merge_log"
  local out rc merged="no" problems=""
  out="$(CASE_DIR="$TMPROOT/cases/$name" MERGE_LOG="$merge_log" \
    PATH="$SHIM_DIR:$PATH" "$GATE" "$@" 900 2>&1)"
  rc=$?
  [ -s "$merge_log" ] && merged="$(cat "$merge_log")"

  [ "$rc" != "$expect" ] && problems="exit $rc != expected $expect"
  # A gate that refuses must never have called the merge.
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
RELEASE_OK='[{"bucket":"pass","name":"ci","state":"SUCCESS","workflow":"ci","link":"l"},{"bucket":"pass","name":"e2e","state":"SUCCESS","workflow":"ci","link":"l"},{"bucket":"skipping","name":"deploy","state":"SKIPPED","workflow":"ci","link":"l"}]'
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

# --- verdicts read from the rollup (gh exits 0) ---------------------------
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

# --- Azure Pipelines GitHub App check-run names: `<pipeline> (<job>)` ------
mk_case azp-green-web "$(pr_open_web)" "$AZP_PASS_WEB" 0 ""
mk_case azp-red-css-staged "$(pr_open_web)" "$AZP_FAIL_WEB" 0 ""
mk_case azp-skipped-harness-on-script "$(pr_open_script)" "$AZP_SKIP_HARNESS" 0 ""
mk_case azp-green-harness-on-script "$(pr_open_script)" "$AZP_PASS_HARNESS" 0 ""
run azp-green-web 0 --check-only
run azp-red-css-staged 2 --check-only
run azp-skipped-harness-on-script 2 --check-only # skipped is not a pass for a gated check
run azp-green-harness-on-script 0 --check-only

# --- the legitimate empty rollup: gh exits 1, stderr says "no checks" -----
mk_case no-checks-tracker "$(pr_open_tracker)" "" 1 "no checks reported on the 'chore/y' branch"
mk_case no-checks-web "$(pr_open_web)" "" 1 "no checks reported on the 'feat/x' branch"
mk_case no-checks-script "$(pr_open_script)" "" 1 "no checks reported on the 'feat/g' branch"
run no-checks-tracker 0 --check-only # accepted: loud note, merged unverified
run no-checks-web 2 --check-only     # web change with no gate at all -> blocked
run no-checks-script 2 --check-only  # gate change with no checks at all: the harness never ran -> blocked

# --- the self-gate: a scripts/merge-pr.sh change must carry a green -------
# --- merge-pr-harness run on its head (task-gate-require-harness-check) ---
mk_case harness-never-ran-on-script "$(pr_open_script)" "$NO_CSS" 0 ""
mk_case red-harness-on-script "$(pr_open_script)" "$HARNESS_FAIL" 0 ""
mk_case pending-harness-on-script "$(pr_open_script)" "$HARNESS_PENDING" 0 ""
mk_case green-script-change "$(pr_open_script)" "$HARNESS_PASS_ALL" 0 ""
mk_case script-unchanged-no-harness "$(pr_open_tracker)" "$NO_CSS" 0 ""
run harness-never-ran-on-script 2 --check-only # presence required, not just greenness
run red-harness-on-script 2 --check-only
run pending-harness-on-script 2 --check-only
run green-script-change 0 --check-only
run script-unchanged-no-harness 0 --check-only # script not in the diff -> no harness required

# --- read failures: fail CLOSED (exit 3), on the probe and on the merge --
mk_case read-500-tracker "$(pr_open_tracker)" "" 1 "HTTP 500: Internal Server Error (https://api.github.com/graphql)"
mk_case read-401-tracker "$(pr_open_tracker)" "" 1 "HTTP 401: Bad credentials (https://api.github.com/graphql)
Try authenticating with:  gh auth login -h github.com"
mk_case read-garbage-web "$(pr_open_web)" "not json at all" 0 ""
mk_case read-empty-web "$(pr_open_web)" "" 0 ""
run read-500-tracker 3 --check-only
run read-401-tracker 3 --check-only
run read-garbage-web 3 --check-only
run read-empty-web 3 --check-only
run read-500-tracker 3 # real merge path: gh pr merge must never be reached
run read-401-tracker 3

# --- the merge itself ----------------------------------------------------
run green-web 0
run green-web 0 --method squash --delete-branch
run green-script-change 0 # a green harness on a gate change reaches the merge

# Prod checks 2/12/13/14/15 split by resource: environment production 2/12/15,
# service connection arggonstores-prod-azure 13 (plus Branch control 4),
# variable group arggonstores-prod 14 (plus Branch control 6).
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
