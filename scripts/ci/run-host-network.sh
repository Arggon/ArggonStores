#!/usr/bin/env bash
# Runs "$@" so that it shares the Docker host's network namespace.
#
# Aspire/DCP publishes container ports on the Docker host's 127.0.0.1. An agent that
# runs as a bridge-networked container (arggon-pc-2) cannot reach that loopback, so
# AppHost StartAsync hangs until the startup timeout (E2EAppHostFixture.cs:77).
# On such an agent this re-runs the command in a sibling container with --network host.
# On a host-networked agent or a bare host it just runs the command.
#
# The sibling gets only: the agent work folder (same path), the docker socket and an
# allowlist of env vars. The agent root (.agent, .credentials, .env) is not mounted.
# Name it with RUN_HOST_NETWORK_NAME so an always() step can `docker rm -f` it.
set -euo pipefail

mode=""
if [ -n "${HOSTNAME:-}" ] && command -v docker >/dev/null 2>&1; then
  mode="$(docker inspect -f '{{.HostConfig.NetworkMode}}' "$HOSTNAME" 2>/dev/null || true)"
fi
if [ -z "$mode" ] || [ "$mode" = host ]; then
  exec "$@"
fi

work="${AGENT_WORKFOLDER:?AGENT_WORKFOLDER not set}"
# Host-side source of a mount in the agent container: volume name, else bind path.
mount_src() {
  docker inspect "$HOSTNAME" | jq -er --arg d "$1" \
    '.[0].Mounts[] | select(.Destination == $d) | if .Type == "volume" then .Name else .Source end'
}
work_src="$(mount_src "$work")" || { echo "run-host-network: $work is not a mount of $HOSTNAME" >&2; exit 1; }
sock_src="$(mount_src /var/run/docker.sock)" || { echo "run-host-network: docker socket is not a mount of $HOSTNAME" >&2; exit 1; }
image="$(docker inspect -f '{{.Config.Image}}' "$HOSTNAME")"

# Allowlist: exact names, plus these prefixes. Never anything token-like.
names='^(PATH|HOME|CI|TF_BUILD|LANG|LC_ALL|DOTNET_ROOT|PLAYWRIGHT_BROWSERS_PATH|ASPNETCORE_ENVIRONMENT|AGENT_WORKFOLDER|AGENT_TEMPDIRECTORY|AGENT_TOOLSDIRECTORY|BUILD_SOURCESDIRECTORY|BUILD_ARTIFACTSTAGINGDIRECTORY|PIPELINE_WORKSPACE)$'
prefixes='^(DOTNET_|NUGET_|TESTCONTAINERS_|ASPIRE_|E2E_)'
envargs=()
while IFS= read -r n; do envargs+=(-e "$n"); done < <(
  compgen -e | grep -E "$names|$prefixes" | grep -viE 'TOKEN|SECRET|PASSWORD|PASSWD|CREDENTIAL|_KEY$|APIKEY' || true)

name="${RUN_HOST_NETWORK_NAME:-run-host-network-$$}"
echo "run-host-network: agent network '$mode'; running in host-network sibling '$name' ($image)"
exec docker run --rm --init --name "$name" --network host \
  -v "$work_src:$work" -v "$sock_src:/var/run/docker.sock" \
  -w "$PWD" "${envargs[@]}" --entrypoint "" "$image" "$@"
