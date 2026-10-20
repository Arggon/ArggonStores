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

# expect NAME REASON EXPECTED(web,gate,tests) < paths
expect() {
  local name="$1" reason="$2" want="$3" got
  got="$(bash "$classify" "$reason" | tr '\n' ' ' | sed 's/ $//')"
  if [ "$got" = "$want" ]; then pass=$((pass + 1)); echo "ok   $name"
  else fail=$((fail + 1)); echo "FAIL $name: want '$want', got '$got'"; fi
}

board() { local i; for ((i = 0; i < $1; i++)); do echo "ArggonManager/epic-$i/story-$i/task-some-long-name-$i.md"; done; }
code() { local i; for ((i = 0; i < $1; i++)); do echo "src/api/ArggonStores.Api/Features/Area$i/SomeHandlerWithALongName$i.cs"; done; }

R=PullRequest
expect "empty diff runs tests"                    $R "web=false gate=false tests=true" </dev/null
expect "board-only PR skips tests"                $R "web=false gate=false tests=false" < <(board 3)
expect "docs/**/*.md-only PR skips tests"         $R "web=false gate=false tests=false" < <(printf '%s\n' docs/a.md docs/sub/b.md)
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

echo
echo "classify-changes: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
