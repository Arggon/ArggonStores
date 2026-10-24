#!/bin/bash
# (Re)create the arggon-box agent container. Refuses while arggon-box has an assigned job
# (or when that can't be checked) unless --force. Never prints AZP_TOKEN.
# Env: SOCK (host daemon socket, default /tmp/docker.sock), ENV_FILE (default: .env next to
# this script), IMAGE (default ado-agent-arggon:1), MSBUILD_MAXCPU (default 2: MSBuild node cap,
# read by the pipeline as ARGGON_MSBUILD_MAXCPU; empty = no cap).
set -euo pipefail
D="$(cd "$(dirname "$0")" && pwd)"
. "$D/ado-lib.sh"
SHM_SIZE="${SHM_SIZE:-1g}"   # Chromium needs more than docker's 64m /dev/shm
MSBUILD_MAXCPU="${MSBUILD_MAXCPU-2}"   # box-only memory cap; other agents never set ARGGON_MSBUILD_MAXCPU
SOCK="${SOCK:-/tmp/docker.sock}"; ENV_FILE="${ENV_FILE:-$D/.env}"; IMAGE="${IMAGE:-ado-agent-arggon:1}"
FORCE=0; [ "${1:-}" = "--force" ] && FORCE=1
[ -f "$ENV_FILE" ] || { echo "ERROR: $ENV_FILE missing (AZP_TOKEN): ask Gonzalo for a new PAT" >&2; exit 1; }
if [ "$FORCE" = 0 ] && docker inspect ado-agent-arggon >/dev/null 2>&1; then
  set -a; . "$ENV_FILE"; set +a
  st="$(agent_state arggon-box)" || { echo "REFUSED: can't confirm arggon-box is idle (use --force)" >&2; exit 3; }
  [ "${st#* }" = idle ] || { echo "REFUSED: arggon-box is running job ${st#* }; retry when idle or use --force" >&2; exit 3; }
fi
docker rm -f ado-agent-arggon >/dev/null 2>&1 || true
docker run -d --name ado-agent-arggon --shm-size="$SHM_SIZE" --oom-score-adj "${OOM_SCORE_ADJ:--500}" -e TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE="$SOCK" --restart unless-stopped --network host \
  -v "$SOCK":/var/run/docker.sock -v ado-agent-arggon-data:/azp/_work -v ado-agent-arggon-usersecrets:/root/.microsoft/usersecrets \
  --env-file "$ENV_FILE" -e AZP_URL=https://dev.azure.com/ArggonStores \
  -e AZP_POOL=Default -e CI=true -e NUGET_CERT_REVOCATION_MODE=offline -e AZURE_BICEP_USE_BINARY_FROM_PATH=true -e AZURE_BICEP_CHECK_VERSION=false -e MSBUILDDISABLENODEREUSE=1 -e DOTNET_CLI_USE_MSBUILD_SERVER=0 -e UseSharedCompilation=false \
  -e ARGGON_MSBUILD_MAXCPU="$MSBUILD_MAXCPU" -e AZP_AGENT_NAME=arggon-box "$IMAGE"
