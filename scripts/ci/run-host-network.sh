#!/usr/bin/env bash











set -euo pipefail

mode=""
if [ -n "${HOSTNAME:-}" ] && command -v docker >/dev/null 2>&1; then
  mode="$(docker inspect -f '{{.HostConfig.NetworkMode}}' "$HOSTNAME" 2>/dev/null || true)"
fi
if [ -z "$mode" ] || [ "$mode" = host ]; then
  exec "$@"
fi

work="${AGENT_WORKFOLDER:?AGENT_WORKFOLDER not set}"

mount_src() {
  docker inspect "$HOSTNAME" | jq -er --arg d "$1" \
    '.[0].Mounts[] | select(.Destination == $d) | if .Type == "volume" then .Name else .Source end'
}
work_src="$(mount_src "$work")" || { echo "run-host-network: $work is not a mount of $HOSTNAME" >&2; exit 1; }
sock_src="$(mount_src /var/run/docker.sock)" || { echo "run-host-network: docker socket is not a mount of $HOSTNAME" >&2; exit 1; }
image="$(docker inspect -f '{{.Config.Image}}' "$HOSTNAME")"
aspire_bundle="${HOME:-}/.aspire/bundle"
bundle_mount=()
if [ -d "$aspire_bundle" ]; then
  bundle_mount=(-v "$aspire_bundle:$aspire_bundle:ro")
fi





SIBLING_IMAGE_REV=v1
sibling_image="${image}-e2e${SIBLING_IMAGE_REV}"
if ! docker image inspect "$sibling_image" >/dev/null 2>&1; then
  dockerfile="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/host-network-sibling.Dockerfile"
  if [ -f "$dockerfile" ] && docker build --build-arg "BASE_IMAGE=$image" -t "$sibling_image" -f "$dockerfile" \
      "$(dirname "$dockerfile")" >/tmp/run-host-network-build.log 2>&1; then
    echo "run-host-network: built sibling image $sibling_image (Chromium deps baked in)"
  else
    echo "run-host-network: could not build $sibling_image; using $image (the e2e step installs deps itself)" >&2
    sibling_image="$image"
  fi
fi


names='^(PATH|HOME|CI|TF_BUILD|LANG|LC_ALL|DOTNET_ROOT|PLAYWRIGHT_BROWSERS_PATH|ASPNETCORE_ENVIRONMENT|AGENT_WORKFOLDER|AGENT_TEMPDIRECTORY|AGENT_TOOLSDIRECTORY|BUILD_SOURCESDIRECTORY|BUILD_ARTIFACTSTAGINGDIRECTORY|PIPELINE_WORKSPACE)$'
prefixes='^(DOTNET_|NUGET_|TESTCONTAINERS_|ASPIRE_|E2E_)'
envargs=()
while IFS= read -r n; do envargs+=(-e "$n"); done < <(
  compgen -e | grep -E "$names|$prefixes" | grep -viE 'TOKEN|SECRET|PASSWORD|PASSWD|CREDENTIAL|_KEY$|APIKEY' || true)

name="${RUN_HOST_NETWORK_NAME:-run-host-network-$$}"
echo "run-host-network: agent network '$mode'; running in host-network sibling '$name' ($sibling_image)"
exec docker run --rm --init --name "$name" --network host \
  -v "$work_src:$work" -v "$sock_src:/var/run/docker.sock" "${bundle_mount[@]}" \
  -w "$PWD" "${envargs[@]}" --entrypoint "" "$sibling_image" "$@"
