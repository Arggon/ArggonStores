#!/usr/bin/env bash





































set -uo pipefail

decide() {
  echo "##vso[task.setvariable variable=reused;isOutput=true]$1"
  echo "##vso[task.setvariable variable=build;isOutput=true]${2:-}"
  echo "reuse-pr-result: reused=$1${2:+ (PR build $2)}${3:+ — $3}"
  exit 0
}

head_ref="${REUSE_HEAD:-HEAD}"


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



get() { printf 'user = ":%s"\n' "$SYSTEM_ACCESSTOKEN" | curl -fsS --max-time 30 -K - "$1"; }

builds="$(get "${api}/builds?definitions=${SYSTEM_DEFINITIONID}&reasonFilter=pullRequest&statusFilter=completed&queryOrder=finishTimeDescending&\$top=50&api-version=7.1")" \
  || decide false "" "build list API failed"
printf '%s' "$builds" | jq -e '.value | type == "array"' >/dev/null 2>&1 \
  || decide false "" "build list API returned no build list (auth or permissions?)"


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



tags="$(printf '%s' "$candidate" | jq -r '[(.tags // [])[] | select(type == "string" and test("^tested-tree-[0-9a-f]{40}$"))] | if length == 1 then .[0] else "" end' 2>/dev/null)"
[ -n "$tags" ] || decide false "" "PR build $build_id has no single tested-tree tag (built before #688?)"
tested_tree="${tags#tested-tree-}"
if git cat-file -e "${tested_sha}^{commit}" 2>/dev/null; then
  local_tree="$(git rev-parse "${tested_sha}^{tree}" 2>/dev/null)" || decide false "" "cannot read tree of $tested_sha"
  [ "$local_tree" = "$tested_tree" ] || decide false "" "PR build $build_id tag says $tested_tree but $tested_sha has tree $local_tree"
fi
[ "$tested_tree" = "$head_tree" ] \
  || decide false "" "tree differs from PR build $build_id ($tested_tree vs $head_tree): $target_branch moved after that build"


timeline="$(get "${api}/builds/${build_id}/timeline?api-version=7.1")" || decide false "" "timeline API failed"
for step in "Test" "Run E2E tests"; do
  r="$(printf '%s' "$timeline" | jq -r --arg n "$step" '[.records[] | select(.type == "Task" and .name == $n) | .result] | if length == 0 then "missing" elif all(. == "succeeded") then "succeeded" else (map(select(. != "succeeded")) | first) end' 2>/dev/null)"
  [ "$r" = "succeeded" ] || decide false "" "step '$step' in PR build $build_id is '$r'"
done

decide true "$build_id" "tree $head_tree was fully tested by PR build $build_id ($tested_sha)"
