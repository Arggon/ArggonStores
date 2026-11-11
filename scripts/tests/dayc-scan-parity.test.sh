#!/usr/bin/env bash
# T-B-SCAN-PARITY: scripts/deploy/lib/dayc-scan.sh must carry the runbook fence's
# dayc_scan() byte for byte (docs/runbooks/migrate-before-deploy.md, Day C 07:50
# fence), and nothing else besides leading comments. CR is stripped from the
# runbook first because `* text=auto eol=crlf` checks Markdown out as CRLF on
# some agents; the committed blob is LF.
#   scripts/tests/dayc-scan-parity.test.sh [repo-root]
set -uo pipefail
# ADO runs any "##vso[" or "##[" it sees on a step's stdout/stderr as a logging command (build
# 1533 executed a raw ##vso[task.complete] from a test name). So this suite runs itself as a
# child with all output captured, prints that output neutralized (##vso -> #\#vso, ##[ -> #\#[,
# any case), and fails (meta-test) if the raw output had any ##vso[ or ##[ at all. Tests still
# feed the real "##vso[" strings to the code under test; only what the harness prints changes.
if [ -z "${ADO_SAFE_HARNESS_CHILD:-}" ]; then
  _ado_f=(); [[ $- == *e* ]] && _ado_f+=(-e); [ -o pipefail ] && _ado_f+=(-o pipefail)
  _ado_cap="$(mktemp)"
  ADO_SAFE_HARNESS_CHILD=1 bash "${_ado_f[@]}" "${BASH_SOURCE[0]}" "$@" > "$_ado_cap" 2>&1 && _ado_rc=0 || _ado_rc=$?
  sed -e 's/##vso/#\\#vso/Ig' -e 's/##\[/#\\#[/g' "$_ado_cap"
  if grep -qiE '##vso\[|##\[' "$_ado_cap"; then
    echo "FAIL meta: this suite printed a raw ADO logging command prefix (shown neutralized above)"; _ado_rc=1
  else
    echo "ok   meta: no raw ##vso[ or ##[ in this suite's output" | sed -e 's/##vso/#\\#vso/g' -e 's/##\[/#\\#[/g'
  fi
  rm -f "$_ado_cap"; exit "$_ado_rc"
fi
ROOT="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
RB="$ROOT/docs/runbooks/migrate-before-deploy.md"
LIB="$ROOT/scripts/deploy/lib/dayc-scan.sh"
T="$(mktemp -d)"; trap 'rm -rf "$T"' EXIT
fail=0; pass=0
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; }
extract() { # $1 = file; prints the dayc_scan() { ... } block (LF), or nothing
  tr -d '\r' < "$1" | awk '/^dayc_scan\(\) \{$/ {f=1} f {print} f && /^}$/ {exit}'
}
n_rb="$(tr -d '\r' < "$RB" | grep -c '^dayc_scan() {$' || true)"
n_lib="$(grep -c '^dayc_scan() {$' "$LIB" || true)"
[ "$n_rb" = 1 ] && ok "runbook has exactly one dayc_scan()" || ko "runbook dayc_scan() count $n_rb, want 1"
[ "$n_lib" = 1 ] && ok "lib has exactly one dayc_scan()" || ko "lib dayc_scan() count $n_lib, want 1"
extract "$RB" > "$T/rb"; extract "$LIB" > "$T/lib"
[ -s "$T/rb" ] && [ "$(wc -l < "$T/rb")" -gt 100 ] && ok "runbook block extracted ($(wc -l < "$T/rb") lines)" || ko "runbook block not extracted"
if cmp -s "$T/rb" "$T/lib"; then ok "lib dayc_scan() is byte-equal to the runbook fence"; else ko "lib dayc_scan() differs from the runbook fence"; diff "$T/rb" "$T/lib" | head -20; fi
# Nothing but comments before the function, and nothing after it.
fl="$(grep -n '^dayc_scan() {$' "$LIB" | cut -d: -f1)"
if [ -n "$fl" ] && head -n $((fl-1)) "$LIB" | grep -qv '^#'; then ko "lib has non-comment lines before dayc_scan()"; else ok "lib prelude is comments only"; fi
if [ "$(wc -l < "$LIB")" -eq $((fl - 1 + $(wc -l < "$T/lib"))) ]; then ok "lib has nothing after dayc_scan()"; else ko "lib has lines after dayc_scan()"; fi
grep -q $'\r' "$LIB" && ko "lib has CR bytes" || ok "lib is LF only"
echo "dayc-scan parity: $pass passed, $fail failed"
[ "$fail" = 0 ]
