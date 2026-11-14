#!/usr/bin/env bash
# Decide whether a merge push (master, or dev since
# task-ci-reuse-pr-result-on-dev-pushes) may reuse the CI result of the PR build
# that already tested the exact same tree (task-ci-master-reuse-pr-result).
#
# Prints reused=true|false and, on a match, the PR build id, as Azure Pipelines
# output variables (step name `match` in azure-pipelines.yml):
#   ##vso[task.setvariable variable=reused;isOutput=true]true|false
#   ##vso[task.setvariable variable=build;isOutput=true]<id>
#
# FAIL-SAFE: every doubt answers reused=false, which runs the full ci + e2e as
# before. The script always exits 0; it can only ever SKIP work when ALL of
# these hold:
#   1. HEAD is a two-parent merge commit (a GitHub "merge" of a PR).
#   2. The most recent COMPLETED pull-request build of this pipeline whose PR
#      head is HEAD^2, whose target is REUSE_TARGET_BRANCH and whose source is
#      NOT a fork (triggerInfo pr.isFork must be exactly "False") SUCCEEDED.
#   3. That build's tested commit (the refs/pull/N/merge commit) has exactly
#      the same git tree as HEAD, so the code, tests and this pipeline file are
#      byte-identical to what was tested. The PR build records that tree as the
#      build tag `tested-tree-<sha>` (the `diff` step of the `ci` job), so this job needs no
#      GitHub credential: the repo is private and the old `git fetch` of the
#      tested commit needed `persistCredentials: true`, which left the GitHub
#      token in .git/config on the shared self-hosted box (#688). Exactly one
#      such tag must exist and equal HEAD's tree; if the tested commit happens
#      to be in the local clone, its real tree must match too. Nothing is
#      fetched. A PR build without the tag (older than #688) never counts.
#   4. That build really ran the suites: its `Test` and `Run E2E tests` steps
#      SUCCEEDED (a short-circuited / skipped run never counts).
# The deploy stage and its `production` approval are untouched.
#
# Env (predefined pipeline variables, mapped by Azure Pipelines):
#   SYSTEM_ACCESSTOKEN (mapped explicitly), SYSTEM_COLLECTIONURI,
#   SYSTEM_TEAMPROJECTID, SYSTEM_DEFINITIONID.
#   Optional: REUSE_HEAD (default HEAD) and REUSE_TARGET_BRANCH (default
#   "master"; the branch HEAD was pushed into, e.g. "dev"). A "refs/heads/"
#   prefix is accepted and stripped, so the pipeline can pass
#   $(Build.SourceBranch) directly.
set -uo pipefail

decide() {
  echo "##vso[task.setvariable variable=reused;isOutput=true]$1"
  echo "##vso[task.setvariable variable=build;isOutput=true]${2:-}"
  echo "reuse-pr-result: reused=$1${2:+ (PR build $2)}${3:+ — $3}"
  exit 0
}

head_ref="${REUSE_HEAD:-HEAD}"
# The branch HEAD was pushed into. Normalize so `refs/heads/dev` and `dev` are
# the same target; default master keeps the original behavior for older callers.
target_branch="${REUSE_TARGET_BRANCH:-master}"
target_branch="${target_branch#refs/heads/}"
for v in SYSTEM_ACCESSTOKEN SYSTEM_COLLECTIONURI SYSTEM_TEAMPROJECTID SYSTEM_DEFINITIONID; do
  [ -n "${!v:-}" ] || decide false "" "missing $v"
done
command -v jq >/dev/null 2>&1 || decide false "" "jq not found"

head_sha="$(git rev-parse --verify "${head_ref}^{commit}" 2>/dev/null)" || decide false "" "cannot resolve $head_ref"
parents="$(git rev-list --parents -n 1 "$head_sha" | cut -d' ' -f2-)"
set -- $parents
[ "$#" -eq 2 ] || decide false "" "HEAD $head_sha is not a two-parent merge commit"
pr_head="$2"
head_tree="$(git rev-parse "${head_sha}^{tree}")" || decide false "" "cannot read HEAD tree"

api="${SYSTEM_COLLECTIONURI%/}/${SYSTEM_TEAMPROJECTID}/_apis/build"
# The token goes to curl as a config file on stdin (`-K -`), never on its command
# line: argv is readable by every process on the agent host while curl runs.
# printf is a bash builtin, so it adds no process of its own.
get() { printf 'user = ":%s"\n' "$SYSTEM_ACCESSTOKEN" | curl -fsS --max-time 30 -K - "$1"; }

builds="$(get "${api}/builds?definitions=${SYSTEM_DEFINITIONID}&reasonFilter=pullRequest&statusFilter=completed&queryOrder=finishTimeDescending&\$top=50&api-version=7.1")" \
  || decide false "" "build list API failed"
printf '%s' "$builds" | jq -e '.value | type == "array"' >/dev/null 2>&1 \
  || decide false "" "build list API returned no build list (auth or permissions?)"

# Most recent completed PR build for this exact PR head targeting $target_branch.
candidate="$(printf '%s' "$builds" | jq -c --arg sha "$pr_head" --arg target "$target_branch" '
  [ .value[]
    | select(.triggerInfo["pr.sourceSha"] == $sha)
    | select(.triggerInfo["pr.isFork"] == "False")
    | select((.parameters // "{}" | fromjson | .["system.pullRequest.targetBranch"]) == $target)
  ] | first // empty' 2>/dev/null)"
[ -n "$candidate" ] || decide false "" "no completed non-fork PR build of $pr_head into $target_branch"

build_id="$(printf '%s' "$candidate" | jq -r '.id')"
result="$(printf '%s' "$candidate" | jq -r '.result')"
tested_sha="$(printf '%s' "$candidate" | jq -r '.sourceVersion')"
[ "$result" = "succeeded" ] || decide false "" "latest PR build $build_id for $pr_head is '$result'"

# The tested merge commit must have the very same tree as HEAD. Read the tree
# the PR build recorded for itself (build tag); never fetch (no credential).
tags="$(printf '%s' "$candidate" | jq -r '[(.tags // [])[] | select(type == "string" and test("^tested-tree-[0-9a-f]{40}$"))] | if length == 1 then .[0] else "" end' 2>/dev/null)"
[ -n "$tags" ] || decide false "" "PR build $build_id has no single tested-tree tag (built before #688?)"
tested_tree="${tags#tested-tree-}"
if git cat-file -e "${tested_sha}^{commit}" 2>/dev/null; then
  local_tree="$(git rev-parse "${tested_sha}^{tree}" 2>/dev/null)" || decide false "" "cannot read tree of $tested_sha"
  [ "$local_tree" = "$tested_tree" ] || decide false "" "PR build $build_id tag says $tested_tree but $tested_sha has tree $local_tree"
fi
[ "$tested_tree" = "$head_tree" ] \
  || decide false "" "tree differs from PR build $build_id ($tested_tree vs $head_tree): $target_branch moved after that build"

# And the suites must have actually run and passed there.
timeline="$(get "${api}/builds/${build_id}/timeline?api-version=7.1")" || decide false "" "timeline API failed"
for step in "Test" "Run E2E tests"; do
  r="$(printf '%s' "$timeline" | jq -r --arg n "$step" '[.records[] | select(.type == "Task" and .name == $n) | .result] | if length == 0 then "missing" elif all(. == "succeeded") then "succeeded" else (map(select(. != "succeeded")) | first) end' 2>/dev/null)"
  [ "$r" = "succeeded" ] || decide false "" "step '$step' in PR build $build_id is '$r'"
done

decide true "$build_id" "tree $head_tree was fully tested by PR build $build_id ($tested_sha)"
