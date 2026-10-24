#!/usr/bin/env bash
# Behaviour tests for scripts/ci-agent/*.sh (arggon-box agent recovery). Hermetic: fake
# docker/curl/pgrep on PATH, temp dir, no network, no daemon. Run: scripts/tests/ci-agent-scripts.test.sh
set -uo pipefail
root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
pass=0; fail=0
t="$(mktemp -d)"; trap 'rm -rf "$t"' EXIT
cp "$root"/scripts/ci-agent/* "$t/"; mkdir "$t/bin"
SECRET="s3cr3t-PAT-value"
# fake curl: logs argv + stdin, answers from $t/api.json (or fails when $t/api.fail exists)
cat >"$t/bin/curl" <<F
#!/bin/bash
echo "ARGV: \$*" >>"$t/curl.log"; cat >>"$t/curl.stdin"
[ -f "$t/api.fail" ] && { echo "curl: (22) 401" >&2; exit 22; }
cat "$t/api.json"
F
cat >"$t/bin/docker" <<F
#!/bin/bash
echo "\$*" >>"$t/docker.log"
case "\$1" in info) exit 0;; inspect) [ "\$2" = -f ] && echo true; exit 0;; image) echo sha256:x; exit 0;; exec) exit 0;; esac
exit 0
F
printf '#!/bin/sh\nexit 1\n' >"$t/bin/pgrep"
chmod +x "$t"/bin/*; export PATH="$t/bin:$PATH" SOCK="$t/nosock"
api() { printf '{"value":[{"status":"online","assignedRequest":%s}]}' "$1" >"$t/api.json"; rm -f "$t/api.fail"; }
ok() { if eval "$2"; then pass=$((pass+1)); echo "ok   $1"; else fail=$((fail+1)); echo "FAIL $1"; fi; }
reset() { rm -f "$t"/*.log "$t/curl.stdin"; }
echo "AZP_TOKEN=$SECRET" >"$t/.env"

reset; api '{"requestId":42}'; out="$(bash "$t/run-agent-tmpsock.sh" 2>&1)"; rc=$?
ok "busy agent: refuses (rc 3), no docker rm" '[ $rc = 3 ] && ! grep -q "^rm" "$t/docker.log" && grep -q "job 42" <<<"$out"'
reset; api null; bash "$t/run-agent-tmpsock.sh" >/dev/null 2>&1; rc=$?
ok "idle agent: recreates on quoted image" '[ $rc = 0 ] && grep -q "^rm -f ado-agent-arggon" "$t/docker.log" && grep -q "ado-agent-arggon:1$" "$t/docker.log"'
reset; touch "$t/api.fail"; out="$(bash "$t/run-agent-tmpsock.sh" 2>&1)"; rc=$?
ok "API failure: refuses with clear error" '[ $rc = 3 ] && grep -q "ERROR: ADO API request failed" <<<"$out" && ! grep -q "^rm" "$t/docker.log"'
reset; api '{"requestId":42}'; bash "$t/run-agent-tmpsock.sh" --force >/dev/null 2>&1; rc=$?
ok "--force: recreates without asking ADO" '[ $rc = 0 ] && [ ! -f "$t/curl.log" ] && grep -q "^rm -f" "$t/docker.log"'
reset; echo '<html>login</html>' >"$t/api.json"; rm -f "$t/api.fail"; out="$(bash "$t/run-agent-tmpsock.sh" 2>&1)"
ok "non-JSON answer: clear error" 'grep -q "non-JSON" <<<"$out"'
reset; api null; bash "$t/run-agent-tmpsock.sh" >/dev/null 2>&1
ok "token never in curl argv, only on stdin" '! grep -q "$SECRET" "$t/curl.log" && grep -q "$SECRET" "$t/curl.stdin"'
reset; api null; out="$(bash "$t/recover-after-reboot.sh" --check 2>&1)"
ok "recover --check: never prints the token" '! grep -q "$SECRET" <<<"$out"'
ok "recover uses its sibling scripts" '! grep -q /workspace/ci-agent "$t/recover-after-reboot.sh" "$t/run-agent-tmpsock.sh" "$t/ado-lib.sh"'
mv "$t/.env" "$t/env.bak"; reset; out="$(bash "$t/recover-after-reboot.sh" --check 2>&1)"; rc=$?
ok "recover --check without .env: local checks only, rc 0, no API" '[ $rc = 0 ] && [ ! -f "$t/curl.log" ] && grep -q "ADO status not checked" <<<"$out" && grep -q "container: running" <<<"$out"'
reset; bash "$t/recover-after-reboot.sh" >/dev/null 2>&1; rc=$?
ok "recover without .env (not --check): fails" '[ $rc = 1 ]'
mv "$t/env.bak" "$t/.env"

echo; echo "ci-agent-scripts: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
