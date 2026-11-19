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
ok "docker run gets --shm-size=1g by default" 'grep -q -- "--shm-size=1g" "$t/docker.log"'
ok "docker run caps MSBuild memory (node reuse off, no build server/shared compiler, -m:2 via ARGGON_MSBUILD_MAXCPU)" 'grep -q -- "-e MSBUILDDISABLENODEREUSE=1 " "$t/docker.log" && grep -q -- "-e DOTNET_CLI_USE_MSBUILD_SERVER=0 " "$t/docker.log" && grep -q -- "-e UseSharedCompilation=false " "$t/docker.log" && grep -q -- "-e ARGGON_MSBUILD_MAXCPU=2 " "$t/docker.log"'
reset; api null; MSBUILD_MAXCPU=4 bash "$t/run-agent-tmpsock.sh" >/dev/null 2>&1
ok "MSBUILD_MAXCPU overrides the node cap" 'grep -q -- "-e ARGGON_MSBUILD_MAXCPU=4 " "$t/docker.log"'
# Pipeline: -m only when ARGGON_MSBUILD_MAXCPU is set, so other agents keep the default.
# The two build steps carry the cap; the Test step no longer builds (--no-build), so it
# carries no -m and cannot spawn extra MSBuild nodes.
m='${ARGGON_MSBUILD_MAXCPU:+-m:$ARGGON_MSBUILD_MAXCPU}'
ok "pipeline: single build passes the cap, Test runs --no-build" '[ "$(grep -cF -- "$m" "$root/azure-pipelines.yml")" -eq 1 ] && [ "$(grep -c -- "dotnet test .*--no-build --no-restore" "$root/azure-pipelines.yml")" -ge 2 ]'
ok "cap expands to nothing when unset, -m:2 when set" '[ -z "$(unset ARGGON_MSBUILD_MAXCPU; eval echo "$m")" ] && [ "$(ARGGON_MSBUILD_MAXCPU=2; eval echo "$m")" = -m:2 ]'
ok "docker run gets --oom-score-adj -500 and --memory/--memory-swap 8g by default" 'grep -q -- "--oom-score-adj -500 --memory 8g --memory-swap 8g " "$t/docker.log"'
reset; api null; OOM_SCORE_ADJ=0 AGENT_MEMORY=6g AGENT_MEMORY_SWAP=7g bash "$t/run-agent-tmpsock.sh" >/dev/null 2>&1
ok "OOM_SCORE_ADJ, AGENT_MEMORY and AGENT_MEMORY_SWAP override" 'grep -q -- "--oom-score-adj 0 --memory 6g --memory-swap 7g " "$t/docker.log"'
reset; api null; MSBUILD_MAXCPU= bash "$t/run-agent-tmpsock.sh" >/dev/null 2>&1; rc=$?
ok "empty MSBUILD_MAXCPU is accepted (no cap)" '[ $rc = 0 ] && grep -q -- "-e ARGGON_MSBUILD_MAXCPU= " "$t/docker.log"'
rej() { rv="${1%%=*}"; reset; api null; out="$(env "$1" bash "$t/run-agent-tmpsock.sh" --force 2>&1)"; rc=$?
  ok "rejects $1 (rc 2, no docker rm/run)" '[ $rc = 2 ] && grep -q "^ERROR: $rv" <<<"$out" && ! grep -q "^rm\|^run" "$t/docker.log" 2>/dev/null'; }
for v in "MSBUILD_MAXCPU=0" "MSBUILD_MAXCPU=100" "MSBUILD_MAXCPU=2 -p:Foo=bar" "MSBUILD_MAXCPU=x" \
         "OOM_SCORE_ADJ=-1001" "OOM_SCORE_ADJ=1001" "OOM_SCORE_ADJ=abc" "OOM_SCORE_ADJ=--5" \
         "AGENT_MEMORY=8gb" "AGENT_MEMORY=0" "AGENT_MEMORY=8g;x" "AGENT_MEMORY_SWAP=lots" "AGENT_MEMORY_SWAP=-2"; do rej "$v"; done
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

# start.sh (container entrypoint): token never in argv, unset before run.sh.
mkdir "$t/agent"; cd "$t/agent"
printf '#!/bin/bash\necho "ARGV: $*" >>"%s/cfg.log"; echo "ENV: ${VSTS_AGENT_INPUT_TOKEN:-none}" >>"%s/cfg.log"; touch .agent\n' "$t" "$t" >config.sh
printf '#!/bin/bash\necho "RUN AZP=${AZP_TOKEN:-unset} VSTS=${VSTS_AGENT_INPUT_TOKEN:-unset}" >"%s/run.log"\n' "$t" >run.sh
chmod +x config.sh run.sh; rm -f "$t/cfg.log" "$t/run.log"
AZP_URL=https://example.invalid AZP_TOKEN="$SECRET" bash "$t/start.sh" >/dev/null 2>&1; cd - >/dev/null
ok "start.sh: config.sh gets the token via env, never argv" 'grep -q "ENV: $SECRET" "$t/cfg.log" && ! grep "^ARGV" "$t/cfg.log" | grep -q -- "$SECRET\|--token"'
ok "start.sh: run.sh starts with AZP_TOKEN and VSTS_AGENT_INPUT_TOKEN unset" 'grep -q "RUN AZP=unset VSTS=unset" "$t/run.log"'
ok "start.sh: no -u/--token with the token anywhere" '! grep -q -- "-u \":\$AZP_TOKEN\|--token" "$t/start.sh"'
ok "start.sh: unset comes before exec ./run.sh" 'awk "/^unset AZP_TOKEN/{u=NR} /^exec .\/run.sh/{r=NR} END{exit !(u && r && u<r)}" "$t/start.sh"'

echo; echo "ci-agent-scripts: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
