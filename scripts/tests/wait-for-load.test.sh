#!/usr/bin/env bash
# Behaviour tests for scripts/ci/wait-for-load.sh, the self-hosted load guard (#806).
# Hermetic: bash + awk, no real sleeping (LOAD_GUARD_SLEEP is a stub that advances a
# fake loadavg sequence). Run from anywhere: scripts/tests/wait-for-load.test.sh [repo root]
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
guard="$root/scripts/ci/wait-for-load.sh"
pass=0; fail=0
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT

# Stub sleep: each call pops the next load1 value from $tmp/seq into $tmp/loadavg.
cat > "$tmp/fake-sleep" <<'S'
#!/usr/bin/env bash
d="$(dirname "$0")"; echo "$1" >> "$d/sleeps"
next="$(head -n1 "$d/seq")"; tail -n +2 "$d/seq" > "$d/seq.n"; mv "$d/seq.n" "$d/seq"
[ -n "$next" ] && echo "$next 1.0 1.0 1/100 1" > "$d/loadavg"
exit 0
S
chmod +x "$tmp/fake-sleep"

# run FIRST "NEXT..." [extra env...] -> sets out, rc, sleeps
run() {
  local first="$1" rest="$2"; shift 2
  echo "$first 1.0 1.0 1/100 1" > "$tmp/loadavg"; printf '%s\n' $rest > "$tmp/seq"; : > "$tmp/sleeps"
  out="$(env LOAD_GUARD_LOADAVG_FILE="$tmp/loadavg" LOAD_GUARD_CPUS=8 LOAD_GUARD_SLEEP="$tmp/fake-sleep" \
    LOAD_GUARD_INTERVAL_SEC=15 LOAD_GUARD_TIMEOUT_SEC=600 "$@" bash "$guard" 2>&1)"; rc=$?
  sleeps="$(wc -l < "$tmp/sleeps" | tr -d ' ')"
}
check() { if eval "$2"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL $1"; printf '%s\n' "$out" | sed 's/^/     /'; fi; }

run 4.0 ""
check "low load starts immediately" '[ $rc = 0 ] && [ $sleeps = 0 ] && grep -q "per_cpu=0.50 .*-> ok" <<<"$out"'

run 23.9 ""
check "just under threshold (2.99/cpu) is ok" '[ $rc = 0 ] && [ $sleeps = 0 ]'

run 24.0 "10"
check "exactly at threshold waits" '[ $rc = 0 ] && [ $sleeps = 1 ]'

run 400 "300 200 12"
check "waits until load drops, logs each sample" '[ $rc = 0 ] && [ $sleeps = 3 ] && [ "$(grep -c "load guard: load1=" <<<"$out")" = 4 ] && grep -q "load1=12 .*waited=45s -> ok" <<<"$out"'

run 580 "$(yes 580 | head -n 100 | tr '\n' ' ')"
check "bounded: gives up after timeout, exit 0, warns" '[ $rc = 0 ] && [ $sleeps = 40 ] && grep -q "##vso\[task.logissue type=warning\]load guard" <<<"$out"'

run 580 "$(yes 580 | head -n 100 | tr '\n' ' ')" LOAD_GUARD_TIMEOUT_SEC=30
check "custom timeout honoured" '[ $rc = 0 ] && [ $sleeps = 2 ]'

run 40 "" LOAD_GUARD_MAX_PER_CPU=6
check "custom threshold honoured" '[ $rc = 0 ] && [ $sleeps = 0 ]'

run 40 "" LOAD_GUARD_CPUS=abc LOAD_GUARD_MAX_PER_CPU=50
check "bad CPU count falls back to 1" '[ $rc = 0 ] && grep -q "cpus=1 " <<<"$out"'

: > "$tmp/sleeps"
out="$(LOAD_GUARD_LOADAVG_FILE="$tmp/missing" LOAD_GUARD_SLEEP="$tmp/fake-sleep" bash "$guard" 2>&1)"; rc=$?
check "unreadable loadavg never blocks or fails" '[ $rc = 0 ] && [ ! -s "$tmp/sleeps" ] && grep -q "cannot read load" <<<"$out"'

echo "garbage" > "$tmp/loadavg"
out="$(LOAD_GUARD_LOADAVG_FILE="$tmp/loadavg" LOAD_GUARD_SLEEP="$tmp/fake-sleep" bash "$guard" 2>&1)"; rc=$?
check "non-numeric loadavg never blocks or fails" '[ $rc = 0 ] && grep -q "cannot read load" <<<"$out"'

out="$(LOAD_GUARD_TIMEOUT_SEC=0 LOAD_GUARD_MAX_PER_CPU=1000000 bash "$guard" 2>&1)"; rc=$?
check "real /proc/loadavg smoke" '[ $rc = 0 ] && grep -q "load guard: load1=" <<<"$out"'

run 400 "" LOAD_GUARD_MAX_PER_CPU=abc
check "non-numeric threshold warns and falls back to 3.0" '[ $rc = 0 ] && grep -q "warning\]load guard: invalid LOAD_GUARD_MAX_PER_CPU=.abc.; using 3.0" <<<"$out" && grep -q "threshold=3.0 " <<<"$out"'

run 4 "" LOAD_GUARD_MAX_PER_CPU=0
check "zero threshold warns and falls back to 3.0" '[ $rc = 0 ] && [ $sleeps = 0 ] && grep -q "invalid LOAD_GUARD_MAX_PER_CPU=.0." <<<"$out" && grep -q "threshold=3.0 .*-> ok" <<<"$out"'

run 4 "" LOAD_GUARD_MAX_PER_CPU=-1
check "negative threshold warns and falls back to 3.0" '[ $rc = 0 ] && grep -q "invalid LOAD_GUARD_MAX_PER_CPU=.-1." <<<"$out" && grep -q "threshold=3.0 " <<<"$out"'

run 580 "$(yes 580 | head -n 100 | tr '\n' ' ')" LOAD_GUARD_TIMEOUT_SEC=40
check "no overshoot: last sleep is the remainder, elapsed logged exactly" '[ $rc = 0 ] && [ "$(tr "\n" " " < "$tmp/sleeps")" = "15 15 10 " ] && grep -q "waited=40s -> high" <<<"$out" && grep -q "after 40s" <<<"$out" && ! grep -q "waited=45s" <<<"$out"'

echo "wait-for-load: $pass passed, $fail failed"
[ "$fail" = 0 ]
