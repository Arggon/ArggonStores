#!/usr/bin/env bash
# Behaviour tests for scripts/ci/classify-changes.sh, the path classifier of the
# `changes` job (task-ci-skip-tests-on-tracker-only-prs). Hermetic: bash + grep,
# no git or network. Run from anywhere:
#   scripts/tests/classify-changes.test.sh       # optional arg: repo root
#
# The regression it pins: with `printf | grep -q` under pipefail, a large code
# diff got tests=false (SIGPIPE), so ci/e2e went green without building.
# Deliberately no `set -e`: a battery that aborts halfway hides how far it got.
set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
classify="$root/scripts/ci/classify-changes.sh"
pass=0; fail=0

# expect NAME REASON EXPECTED(web,gate,tests) [PR_SHA HEAD_PARENTS] < paths
# Defaults model a real PR build: HEAD = refs/pull/N/merge, HEAD^2 = the PR head.
BASE=1111111111111111111111111111111111111111
PRH=2222222222222222222222222222222222222222
OTHER=3333333333333333333333333333333333333333
expect() {
  local name="$1" reason="$2" want="$3" sha="${4-$PRH}" parents="${5-$BASE $PRH}" got
  # `expect` pins web/gate/tests; the format line is asserted by expect_format below.
  got="$(bash "$classify" "$reason" "$sha" "$parents" | sed '/^format=/d' | tr '\n' ' ' | sed 's/ $//')"
  if [ "$got" = "$want" ]; then pass=$((pass + 1)); echo "ok   $name"
  else fail=$((fail + 1)); echo "FAIL $name: want '$want', got '$got'"; fi
}
# expect_format NAME REASON EXPECTED [PR_SHA HEAD_PARENTS] < paths
expect_format() {
  local name="$1" reason="$2" want="$3" sha="${4-$PRH}" parents="${5-$BASE $PRH}" got
  got="$(bash "$classify" "$reason" "$sha" "$parents" | sed -n 's/^format=//p')"
  if [ "$got" = "$want" ]; then pass=$((pass + 1)); echo "ok   $name"
  else fail=$((fail + 1)); echo "FAIL $name: want format=$want, got format=$got"; fi
}

board() { local i; for ((i = 0; i < $1; i++)); do echo "ArggonManager/epic-$i/story-$i/task-some-long-name-$i.md"; done; }
code() { local i; for ((i = 0; i < $1; i++)); do echo "src/api/ArggonStores.Api/Features/Area$i/SomeHandlerWithALongName$i.cs"; done; }

R=PullRequest
expect "empty diff runs tests"                    $R "web=false gate=false tests=true" </dev/null
expect "board-only PR skips tests"                $R "web=false gate=false tests=false" < <(board 3)
expect "docs/**/*.md-only PR skips tests"         $R "web=false gate=false tests=false" < <(printf '%s\n' docs/a.md docs/sub/b.md)
expect "root *.md-only PR skips tests"            $R "web=false gate=false tests=false" < <(printf '%s\n' CHANGELOG.md CONTRIBUTING.md)
expect "root AGENTS.md runs tests"                $R "web=false gate=false tests=true" < <(echo AGENTS.md)
expect "root CLAUDE.md runs tests"                $R "web=false gate=false tests=true" < <(echo CLAUDE.md)
expect "CHANGELOG.md + README.md runs tests"      $R "web=false gate=false tests=true" < <(printf '%s\n' CHANGELOG.md README.md)
expect "issue-template-only PR skips tests"       $R "web=false gate=false tests=false" < <(echo .github/ISSUE_TEMPLATE/bug-report.yml)
expect "nested non-docs *.md runs tests"          $R "web=false gate=false tests=true" < <(echo src/api/README.md)
expect "root *.md + workflow runs tests"          $R "web=false gate=false tests=true" < <(printf '%s\n' README.md .github/workflows/arggon.yml)
expect "5000 board paths skip tests"              $R "web=false gate=false tests=false" < <(board 5000)
expect "5000 paths, one code file first"          $R "web=false gate=false tests=true" < <({ code 1; board 4999; })
expect "5000 paths, one code file last"           $R "web=false gate=false tests=true" < <({ board 4999; code 1; })
expect "5000 code paths (SIGPIPE regression)"     $R "web=false gate=false tests=true" < <(code 5000)
expect "5000 paths, web file first (SIGPIPE)"     $R "web=true gate=false tests=true" < <({ echo src/blazor/ArggonStores.Web/Pages/Home.razor; code 4999; })
expect "5000 paths, gate file first (SIGPIPE)"    $R "web=false gate=true tests=true" < <({ echo scripts/merge-pr.sh; code 4999; })
expect "root README.md runs tests"                $R "web=false gate=false tests=true" < <(echo README.md)
expect "non-.md file under docs/ runs tests"      $R "web=false gate=false tests=true" < <(echo docs/diagram.png)
expect "pipeline file runs everything"            $R "web=true gate=true tests=true" < <(echo azure-pipelines.yml)
expect "rename out of src/ (both sides) runs"     $R "web=false gate=false tests=true" < <(printf '%s\n' ArggonManager/moved.cs src/api/moved.cs)
expect "scripts/ci change runs harness"           $R "web=false gate=true tests=true" < <(echo scripts/ci/classify-changes.sh)
expect "manual build of a board-only change"      Manual "web=false gate=false tests=true" < <(board 3)
expect "master push of a board-only change"       IndividualCI "web=false gate=false tests=true" < <(board 3)

# Merge-commit guard (#688): tracker-only paths skip tests only on the PR's merge commit.
expect "guard: HEAD is the PR head (1 parent)"    $R "web=false gate=false tests=true" "$PRH" "$BASE" < <(board 3)
expect "guard: HEAD^2 is not the PR head"         $R "web=false gate=false tests=true" "$PRH" "$BASE $OTHER" < <(board 3)
expect "guard: PR head is HEAD^1, not HEAD^2"     $R "web=false gate=false tests=true" "$PRH" "$PRH $BASE" < <(board 3)
expect "guard: octopus merge (3 parents)"         $R "web=false gate=false tests=true" "$PRH" "$BASE $PRH $OTHER" < <(board 3)
expect "guard: empty PR source sha"               $R "web=false gate=false tests=true" "" "$BASE $PRH" < <(board 3)
expect "guard: unexpanded ADO macro as sha"       $R "web=false gate=false tests=true" '$(System.PullRequest.SourceCommitId)' "$BASE $PRH" < <(board 3)
expect "guard: no parents given"                  $R "web=false gate=false tests=true" "$PRH" "" < <(board 3)
expect "guard: old 1-arg call fails closed"       $R "web=false gate=false tests=true" "" "" < <(board 3)
expect "guard: web/gate unaffected"               $R "web=true gate=true tests=true" "$PRH" "$BASE" < <(echo azure-pipelines.yml)

# Format gate (task-ci-trim-fixed-ci-overhead): only C#/build-config paths can drift.
expect_format "format: code change needs the gate"      $R true  < <(code 1)
expect_format "format: scripts-only PR skips the gate"  $R false < <(echo scripts/ci/classify-changes.sh)
expect_format "format: docs-only PR skips the gate"     $R false < <(echo docs/readme.md)
expect_format "format: board-only PR skips the gate"    $R false < <(board 3)
expect_format "format: razor-only change skips the gate" $R false < <(echo src/blazor/ArggonStores.Web/Pages/Home.razor)
expect_format "format: empty diff needs the gate"       $R true  < /dev/null
expect_format "format: non-PR build needs the gate"     IndividualCI true < <(echo scripts/ci/classify-changes.sh)
expect_format "format: .editorconfig needs the gate"    $R true  < <(echo .editorconfig)
expect_format "format: global.json needs the gate"      $R true  < <(echo global.json)
expect_format "format: Directory.Packages.props"        $R true  < <(echo Directory.Packages.props)
expect_format "format: guard failure needs the gate"    $R true "$PRH" "$BASE" < <(echo scripts/ci/classify-changes.sh)

echo
echo "classify-changes: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
