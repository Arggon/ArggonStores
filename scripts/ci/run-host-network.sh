#!/usr/bin/env bash
# Runs "$@" so that it shares the Docker host's network namespace.
#
# Aspire/DCP publishes container ports on the Docker host's 127.0.0.1. An agent that
# runs as a bridge-networked container (arggon-pc-2) cannot reach that loopback, so
# AppHost StartAsync hangs until the startup timeout (E2EAppHostFixture.cs:77).
# On such an agent this re-runs the command in a sibling container with
# --network host and --volumes-from the agent (same paths, same docker socket).
# On a host-networked agent or a bare host it just runs the command.
set -euo pipefail

mode=""
if [ -n "${HOSTNAME:-}" ] && command -v docker >/dev/null 2>&1; then
  mode="$(docker inspect -f '{{.HostConfig.NetworkMode}}' "$HOSTNAME" 2>/dev/null || true)"
fi
if [ -z "$mode" ] || [ "$mode" = host ]; then
  exec "$@"
fi

image="$(docker inspect -f '{{.Config.Image}}' "$HOSTNAME")"
echo "run-host-network: agent container network '$mode'; running in a host-network sibling ($image)"
envargs=()
while IFS= read -r name; do envargs+=(-e "$name"); done < <(
  env | cut -d= -f1 | grep -vE '^(HOSTNAME|HOME|PWD|OLDPWD|SHLVL|_|AZP_TOKEN|SYSTEM_ACCESSTOKEN|.*SECRET.*|.*TOKEN.*|.*PASSWORD.*)$' || true)
exec docker run --rm --network host --volumes-from "$HOSTNAME" -w "$PWD" \
  -e HOME="${HOME:-/root}" "${envargs[@]}" --entrypoint "" "$image" "$@"
