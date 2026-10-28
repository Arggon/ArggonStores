#!/usr/bin/env bash
# Harness for scripts/ci/cleanup-testcontainers.sh (label-only removal).
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
SCRIPT="$ROOT/scripts/ci/cleanup-testcontainers.sh"
fail=0; pass=0
ok() { pass=$((pass+1)); echo "ok   $1"; }
ko() { fail=$((fail+1)); echo "FAIL $1"; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
PATH="$tmp/bin:$PATH"
mkdir -p "$tmp/bin"

# Fake docker that records rm -f and answers ps/inspect from fixtures.
cat > "$tmp/bin/docker" <<'FAKE'
#!/usr/bin/env bash
set -euo pipefail
log="${FAKE_DOCKER_LOG:?}"
echo "$@" >> "$log"
case "${1:-}" in
  ps)
    # docker ps -aq --filter label=...
    if [[ "$*" == *label=arggon.testcontainers=1* ]]; then
      if [[ "$*" == *label=arggon.ci.build=42* ]]; then
        printf '%s\n' c-build42
      else
        # c-fresh is young; c-build42/c-other are old (for --stale-hours)
        printf '%s\n' c-build42 c-other c-fresh c-agent
      fi
    fi
    exit 0
    ;;
  inspect)
    id="${@: -1}"
    fresh="$(date -u -d '30 minutes ago' +%Y-%m-%dT%H:%M:%SZ 2>/dev/null || date -u -v-30M +%Y-%m-%dT%H:%M:%SZ)"
    case "$id" in
      c-build42) echo "/tc-postgres-42 postgres:16 2020-01-01T00:00:00Z" ;;
      c-other)   echo "/tc-postgres-other postgres:16 2020-01-01T00:00:00Z" ;;
      c-fresh)   echo "/tc-postgres-fresh postgres:16 $fresh" ;;
      c-agent)   echo "/ado-agent-arggon-pc-2 ado-agent-arggon:1 2020-01-01T00:00:00Z" ;;
      *) echo "/unknown unknown:latest 2020-01-01T00:00:00Z" ;;
    esac
    exit 0
    ;;
  rm)
    exit 0
    ;;
  *)
    echo "fake-docker: unexpected $*" >&2
    exit 1
    ;;
esac
FAKE
chmod +x "$tmp/bin/docker"

# 1) With BUILD_BUILDID: only this build's id is queried and removed
export FAKE_DOCKER_LOG="$tmp/log1"; : > "$FAKE_DOCKER_LOG"
out="$(BUILD_BUILDID=42 "$SCRIPT" 2>&1)" || { echo "$out"; ko "exit 0 with BUILD_BUILDID"; }
echo "$out" | grep -q 'removing c-build42' && ok "removes this build's labeled container" || { echo "$out"; ko "removes this build"; }
echo "$out" | grep -q 'removing c-agent\|REFUSING' && { echo "$out"; ko "must not touch agent when filtered by build"; } || ok "build filter hides other ids"
grep -q 'rm -f c-build42' "$FAKE_DOCKER_LOG" && ok "docker rm -f for build container" || ko "docker rm logged"

# 2) Without BUILD_BUILDID: all labeled; agent-like name refused
export FAKE_DOCKER_LOG="$tmp/log2"; : > "$FAKE_DOCKER_LOG"
out="$("$SCRIPT" 2>&1)" || { echo "$out"; ko "exit 0 without BUILD_BUILDID"; }
echo "$out" | grep -q 'removing c-build42' && ok "removes labeled non-agent" || ko "remove labeled"
echo "$out" | grep -q 'removing c-other' && ok "removes other labeled" || ko "remove other"
echo "$out" | grep -q 'removing c-fresh' && ok "removes fresh when no stale filter" || ko "remove fresh"
echo "$out" | grep -qi 'REFUSING agent-like' && ok "refuses ado-agent name" || ko "refuse agent"
grep -q 'rm -f c-agent' "$FAKE_DOCKER_LOG" && ko "must not rm agent" || ok "no rm for agent"

# 3) --stale-hours: remove old labeled, keep young, still refuse agent
export FAKE_DOCKER_LOG="$tmp/log3"; : > "$FAKE_DOCKER_LOG"
out="$("$SCRIPT" --stale-hours 4 2>&1)" || { echo "$out"; ko "exit 0 with --stale-hours"; }
echo "$out" | grep -q 'removing c-build42' && ok "stale-hours removes old container" || { echo "$out"; ko "stale removes old"; }
echo "$out" | grep -q 'removing c-other' && ok "stale-hours removes other old" || ko "stale removes other"
echo "$out" | grep -q 'keep c-fresh' && ok "stale-hours keeps young container" || { echo "$out"; ko "stale keeps fresh"; }
echo "$out" | grep -qi 'REFUSING agent-like' && ok "stale-hours still refuses agent" || ko "stale refuse agent"
grep -q 'rm -f c-fresh' "$FAKE_DOCKER_LOG" && ko "must not rm fresh under stale-hours" || ok "no rm for fresh"
grep -q 'rm -f c-agent' "$FAKE_DOCKER_LOG" && ko "must not rm agent under stale-hours" || ok "no rm for agent under stale-hours"

# 4) No docker → soft exit
emptydir="$tmp/emptybin"; mkdir -p "$emptydir"
out="$(PATH="$emptydir" /bin/bash "$SCRIPT" 2>&1)" && echo "$out" | grep -q 'docker not on PATH' && ok "no docker is soft OK" || { echo "$out"; ko "no docker"; }

# 5) Script is executable and refuses unknown args
"$SCRIPT" --nope 2>/dev/null && ko "unknown arg" || ok "unknown arg exits non-zero"

echo "cleanup-testcontainers harness: $pass passed, $fail failed"
[ "$fail" = 0 ]
