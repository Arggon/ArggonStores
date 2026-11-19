#!/usr/bin/env bash
# Behaviour tests for the `diff` step (Changed paths) of the ci job in
# azure-pipelines.yml (QA #814): when detection fails, it must still emit
# run-everything outputs, flag DIFF_FAILED and exit 0 (so every later step and
# job runs, and the final ci step fails the job). Hermetic: bash + git + python3
# (stdlib only). The step body is extracted verbatim from the pipeline file.
#   scripts/tests/ci-diff-step.test.sh       # optional arg: repo root
set -uo pipefail
root="${1:-$(cd "$(dirname "$0")/../.." && pwd)}"
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
python3 - "$root/azure-pipelines.yml" > "$tmp/step.sh" <<'PY'
import sys
# The diff step: the `- bash: |` block that ends right before `name: diff`.
lines = open(sys.argv[1]).read().splitlines()
end = lines.index("          name: diff")
start = max(i for i in range(end) if lines[i] == "        - bash: |")
print("\n".join(l[12:] for l in lines[start + 1:end]).replace("$(Build.Reason)", "${BUILD_REASON}"))
PY
pass=0; fail=0
check() { # name, output, rc, expected-rc, grep patterns (prefix ! = must be absent)
  local name="$1" out="$2" rc="$3" erc="$4"; shift 4; local ok=1
  [ "$rc" = "$erc" ] || ok=0
  for pat in "$@"; do
    if [ "${pat#!}" != "$pat" ]; then grep -qF -- "${pat#!}" <<<"$out" && ok=0
    else grep -qF -- "$pat" <<<"$out" || ok=0; fi
  done
  if [ "$ok" = 1 ]; then pass=$((pass+1)); echo "PASS $name"; else fail=$((fail+1)); echo "FAIL $name (rc=$rc)"; echo "$out" | sed 's/^/    /'; fi
}
mkrepo() { # dir, classifier body
  mkdir -p "$1/scripts/ci"; git -C "$1" init -q -b dev
  git -C "$1" -c user.name=t -c user.email=t@t commit -q --allow-empty -m base
  printf '#!/usr/bin/env bash\n%s\n' "$2" > "$1/scripts/ci/classify-changes.sh"; chmod +x "$1/scripts/ci/classify-changes.sh"
}
run() { (cd "$1" && BUILD_REASON="$2" PR_SOURCE_SHA="" bash "$tmp/step.sh" 2>&1); }
D='##vso[task.setvariable variable=DIFF_FAILED]true'
T='##vso[task.setvariable variable=tests;isOutput=true]true'
W='##vso[task.setvariable variable=web;isOutput=true]true'
G='##vso[task.setvariable variable=gate;isOutput=true]true'
F='##vso[task.setvariable variable=format;isOutput=true]true'

# 1. No HEAD^1 (single-commit clone): git diff fails.
r="$tmp/r1"; mkrepo "$r" 'echo "web=false"; echo "gate=false"; echo "tests=false"'
out="$(run "$r" IndividualCI)"; rc=$?
check "missing HEAD^1 runs everything and flags DIFF_FAILED" "$out" "$rc" 0 "$W" "$G" "$T" "$F" "$D" "Path detection failed"

# 2. Classifier exits non-zero.
r="$tmp/r2"; mkrepo "$r" 'exit 7'
git -C "$r" -c user.name=t -c user.email=t@t commit -q --allow-empty -m second
out="$(run "$r" IndividualCI)"; rc=$?
check "failing classifier runs everything and flags DIFF_FAILED" "$out" "$rc" 0 "$W" "$G" "$T" "$F" "$D" "rc=7"

# 3. Healthy detection: final values override the defaults, no DIFF_FAILED.
r="$tmp/r3"; mkrepo "$r" 'cat >/dev/null; echo "web=false"; echo "gate=false"; echo "tests=false"'
git -C "$r" -c user.name=t -c user.email=t@t commit -q --allow-empty -m second
out="$(run "$r" IndividualCI)"; rc=$?
check "healthy detection sets its verdict last, no DIFF_FAILED" "$out" "$rc" 0 \
  '##vso[task.setvariable variable=tests;isOutput=true]false' "$F" "!$D"
[ "$(grep -F 'variable=format;isOutput=true' <<<"$out" | tail -1)" = '##vso[task.setvariable variable=format;isOutput=true]true' ] && { pass=$((pass+1)); echo "PASS format fails closed to true"; } || { fail=$((fail+1)); echo "FAIL format fail-closed"; }
last_tests="$(grep -F 'variable=tests;isOutput=true' <<<"$out" | tail -1)"
[ "$last_tests" = '##vso[task.setvariable variable=tests;isOutput=true]false' ] && { pass=$((pass+1)); echo "PASS verdict overrides defaults"; } || { fail=$((fail+1)); echo "FAIL verdict overrides defaults: $last_tests"; }

# 4. The pipeline fails ci when DIFF_FAILED is set, and nothing downstream needs 'true'.
y="$root/azure-pipelines.yml"
diff_props="$(awk '{sub(/\r$/,"")} /^          name: diff$/{f=1;next} f&&/^        - /{exit} f' "$y")"
grep -q "eq(variables\['DIFF_FAILED'\], 'true')" "$y" && ! grep -q continueOnError <<<"$diff_props" \
  && grep -q "eq(variables\['diff.format'\], 'true')" "$y" \
  && ! grep -q "eq(dependencies.ci.outputs\['diff\.[a-z]*'\], 'true')" "$y" \
  && { pass=$((pass+1)); echo "PASS pipeline wiring (fail step, no continueOnError, downstream ne 'false')"; } \
  || { fail=$((fail+1)); echo "FAIL pipeline wiring"; }

echo "ci-diff-step: $pass passed, $fail failed"
[ "$fail" = 0 ]
