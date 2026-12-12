#!/usr/bin/env bash


set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
script="$root/scripts/ci/run-merge-harnesses.sh"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

pass=0; fail=0
ok() { pass=$((pass + 1)); echo "ok   $1"; }
ko() { fail=$((fail + 1)); echo "FAIL $1"; }

cat >"$tmp/ok.sh" <<'EOF'
#!/usr/bin/env bash
echo "ok-one"
exit 0
EOF
cat >"$tmp/ok2.sh" <<'EOF'
#!/usr/bin/env bash
echo "ok-two"
exit 0
EOF
cat >"$tmp/fail.sh" <<'EOF'
#!/usr/bin/env bash
echo "deliberate failure on stdout"
echo "deliberate failure on stderr" >&2
exit 7
EOF
cat >"$tmp/slow.sh" <<'EOF'
#!/usr/bin/env bash
sleep 0.2
echo "slow done"
exit 0
EOF
chmod +x "$tmp"/*.sh


out="$(MERGE_HARNESS_JOBS=2 bash "$script" "bash $tmp/ok.sh" "bash $tmp/ok2.sh" "bash $tmp/slow.sh" 2>&1)"; rc=$?
[ "$rc" -eq 0 ] && ok "all-green battery exits 0" || { ko "all-green battery exits 0 (rc=$rc)"; echo "$out"; }
grep -q "ok   ok.sh" <<<"$out" && grep -q "ok   ok2.sh" <<<"$out" && grep -q "ok   slow.sh" <<<"$out" \
  && ok "every green command is reported" || { ko "every green command is reported"; echo "$out"; }
grep -q "3/3 passed, 0 failed" <<<"$out" && ok "summary counts green battery" || { ko "summary counts green battery"; echo "$out"; }


marker="$tmp/green-ran"
cat >"$tmp/mark.sh" <<EOF
#!/usr/bin/env bash
: >"$marker"
exit 0
EOF
chmod +x "$tmp/mark.sh"
out="$(MERGE_HARNESS_JOBS=3 bash "$script" "bash $tmp/mark.sh" "bash $tmp/fail.sh" "bash $tmp/ok.sh" 2>&1)"; rc=$?
[ "$rc" -ne 0 ] && ok "a failing command fails the battery" || { ko "a failing command fails the battery (rc=$rc)"; echo "$out"; }
grep -q 'FAIL fail.sh' <<<"$out" && ok "failing command is named" || { ko "failing command is named"; echo "$out"; }
grep -q 'deliberate failure on stdout' <<<"$out" && grep -q 'deliberate failure on stderr' <<<"$out" \
  && ok "failing command's stdout and stderr are printed" || { ko "failing command's output is printed"; echo "$out"; }
[ -f "$marker" ] && ok "other commands still run after a failure" || ko "other commands still run after a failure"
grep -q "2/3 passed, 1 failed" <<<"$out" && ok "summary reflects the failure" || { ko "summary reflects the failure"; echo "$out"; }


out="$(MERGE_HARNESS_JOBS=1 bash "$script" "bash $tmp/ok.sh" "bash $tmp/ok2.sh" 2>&1)"; rc=$?
[ "$rc" -eq 0 ] && grep -q "2/2 passed, 0 failed" <<<"$out" \
  && ok "serial mode (jobs=1) still runs the whole battery" || { ko "serial mode"; echo "$out"; }


listed="$(sed -n '/^  entries=($/,/^  )$/p' "$script" | grep -o 'scripts/tests/[A-Za-z0-9._-]*\.test\.sh' | sort -u)"
present="$(cd "$root" && ls scripts/tests/*.test.sh | sort)"
[ -n "$listed" ] && [ "$listed" = "$present" ] \
  && ok "default battery lists every test script" || { ko "default battery lists every test script"; diff <(printf '%s\n' "$listed") <(printf '%s\n' "$present") >&2; }

echo
echo "merge-harness-runner: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
