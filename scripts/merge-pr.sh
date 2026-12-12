#!/usr/bin/env bash































set -euo pipefail

readonly CSS_BUNDLE_CHECK="build-and-test"
readonly WEB_PATH_PREFIX="src/blazor/ArggonStores.Web/"
readonly HARNESS_CHECK="merge-harnesses"
readonly MERGE_PR_SCRIPT="scripts/merge-pr.sh"



usage() {
  awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"
}

fail_env() {
  echo "merge-pr: $*" >&2
  exit 3
}

blocked() {
  echo >&2
  echo "merge-pr: BLOCKED — $*" >&2
  echo "Fix the cause and re-run, or (if the check is genuinely broken) record why" >&2
  echo "on the work item before merging by hand. Never merge a red check silently:" >&2
  echo "ArggonManager/docs/runbooks/merge-pr.md" >&2
  exit 2
}

check_only=false
method="merge"
delete_branch=false
repo=""
pr=""
manifest=""

while [ "$#" -gt 0 ]; do
  case "$1" in
    --check-only) check_only=true ;;
    --method)
      [ "$#" -ge 2 ] || fail_env "--method needs a value"
      method="$2"
      shift
      ;;
    --delete-branch) delete_branch=true ;;
    --check-local)
      [ "$#" -ge 2 ] || fail_env "--check-local needs a manifest path"
      manifest="$2"
      shift
      ;;
    --repo)
      [ "$#" -ge 2 ] || fail_env "--repo needs a value"
      repo="$2"
      shift
      ;;
    -h | --help)
      usage
      exit 0
      ;;
    -*)
      fail_env "unknown option: $1"
      ;;
    *)
      [ -z "$pr" ] || fail_env "unexpected argument: $1 (one PR number or URL)"
      pr="$1"
      ;;
  esac
  shift
done

[ -n "$pr" ] || fail_env "a PR number or URL is required"
case "$method" in
  merge | squash | rebase) ;;
  *) fail_env "--method must be merge, squash or rebase" ;;
esac

normalize_path() {
  local value="$1" part
  local -a segments=() parts=()
  local IFS='/'
  read -r -a segments <<<"$value"
  for part in "${segments[@]}"; do
    case "$part" in
      "" | .) ;;
      ..)
        if [ "${#parts[@]}" -gt 0 ]; then
          unset "parts[$(( ${#parts[@]} - 1 ))]"
        fi
        ;;
      *) parts+=("$part") ;;
    esac
  done
  if [ "${#parts[@]}" -eq 0 ]; then
    printf '/\n'
    return
  fi
  printf '/%s\n' "${parts[*]}"
}

script_path="$0"
case "$script_path" in
  */*) ;;
  *) script_path="$(command -v -- "$script_path")" ;;
esac
repo_root="$(cd -- "$(dirname -- "$script_path")/.." && pwd -P)"

manifest_path=""
if [ -n "$manifest" ]; then
  case "$manifest" in
    /*) manifest_path="$manifest" ;;
    *) manifest_path="$repo_root/$manifest" ;;
  esac
  manifest_path="$(normalize_path "$manifest_path")"
  manifest_dir="$(dirname -- "$manifest_path")"
  if [ -d "$manifest_dir" ]; then
    manifest_path="$(cd -- "$manifest_dir" && pwd -P)/$(basename -- "$manifest_path")"
  fi
  case "$manifest_path" in
    "$repo_root"/*) ;;
    *) fail_env "--check-local must point inside ${repo_root}: $manifest" ;;
  esac
  [ ! -L "$manifest_path" ] || fail_env "--check-local must point at a regular file, not a symlink: $manifest"
fi

command -v gh >/dev/null 2>&1 || fail_env "'gh' not found in PATH"
command -v jq >/dev/null 2>&1 || fail_env "'jq' not found in PATH (used to read the check rollup)"
gh auth status >/dev/null 2>&1 || fail_env "gh is not authenticated (gh auth login)"




pr_json="$(gh pr view "$pr" --json number,title,url,state,isDraft,baseRefName,baseRefOid,headRefName,headRefOid,files ${repo:+--repo "$repo"})" \
  || fail_env "cannot read PR '$pr'"










checks_stdout="$(mktemp)"
checks_stderr="$(mktemp)"

trap 'rm -f "$checks_stdout" "$checks_stderr"' EXIT

checks_exit=0
gh pr checks "$pr" --json name,bucket,state,workflow,link ${repo:+--repo "$repo"} \
  >"$checks_stdout" 2>"$checks_stderr" || checks_exit=$?
checks_json="$(cat "$checks_stdout")"

if [ "$checks_exit" -ne 0 ]; then
  if grep -q 'no checks reported' "$checks_stderr"; then

    checks_json='[]'
  else
    fail_env "could not read the check rollup of PR '${pr}' (gh pr checks exited ${checks_exit}) —
refusing to merge on an unknown state; re-run once the API answers.
$(sed 's/^/  /' "$checks_stderr")"
  fi
fi
[ -n "$checks_json" ] && printf '%s' "$checks_json" | jq -e 'type == "array"' >/dev/null 2>&1 || fail_env "could not parse the check rollup of PR '${pr}' (gh pr checks exited ${checks_exit}) —
refusing to merge on an unknown state: $(printf '%.120s' "$checks_json")"

number="$(echo "$pr_json" | jq -r '.number')"
title="$(echo "$pr_json" | jq -r '.title')"
state="$(echo "$pr_json" | jq -r '.state')"
is_draft="$(echo "$pr_json" | jq -r '.isDraft')"
base="$(echo "$pr_json" | jq -r '.baseRefName')"
base_sha="$(echo "$pr_json" | jq -r '.baseRefOid')"
head_branch="$(echo "$pr_json" | jq -r '.headRefName')"
head_sha="$(echo "$pr_json" | jq -r '.headRefOid')"
url="$(echo "$pr_json" | jq -r '.url')"

gh_api_commit() {
  if [ -n "$repo" ]; then
    GH_REPO="$repo" gh api "repos/{owner}/{repo}/git/commits/$1"
  else
    gh api "repos/{owner}/{repo}/git/commits/$1"
  fi
}

gh_api_compare() {
  if [ -n "$repo" ]; then
    GH_REPO="$repo" gh api "repos/{owner}/{repo}/compare/$1...$2" --jq '.behind_by'
  else
    gh api "repos/{owner}/{repo}/compare/$1...$2" --jq '.behind_by'
  fi
}

if [ -n "$manifest" ]; then
  [ -f "$manifest_path" ] || blocked "local CI manifest is missing for PR #${number} at ${head_sha:0:8}:
  ${manifest_path}
Run scripts/ci/run-local-ci.sh --pr ${number}, then re-run this gate."

  manifest_json="$(cat "$manifest_path")"
  printf '%s' "$manifest_json" | jq -e '
    type == "object"
    and .schemaVersion == 1
    and (.head | type == "string" and length > 0)
    and (.tree | type == "string" and length > 0)
    and (.branch | type == "string")
    and (.result | type == "string")
    and (.steps | type == "array" and all(.[]; type == "object" and (.status | type == "string")))
    and (.toolVersions | type == "object")
    and (.e2e | type == "string")
    and (.createdAt | type == "string")
  ' >/dev/null 2>&1 || fail_env "local CI manifest is malformed (schemaVersion, head, tree, branch, result, steps, toolVersions, e2e and createdAt are required): ${manifest_path}"

  manifest_head="$(printf '%s' "$manifest_json" | jq -r '.head')"
  manifest_tree="$(printf '%s' "$manifest_json" | jq -r '.tree')"
  manifest_result="$(printf '%s' "$manifest_json" | jq -r '.result')"
  manifest_red_steps="$(printf '%s' "$manifest_json" | jq -r '[.steps[] | select(.status == "fail")] | length')"
  manifest_e2e="$(printf '%s' "$manifest_json" | jq -r '.e2e')"

  [ "$manifest_result" = "pass" ] || blocked "local CI manifest result is '${manifest_result}', not 'pass' for PR #${number}: ${manifest_path}"
  [ "$manifest_red_steps" = "0" ] && [ "$manifest_e2e" != "fail" ] \
    || blocked "local CI manifest contains a failed step or a failed E2E run for PR #${number}: ${manifest_path}"
  [ "$manifest_head" = "$head_sha" ] || blocked "local CI manifest is stale: head ${manifest_head:0:8} does not match PR head ${head_sha:0:8} for PR #${number}: ${manifest_path}"

  tree_json="$(gh_api_commit "$head_sha")" \
    || fail_env "cannot read the PR head tree for PR #${number}; refusing to trust the manifest without a tree match"
  pr_tree="$(printf '%s' "$tree_json" | jq -r '.tree.sha // empty')"
  [ -n "$pr_tree" ] || fail_env "the PR head tree could not be read for PR #${number}"
  [ "$manifest_tree" = "$pr_tree" ] || blocked "local CI manifest is stale: tree ${manifest_tree:0:8} does not match PR tree ${pr_tree:0:8} for PR #${number}: ${manifest_path}"

  echo "local gate: manifest matches PR #${number} head ${head_sha:0:8} / tree ${pr_tree:0:8} (result=pass)."
fi

touches_web="$(echo "$pr_json" | jq -r --arg p "$WEB_PATH_PREFIX" \
  '[.files[].path | select(startswith($p))] | length > 0')"


touches_merge_gate="$(echo "$pr_json" | jq -r --arg p "$MERGE_PR_SCRIPT" \
  '[.files[].path | select(. == $p)] | length > 0')"

draft_suffix=""
if [ "$is_draft" = "true" ]; then
  draft_suffix=", draft"
fi

echo "PR #${number}: ${title}"
echo "  ${head_branch} -> ${base} @ ${head_sha:0:8} (${state}${draft_suffix})"
echo "  ${url}"

if [ "$state" != "OPEN" ]; then
  blocked "PR #${number} is ${state}, not OPEN."
fi
if [ "$is_draft" = "true" ]; then
  blocked "PR #${number} is still a draft."
fi

[ -n "$base_sha" ] || fail_env "the base commit of PR #${number} could not be read; refusing to merge on an unknown state"
behind_by="$(gh_api_compare "$base_sha" "$head_sha")" \
  || fail_env "cannot compare the head of PR #${number} with ${base}; refusing to merge on an unknown state"
case "$behind_by" in
  '' | *[!0-9]*) fail_env "the comparison of the head of PR #${number} with ${base} has no commit count; refusing to merge on an unknown state" ;;
esac
if [ "$behind_by" -ne 0 ]; then
  blocked "PR #${number} is behind ${base}:
  commits on ${base} that the head does not have: ${behind_by}
  its checks ran on an older tree and say nothing about what the merge produces
  (PR #162 merged 49 behind master with every check green, and master failed).
Update the branch from ${base}, wait for the checks on the new head and re-run."
fi


echo
if [ "$(echo "$checks_json" | jq 'length')" -eq 0 ]; then



  echo "checks: NONE reported for this PR — merging with no CI verification."
  echo "  No workflow covers this branch (ArggonManager/docs/runbooks/merge-pr.md,"
  echo "  'Known limits'). Verified by hand that the diff needs no gate."
else
  echo "checks:"
  echo "$checks_json" | jq -r '.[] | "  \(.bucket | ascii_upcase)  \(.name)  (\(.workflow // "?"))  \(.link // "")"'
fi
echo






check_bucket() {
  echo "$checks_json" | jq -r --arg n "$1" \
    '[.[] | select(.name == $n or (.name | endswith("(" + $n + ")")) or (.name | endswith(" " + $n + ")")))][0].bucket // empty'
}

not_passing="$(echo "$checks_json" | jq -r '[.[] | select(.bucket != "pass")] | .[] | "\(.bucket) \(.name)"')"


failing="$(echo "$not_passing" | grep -vE '^(pending|skipping) ' || true)"
pending="$(echo "$not_passing" | grep '^pending ' || true)"
skipped="$(echo "$not_passing" | grep '^skipping ' || true)"

if [ -n "$pending" ]; then
  blocked "checks still pending on this head:
$(printf '  %s\n' "$pending")
Wait for them (gh pr checks <pr> --watch) and re-run."
fi
if [ -n "$failing" ]; then
  blocked "failing/cancelled checks on this head:
$(printf '  %s\n' "$failing")
A red check is never merged (PR #514 shipped a stale Tailwind bundle this way)."
fi
if [ -n "$skipped" ]; then


  echo "note: skipped by their own job conditions (not failures):"
  printf '  %s\n' "$skipped"
  echo
fi






css_bucket="$(check_bucket "$CSS_BUNDLE_CHECK")"
if [ "$touches_web" = "true" ]; then
  if [ -z "$css_bucket" ]; then
    blocked "this PR changes ${WEB_PATH_PREFIX}** but no '${CSS_BUNDLE_CHECK}' check ran —
the drift gate never ran, so a stale Tailwind bundle would merge undetected.
Check the workflow path filter and re-run it."
  fi
  if [ "$css_bucket" != "pass" ]; then
    blocked "the '${CSS_BUNDLE_CHECK}' drift gate is '${css_bucket}' on this head —
regenerate the bundle and push it:
  cd src/blazor/ArggonStores.Web && npm ci && npm run build:css"
  fi
  echo "drift gate: ${CSS_BUNDLE_CHECK} passed for a web change."
elif [ -z "$css_bucket" ]; then
  echo "drift gate: no web files changed, so '${CSS_BUNDLE_CHECK}' is not required."
fi








harness_bucket="$(check_bucket "$HARNESS_CHECK")"
if [ "$touches_merge_gate" = "true" ]; then
  if [ -z "$harness_bucket" ]; then
    blocked "this PR changes ${MERGE_PR_SCRIPT} but no '${HARNESS_CHECK}' check ran on this head —
the gate's behaviour harness never ran, so this very change would merge unverified.
Check the workflow path filter and re-run it."
  fi
  if [ "$harness_bucket" != "pass" ]; then
    blocked "the '${HARNESS_CHECK}' behaviour harness is '${harness_bucket}' on this head —
run it locally and fix the gate before merging:
  ./scripts/tests/merge-pr.test.sh"
  fi
  echo "self-gate: ${HARNESS_CHECK} passed for a ${MERGE_PR_SCRIPT} change."
elif [ -z "$harness_bucket" ]; then
  echo "self-gate: ${MERGE_PR_SCRIPT} unchanged, so '${HARNESS_CHECK}' is not required."
fi

if [ "$check_only" = "true" ]; then
  echo
  echo "merge-pr: gate PASSED (--check-only: nothing was merged)."
  exit 0
fi

echo
echo "merge-pr: merging PR #${number} with a ${method} commit (head pinned to ${head_sha:0:8})..."
merge_flags=("--${method}" "--match-head-commit" "$head_sha")
if [ "$delete_branch" = "true" ]; then
  merge_flags+=("--delete-branch")
fi
gh pr merge "$number" "${merge_flags[@]}" ${repo:+--repo "$repo"}
echo "merge-pr: merged."
