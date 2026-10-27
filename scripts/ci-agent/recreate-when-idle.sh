#!/bin/bash
# Recreate ado-agent-arggon only when arggon-box is idle. Never forces. Never prints secrets.
set -uo pipefail
D="$(cd "$(dirname "$0")" && pwd)"
. "$D/ado-lib.sh"
export DOCKER_HOST="${DOCKER_HOST:-unix:///tmp/docker.sock}"
ENV_FILE="${ENV_FILE:-$D/.env}"; set -a; . "$ENV_FILE"; set +a
ok=0
for i in $(seq 240); do
  [ "$(agent_state arggon-box)" = "online idle" ] && { sleep 10; [ "$(agent_state arggon-box)" = "online idle" ] && { ok=1; break; }; }
  sleep 15
done
[ $ok = 1 ] || { echo "TIMEOUT: agent never idle, not recreated"; exit 2; }
echo "idle at $(date +%T), recreating"; bash "$D/run-agent-tmpsock.sh" >/dev/null || exit $?
for i in $(seq 24); do s="$(agent_state arggon-box)" && [ "${s%% *}" = online ] && break; sleep 5; done; echo "post: ${s:-unknown}"
docker exec ado-agent-arggon bash -c 'b=$(ls -d /azp/_work/1/ms-playwright/chromium_headless_shell-*/chrome-headless-shell-linux64/chrome-headless-shell|head -1); echo missing_libs=$(ldd $b | grep -c "not found"); echo override=$TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE; ldconfig -p | grep -c libglib-2.0'
