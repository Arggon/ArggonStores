#!/bin/bash
# One-command recovery after a box reboot/reset. Idempotent, no sudo. Never prints AZP_TOKEN.
# Daemon: dockerd -H unix:///tmp/docker.sock --group box ; agent: run-agent-tmpsock.sh
# Usage: recover-after-reboot.sh [--check]   (--check = report only, change nothing)
set -euo pipefail
D=/workspace/ci-agent
IMAGE=ado-agent-arggon:1   # has the Chromium apt deps (libglib-2.0 etc., #778); rollback: ado-agent-arggon:rollback-4885
# Daemon socket: /tmp/docker.sock (rootless-ish box daemon); fall back to /var/run/docker.sock
# when only the system daemon's socket exists.
SOCK=/tmp/docker.sock
[ ! -S "$SOCK" ] && [ -S /var/run/docker.sock ] && SOCK=/var/run/docker.sock
export DOCKER_HOST=unix://$SOCK
CHECK=0; [ "${1:-}" = "--check" ] && CHECK=1
do_(){ if [ $CHECK = 1 ]; then echo "would: $*"; else "$@"; fi; }
[ -f "$D/.env" ] || { echo "MISSING $D/.env (AZP_TOKEN): ask Gonzalo for a new PAT"; exit 1; }
for f in Dockerfile start.sh run-agent-tmpsock.sh; do
  [ -f "$D/$f" ] || { echo "MISSING $D/$f"; [ $CHECK = 1 ] || exit 1; }
done
command -v docker >/dev/null || { echo "docker CLI missing: install docker-ce (needs root once)"; exit 1; }
if ! docker info >/dev/null 2>&1; then
  if pgrep -f "dockerd -H unix://$SOCK" >/dev/null; then echo "== dockerd running but not answering yet"
  else echo "== starting dockerd on $SOCK (log: $D/dockerd.log)"
       do_ sh -c "nohup dockerd -H unix://$SOCK --group box >>$D/dockerd.log 2>&1 &"; fi
  [ $CHECK = 1 ] || for i in $(seq 30); do docker info >/dev/null 2>&1 && break; sleep 1; done
  [ $CHECK = 1 ] || docker info >/dev/null 2>&1 || { echo "dockerd not reachable on $SOCK"; exit 1; }
else echo "dockerd: up on $SOCK"; fi
if ! docker image inspect $IMAGE >/dev/null 2>&1; then
  echo "== building $IMAGE"; do_ docker build -q -t $IMAGE "$D"
else echo "image: present"; fi
if [ "$(docker inspect -f '{{.State.Running}}' ado-agent-arggon 2>/dev/null)" = true ] \
   && [ "$(docker inspect -f '{{.Image}}' ado-agent-arggon)" != "$(docker image inspect -f '{{.Id}}' "$IMAGE")" ]; then
  echo "WARN: container not on $IMAGE; recreate when idle (recreate-when-idle.sh)"
fi
if [ "$(docker inspect -f '{{.State.Running}}' ado-agent-arggon 2>/dev/null)" != true ]; then
  echo "== starting agent container"; do_ env SOCK="$SOCK" bash "$D/run-agent-tmpsock.sh" >/dev/null
else echo "container: running"
  docker exec ado-agent-arggon sh -c '[ "$TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE" = '"$SOCK"' ]' \
    || echo "WARN: container lacks TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE; recreate with run-agent-tmpsock.sh when idle"
fi
set -a; . "$D/.env"; set +a
st=unknown
for i in $(seq 24); do
  st=$(curl -s -u ":$AZP_TOKEN" "https://dev.azure.com/ArggonStores/_apis/distributedtask/pools/1/agents?agentName=arggon-box&api-version=7.1" | jq -r '.value[0].status')
  [ "$st" = online ] && { echo "arggon-box: online"; exit 0; }; [ $CHECK = 1 ] && break; sleep 5
done
echo "arggon-box: $st (check: DOCKER_HOST=$DOCKER_HOST docker logs --tail 50 ado-agent-arggon)"; exit 1
