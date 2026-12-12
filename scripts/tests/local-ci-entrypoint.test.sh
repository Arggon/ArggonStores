#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
runner="$root/scripts/ci/run-local-ci.sh"
battery="$root/scripts/ci/run-merge-harnesses.sh"
classifier="$root/scripts/ci/classify-changes.sh"

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

pass=0; fail=0
check() {
  if [ "$2" = "$3" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want '$2', got '$3'"; fi
}

summary() {
  python3 - "$1" <<'PY'
import json
import sys

with open(sys.argv[1], encoding="utf-8") as handle:
    manifest = json.load(handle)
print("result=%s" % manifest["result"])
print("head=%s" % manifest["head"])
print("tree=%s" % manifest["tree"])
print("e2e=%s" % manifest["e2e"])
print("steps=%s" % ",".join("%s:%s" % (s["name"], s["status"]) for s in manifest["steps"]))
print("tools=%s" % ",".join(sorted(manifest["toolVersions"])))
print("load=%s" % ("number" if isinstance(manifest["hostLoad1"], (int, float)) else "other"))
print("created=%s" % ("set" if manifest["createdAt"] else "empty"))
PY
}

read_summary() {
  local name="$1" file="$2"
  declare -gA "summary_$name=()"
  local key value
  while IFS='=' read -r key value; do
    printf -v "summary_${name}[$key]" '%s' "$value"
  done < <(summary "$file")
}

repo="$tmp/repo"
mkdir -p "$repo"
git -C "$repo" init -q
git -C "$repo" config user.email maker@invalid
git -C "$repo" config user.name maker
printf 'one\n' > "$repo/tracked.txt"
git -C "$repo" add tracked.txt
git -C "$repo" commit -qm first
head1="$(git -C "$repo" rev-parse HEAD)"
tree1="$(git -C "$repo" rev-parse 'HEAD^{tree}')"
printf 'two\n' > "$repo/tracked.txt"
git -C "$repo" commit -qam second
head2="$(git -C "$repo" rev-parse HEAD)"
tree2="$(git -C "$repo" rev-parse 'HEAD^{tree}')"
git -C "$repo" reset -q --hard "$head1"

canonical="$(bash "$runner" --list-steps | tr '\n' ' ')"
expected="credentials seam-drift arggon-validate build api-tests web-tests coverage format merge-harnesses tailwind "
check "canonical step battery" "$expected" "$canonical"
expected_e2e="$expected""e2e "
check "E2E appended only by flag" "$expected_e2e" "$(bash "$runner" --list-steps --include-e2e | tr '\n' ' ')"
step_count="$(bash "$runner" --list-steps | wc -l)"

: > "$tmp/green.steps"
while IFS= read -r name; do printf '%s\ttrue\n' "$name" >> "$tmp/green.steps"; done < <(bash "$runner" --list-steps)
: > "$tmp/green-e2e.steps"
while IFS= read -r name; do printf '%s\ttrue\n' "$name" >> "$tmp/green-e2e.steps"; done < <(bash "$runner" --list-steps --include-e2e)
awk -F '\t' -v n=api-tests 'BEGIN { OFS="\t" } $1==n { $2="false" } { print }' "$tmp/green.steps" > "$tmp/red.steps"

run_case() {
  local name="$1" steps="$2" head="$3" out="$4" flag="${5-}"
  if [ -n "$flag" ]; then
    LOCAL_CI_REPO="$repo" LOCAL_CI_PR_HEAD="$head" LOCAL_CI_STEPS_FILE="$steps" \
      bash "$runner" --pr 42 --out "$out" "$flag" > "$tmp/$name.log" 2>&1
  else
    LOCAL_CI_REPO="$repo" LOCAL_CI_PR_HEAD="$head" LOCAL_CI_STEPS_FILE="$steps" \
      bash "$runner" --pr 42 --out "$out" > "$tmp/$name.log" 2>&1
  fi
}

run_case green "$tmp/green.steps" "$head1" "$tmp/out-green"
green_rc=$?
green_manifest="$tmp/out-green/$head1/manifest.json"
check "green exits zero" 0 "$green_rc"
check "green manifest written" 1 "$([ -f "$green_manifest" ] && echo 1 || echo 0)"
read_summary green "$green_manifest"
check "green result" pass "${summary_green[result]}"
check "green head" "$head1" "${summary_green[head]}"
check "green tree" "$tree1" "${summary_green[tree]}"
check "green e2e skipped" skipped "${summary_green[e2e]}"
check "green steps all pass" "$step_count" "$(printf '%s\n' "${summary_green[steps]}" | tr ',' '\n' | grep -c ':pass$')"
check "green tool versions" aspire,dotnet,node "${summary_green[tools]}"
check "green host load is numeric" number "${summary_green[load]}"
check "green timestamp present" set "${summary_green[created]}"
check "green manifest written atomically" 0 "$(find "$tmp/out-green" -name '.manifest.*' | wc -l)"
LOCAL_CI_REPO="$repo" LOCAL_CI_PR_HEAD="$head1" bash "$runner" --verify-manifest "$green_manifest" > "$tmp/verify-green.log" 2>&1
check "verify accepts green manifest" 0 "$?"

run_case e2e "$tmp/green-e2e.steps" "$head1" "$tmp/out-e2e" --include-e2e
check "e2e opt-in exits zero" 0 "$?"
e2e_manifest="$tmp/out-e2e/$head1/manifest.json"
read_summary e2e "$e2e_manifest"
check "e2e result" pass "${summary_e2e[result]}"
check "e2e recorded as pass" pass "${summary_e2e[e2e]}"
check "e2e step present" 1 "$(printf '%s\n' "${summary_e2e[steps]}" | tr ',' '\n' | grep -c '^e2e:pass$')"

run_case red "$tmp/red.steps" "$head1" "$tmp/out-red"
red_rc=$?
red_manifest="$tmp/out-red/$head1/manifest.json"
check "failing step exits non-zero" 1 "$([ "$red_rc" -ne 0 ] && echo 1 || echo 0)"
check "red manifest written" 1 "$([ -f "$red_manifest" ] && echo 1 || echo 0)"
read_summary red "$red_manifest"
check "red result" fail "${summary_red[result]}"
check "red step marked fail" 1 "$(printf '%s\n' "${summary_red[steps]}" | tr ',' '\n' | grep -c '^api-tests:fail$')"
check "later step marked skip" 1 "$(printf '%s\n' "${summary_red[steps]}" | tr ',' '\n' | grep -c '^web-tests:skip$')"
check "red failure logged" 1 "$(grep -c 'api-tests failed' "$tmp/red.log")"

run_case stale "$tmp/green.steps" "$head2" "$tmp/out-stale"
stale_rc=$?
stale_manifest="$tmp/out-stale/$head2/manifest.json"
check "stale head exits non-zero" 1 "$([ "$stale_rc" -ne 0 ] && echo 1 || echo 0)"
check "stale manifest keyed to requested head" 1 "$([ -f "$stale_manifest" ] && echo 1 || echo 0)"
read_summary stale "$stale_manifest"
check "stale result" fail "${summary_stale[result]}"
check "stale head recorded" "$head2" "${summary_stale[head]}"
check "stale tree recorded" "$tree2" "${summary_stale[tree]}"
check "stale reason logged" 1 "$(grep -c 'does not match PR head' "$tmp/stale.log")"
LOCAL_CI_REPO="$repo" LOCAL_CI_PR_HEAD="$head2" bash "$runner" --verify-manifest "$green_manifest" > "$tmp/verify-stale.log" 2>&1
check "verify rejects another head's manifest" 1 "$([ $? -ne 0 ] && echo 1 || echo 0)"

malformed="$tmp/out-malformed/$head1/manifest.json"
mkdir -p "$(dirname "$malformed")"
printf '{not json\n' > "$malformed"
LOCAL_CI_REPO="$repo" LOCAL_CI_PR_HEAD="$head1" bash "$runner" --verify-manifest "$malformed" > "$tmp/verify-malformed.log" 2>&1
check "malformed manifest rejected" 1 "$([ $? -ne 0 ] && echo 1 || echo 0)"
check "malformed reason logged" 1 "$(grep -c 'not readable JSON' "$tmp/verify-malformed.log")"

real="$tmp/real"
stubs="$tmp/stubs"
calls="$tmp/calls.log"
export LOCAL_CI_TEST_CALLS="$calls"
: > "$calls"
mkdir -p "$stubs" "$real/scripts/ci" "$real/src/blazor/ArggonStores.Web/wwwroot/css" \
  "$real/tests/ArggonStores.E2E.Tests/bin/Debug/net10.0/.playwright/package"
git -C "$real" init -q
git -C "$real" config user.email maker@invalid
git -C "$real" config user.name maker
cp "$runner" "$real/scripts/ci/run-local-ci.sh"
printf '* text=auto eol=crlf\n*.sh text eol=lf\n.gitattributes text eol=lf\n' > "$real/.gitattributes"
printf 'a\r\nb\r\n' > "$real/src/blazor/ArggonStores.Web/wwwroot/css/app.css"
cat > "$stubs/dotnet" <<'STUB'
#!/usr/bin/env bash
echo "dotnet $*" >> "$LOCAL_CI_TEST_CALLS"
dir=""
while [ "$#" -gt 1 ]; do
  [ "$1" = --results-directory ] && { dir="$2"; break; }
  shift
done
if [ -n "$dir" ]; then
  mkdir -p "$dir/stub"
  printf '%s\n' '<coverage><packages><package><classes>' \
    '<class name="ArggonStores.Domain.Stub"><lines><line number="1" hits="1" /></lines></class>' \
    '<class name="ArggonStores.Application.Stub"><lines><line number="1" hits="1" /></lines></class>' \
    '</classes></package></packages></coverage>' > "$dir/stub/coverage.cobertura.xml"
fi
STUB
printf '#!/usr/bin/env bash\nif [ "$1" = --version ]; then echo v0; exit 0; fi\necho "node $*" >> "$LOCAL_CI_TEST_CALLS"\n' > "$stubs/node"
printf '#!/usr/bin/env bash\necho "npm $*" >> "$LOCAL_CI_TEST_CALLS"\n[ "$1 $2" = "run build:css" ] && printf "a\\nb\\n" > wwwroot/css/app.css\n' > "$stubs/npm"
for tool in arggon docker; do
  printf '#!/usr/bin/env bash\necho "%s $*" >> "$LOCAL_CI_TEST_CALLS"\n' "$tool" > "$stubs/$tool"
done
chmod +x "$stubs/"*
printf '#!/usr/bin/env bash\n[ "$1" = --verify-libs ] && exit 0\necho ready=false\n' > "$real/scripts/ci/playwright-chromium-ready.sh"
printf '#!/usr/bin/env bash\ntouch "$LOCAL_CI_TEST_CALLS.battery"\n' > "$real/scripts/ci/run-merge-harnesses.sh"
: > "$real/tests/ArggonStores.E2E.Tests/bin/Debug/net10.0/.playwright/package/cli.js"
chmod +x "$real/scripts/ci/"*.sh
git -C "$real" add -A
git -C "$real" commit -qm tooling
head_real="$(git -C "$real" rev-parse HEAD)"
bundle="$real/src/blazor/ArggonStores.Web/wwwroot/css/app.css"
check "the checked out bundle has CRLF line endings" 1 "$(od -An -c "$bundle" | grep -c '\\r')"
unset ARGGON_MSBUILD_MAXCPU
PATH="$stubs:$PATH" LOCAL_CI_REPO="$real" LOCAL_CI_PR_HEAD="$head_real" \
  bash "$real/scripts/ci/run-local-ci.sh" --pr 42 --out "$tmp/out-real" > "$tmp/real.log" 2>&1
check "real path exits zero without a steps file" 0 "$?"
real_manifest="$tmp/out-real/$head_real/manifest.json"
check "real path manifest written" 1 "$([ -f "$real_manifest" ] && echo 1 || echo 0)"
real_steps="$(summary "$real_manifest" 2>/dev/null | sed -n 's/^steps=//p')"
check "real path passes every step" "$step_count" "$(printf '%s\n' "$real_steps" | tr ',' '\n' | grep -c ':pass$')"
check "real path runs both test projects" 2 "$(grep -c '^dotnet test ' "$calls")"
while IFS= read -r call; do
  check "real path ran '$call'" 1 "$(grep -cxF "$call" "$calls")"
done <<'CALLS'
dotnet build ArggonStores.slnx
arggon validate --json
dotnet format ArggonStores.slnx --verify-no-changes --no-restore
npm ci
npm run build:css
CALLS
check "real path runs the merge harness battery" 1 "$([ -f "$calls.battery" ] && echo 1 || echo 0)"
check "real path leaves the tree clean" "" "$(git -C "$real" status --porcelain)"
check "real path puts the checked out bundle back" 1 "$(od -An -c "$bundle" | grep -c '\\r')"

: > "$calls"
PATH="$stubs:$PATH" LOCAL_CI_REPO="$real" LOCAL_CI_PR_HEAD="$head_real" PLAYWRIGHT_BROWSERS_PATH="$tmp/browsers" \
  bash "$real/scripts/ci/run-local-ci.sh" --pr 42 --out "$tmp/out-real-e2e" --include-e2e > "$tmp/real-e2e.log" 2>&1
check "real path with E2E exits zero" 0 "$?"
real_e2e_manifest="$tmp/out-real-e2e/$head_real/manifest.json"
check "real path records E2E as passed" pass "$(summary "$real_e2e_manifest" 2>/dev/null | sed -n 's/^e2e=//p')"
check "E2E installs chromium through the Playwright driver" 1 \
  "$(grep -cxF 'node tests/ArggonStores.E2E.Tests/bin/Debug/net10.0/.playwright/package/cli.js install chromium' "$calls")"
check "E2E pulls the database image" 1 "$(grep -cxF 'docker pull postgres:18.3' "$calls")"

check "battery registers entrypoint test" 1 "$(grep -Fc 'scripts/tests/local-ci-entrypoint.test.sh' "$battery")"
verdict="$(printf '%s\n' scripts/ci/run-local-ci.sh scripts/tests/local-ci-entrypoint.test.sh | bash "$classifier" PullRequest "$head1" '')"
check "classifier triggers gate for entrypoint" true "$(sed -n 's/^gate=//p' <<<"$verdict")"
check "CONTRIBUTING documents entrypoint" 1 "$(grep -Fc 'The canonical entrypoint for a full local run' "$root/CONTRIBUTING.md")"

echo
echo "local-ci-entrypoint: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
