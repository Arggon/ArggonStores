#!/usr/bin/env bash
# Behaviour tests for scripts/ci/reuse-pr-result.sh, which lets a merge push
# (master, or dev since task-ci-reuse-pr-result-on-dev-pushes) skip the ci job only
# when a green PR build already tested the identical tree
# (task-ci-master-reuse-pr-result). Run from anywhere:
#   scripts/tests/reuse-pr-result.test.sh        # optional arg: repo root
#
# Hermetic: a throwaway git repo (base, PR branch, merge, a same-tree "tested"
# merge commit and a different-tree one) under mktemp, and a fake `curl` on PATH
# that replays canned Azure DevOps JSON. No network, no real token. Each case
# asserts the verdict and exit 0 (the script must never fail the job). The fake
# curl also asserts the token arrives on stdin (`-K -`), never in argv.
# Needs bash, git and jq. Deliberately no `set -e`.
set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
script="$root/scripts/ci/reuse-pr-result.sh"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
pass=0; fail=0

repo="$tmp/repo"; mkdir -p "$repo" "$tmp/bin"
(
  cd "$repo" && git init -q -b master && git config user.email t@t && git config user.name t
  echo a >f && git add f && git commit -qm base
  git checkout -qb pr && echo b >g && git add g && git commit -qm pr
  git checkout -q master && git merge -q --no-ff pr -m "merge pr"
) >/dev/null 2>&1
G() { git -C "$repo" "$@"; }
PRHEAD="$(G rev-parse pr)"
TESTED="$(G commit-tree "$(G rev-parse 'HEAD^{tree}')" -p HEAD^1 -p "$PRHEAD" -m tested)"   # refs/pull/N/merge
OTHER="$(G commit-tree "$(G rev-parse 'HEAD^1^{tree}')" -p HEAD^1 -m other)"               # master moved
G update-ref refs/keep/tested "$TESTED"; G update-ref refs/keep/other "$OTHER"
SQUASH="$(G commit-tree "$(G rev-parse 'HEAD^{tree}')" -p HEAD^1 -m squash)"
G update-ref refs/keep/squash "$SQUASH"

TOKEN="fake-token-$$"
cat >"$tmp/bin/curl" <<'C'
#!/usr/bin/env bash
for a in "$@"; do case "$a" in *"$EXPECT_TOKEN"*) echo "TOKEN IN ARGV" >>"$CURL_LOG"; exit 99;; esac; done
cfg="$(cat)"
[ "$cfg" = "user = \":$EXPECT_TOKEN\"" ] || { echo "BAD CONFIG" >>"$CURL_LOG"; exit 98; }
url="${*: -1}"
case "$url" in
  */timeline*) [ "${TL_FAIL:-}" = 1 ] && exit 22; printf '%s' "$TIMELINE" ;;
  *"/builds?"*) [ "${API_FAIL:-}" = 1 ] && exit 22; printf '%s' "$BUILDS" ;;
  *) exit 22 ;;
esac
C
chmod +x "$tmp/bin/curl"
export PATH="$tmp/bin:$PATH" EXPECT_TOKEN="$TOKEN" CURL_LOG="$tmp/curl.log"
export SYSTEM_ACCESSTOKEN="$TOKEN" SYSTEM_COLLECTIONURI=https://dev.azure.com/o/ SYSTEM_TEAMPROJECTID=p SYSTEM_DEFINITIONID=1
: >"$CURL_LOG"

TREE="$(G rev-parse 'HEAD^{tree}')"; OTREE="$(G rev-parse 'HEAD^1^{tree}')"
b() { # id result testedSha prHeadSha targetBranch   (TAGS: JSON array, default the merged tree)
  printf '{"id":%s,"result":"%s","sourceVersion":"%s","tags":%s,"triggerInfo":{"pr.sourceSha":"%s","pr.isFork":"%s"},"parameters":"{\\"system.pullRequest.targetBranch\\":\\"%s\\"}"}' "$1" "$2" "$3" "${TAGS:-[\"tested-tree-$TREE\"]}" "$4" "${FORK:-False}" "$5"; }
list() { local IFS=,; printf '{"value":[%s]}' "$*"; }
step() { printf '{"type":"Task","name":"%s","result":"%s"}' "$1" "$2"; }
tl() { local IFS=,; printf '{"records":[%s]}' "$*"; }
OK_TL="$(tl "$(step Test succeeded)" "$(step 'Run E2E tests' succeeded)")"
OK_LIST="$(list "$(b 42 succeeded "$TESTED" "$PRHEAD" master)")"

# t NAME EXPECTED   (env overrides set by the caller)
t() {
  local out rc got
  out="$(cd "$repo" && TIMELINE="${TIMELINE:-$OK_TL}" BUILDS="${BUILDS:-$OK_LIST}" bash "$script" 2>&1)"; rc=$?
  got="$(printf '%s\n' "$out" | sed -n 's/.*task.setvariable variable=reused;isOutput=true\]//p' | tail -1)"
  if [ "$rc" -eq 0 ] && [ "$got" = "$2" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want reused=$2 rc=0, got reused=$got rc=$rc"; printf '     %s\n' "$out" | tail -2; fi
}

t "full match reuses"                         true
SYSTEM_ACCESSTOKEN= t "missing token" false
SYSTEM_DEFINITIONID= t "missing definition id" false
API_FAIL=1 t "build list API error" false
BUILDS='not json' t "malformed build list" false
BUILDS='{"value":"x"}' t "build list not an array" false
BUILDS='{"value":[]}' t "no PR build at all" false
BUILDS="$(list "$(b 42 failed "$TESTED" "$PRHEAD" master)")" t "latest PR build failed" false
BUILDS="$(list "$(b 43 failed "$TESTED" "$PRHEAD" master)" "$(b 42 succeeded "$TESTED" "$PRHEAD" master)")" t "newest failed, older green" false
BUILDS="$(list "$(b 43 succeeded "$TESTED" "$PRHEAD" master)" "$(b 42 failed "$TESTED" "$PRHEAD" master)")" t "newest green, older failed" true
BUILDS="$(list "$(b 42 partiallySucceeded "$TESTED" "$PRHEAD" master)")" t "partiallySucceeded" false
BUILDS="$(list "$(b 42 canceled "$TESTED" "$PRHEAD" master)")" t "canceled" false
BUILDS="$(list "$(b 42 succeeded "$OTHER" "$PRHEAD" master)")" t "tree differs (master moved)" false
BUILDS="$(list "$(b 42 succeeded "$TESTED" deadbeef master)")" t "different PR head" false
BUILDS="$(list "$(b 42 succeeded "$TESTED" "$PRHEAD" dev)")" t "PR targeted dev" false
# task-ci-reuse-pr-result-on-dev-pushes: a dev push reuses a green PR build into dev.
REUSE_TARGET_BRANCH=dev BUILDS="$(list "$(b 42 succeeded "$TESTED" "$PRHEAD" dev)")" t "dev push reuses a dev-targeted PR build" true
REUSE_TARGET_BRANCH=dev BUILDS="$(list "$(b 42 succeeded "$TESTED" "$PRHEAD" master)")" t "dev push ignores a master-targeted PR build" false
REUSE_TARGET_BRANCH=refs/heads/dev BUILDS="$(list "$(b 42 succeeded "$TESTED" "$PRHEAD" dev)")" t "target with refs/heads/ prefix is normalized" true
REUSE_TARGET_BRANCH=dev BUILDS="$(list "$(b 42 failed "$TESTED" "$PRHEAD" dev)")" t "dev target, latest PR build failed" false
REUSE_TARGET_BRANCH=dev TL_FAIL=1 t "dev target, timeline API error" false
# #688: the tested tree comes from the PR build's tag; nothing is fetched.
NOTLOCAL=0000000000000000000000000000000000000000
BUILDS="$(list "$(b 42 succeeded $NOTLOCAL "$PRHEAD" master)")" t "tested commit not local, tag matches" true
BUILDS="$(TAGS="[\"tested-tree-$OTREE\"]" list "$(TAGS="[\"tested-tree-$OTREE\"]" b 42 succeeded $NOTLOCAL "$PRHEAD" master)")" t "tag says another tree" false
BUILDS="$(TAGS='[]' b 42 succeeded $NOTLOCAL "$PRHEAD" master | sed 's/^/{"value":[/;s/$/]}/')" t "no tag (pre-#688 build)" false
BUILDS="$(TAGS='["unrelated"]' b 42 succeeded "$TESTED" "$PRHEAD" master | sed 's/^/{"value":[/;s/$/]}/')" t "only unrelated tags" false
BUILDS="$(TAGS="[\"tested-tree-$TREE\",\"tested-tree-$OTREE\"]" b 42 succeeded $NOTLOCAL "$PRHEAD" master | sed 's/^/{"value":[/;s/$/]}/')" t "two tree tags (ambiguous)" false
BUILDS="$(TAGS="[\"tested-tree-$OTREE\"]" b 42 succeeded "$TESTED" "$PRHEAD" master | sed 's/^/{"value":[/;s/$/]}/')" t "local tested tree contradicts tag" false
BUILDS="$(TAGS="[\"tested-tree-$TREE\"]" b 42 succeeded "$OTHER" "$PRHEAD" master | sed 's/^/{"value":[/;s/$/]}/')" t "tag matches but local commit has other tree" false
BUILDS="$(TAGS='"tested-tree-x"' b 42 succeeded $NOTLOCAL "$PRHEAD" master | sed 's/^/{"value":[/;s/$/]}/')" t "tags not an array" false
# A fake git on PATH proves the script never runs `git fetch` (no credential, #688).
mkdir -p "$tmp/gitbin"; real_git="$(command -v git)"
printf '#!/usr/bin/env bash\nfor a in "$@"; do [ "$a" = fetch ] && { echo FETCH >>"%s"; exit 1; }; done\nexec "%s" "$@"\n' "$tmp/fetch.log" "$real_git" >"$tmp/gitbin/git"; chmod +x "$tmp/gitbin/git"
BUILDS="$(list "$(b 42 succeeded $NOTLOCAL "$PRHEAD" master)")" PATH="$tmp/gitbin:$PATH" t "no git fetch even when commit missing" true
if [ -s "$tmp/fetch.log" ]; then fail=$((fail + 1)); echo "FAIL the script ran git fetch"; else pass=$((pass + 1)); echo "ok   never runs git fetch"; fi
BUILDS="{\"value\":[{\"id\":42,\"result\":\"succeeded\",\"sourceVersion\":\"$TESTED\",\"triggerInfo\":{\"pr.sourceSha\":\"$PRHEAD\",\"pr.isFork\":\"False\"},\"parameters\":\"{bad\"}]}" t "malformed parameters" false
BUILDS="{\"value\":[{\"id\":42,\"result\":\"succeeded\",\"sourceVersion\":\"$TESTED\",\"triggerInfo\":{\"pr.sourceSha\":\"$PRHEAD\",\"pr.isFork\":\"False\"}}]}" t "no parameters" false
BUILDS="$(FORK=True list "$(FORK=True b 42 succeeded "$TESTED" "$PRHEAD" master)")" t "PR build from a fork" false
BUILDS="{\"value\":[{\"id\":42,\"result\":\"succeeded\",\"sourceVersion\":\"$TESTED\",\"triggerInfo\":{\"pr.sourceSha\":\"$PRHEAD\"},\"parameters\":\"{\\\"system.pullRequest.targetBranch\\\":\\\"master\\\"}\"}]}" t "fork flag missing" false
TL_FAIL=1 t "timeline API error" false
TIMELINE="$(tl "$(step Test skipped)" "$(step 'Run E2E tests' skipped)")" t "suites short-circuited (skipped)" false
TIMELINE="$(tl "$(step Test succeeded)")" t "E2E step missing" false
TIMELINE="$(tl "$(step Test succeeded)" "$(step Test failed)" "$(step 'Run E2E tests' succeeded)")" t "duplicate Test step, one failed" false
REUSE_HEAD=refs/keep/squash t "HEAD not a merge (squash)" false
REUSE_HEAD=nope t "unresolvable HEAD" false

if [ -s "$CURL_LOG" ]; then fail=$((fail + 1)); echo "FAIL token handling: $(sort -u "$CURL_LOG" | tr '\n' ' ')"
else pass=$((pass + 1)); echo "ok   token only on curl's stdin, never in argv"; fi

echo
echo "reuse-pr-result: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
