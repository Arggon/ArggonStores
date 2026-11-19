#!/usr/bin/env bash
# Behaviour tests for the sibling-image derivation in scripts/ci/run-host-network.sh
# (task-ci-bake-the-chromium-deps-into-the-e2e-sibling-image). Hermetic: fake docker on
# PATH, no real containers. Run from anywhere:
#   scripts/tests/run-host-network-image.test.sh      # optional arg: repo root
set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
script="$root/scripts/ci/run-host-network.sh"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

mkdir -p "$tmp/bin"
cat >"$tmp/bin/docker" <<'EOF'
#!/usr/bin/env bash
cmd="$1"; shift
printf '%s %s\n' "$cmd" "$*" >>"${DOCKER_LOG:?}"
case "$cmd" in
  inspect)
    # `docker inspect -f '{{.HostConfig.NetworkMode}}' <host>` answers bridge (so the sibling path runs);
    # the mount lookups answer a fake host path; the image lookup answers the agent image.
    case "$*" in
      *HostConfig.NetworkMode*) echo bridge ;;
      *Config.Image*) echo "${AGENT_IMAGE:-ado-agent-arggon:1}" ;;
      *) echo '[{"Mounts":[{"Destination":"/azp/_work","Type":"bind","Source":"/host/work"},{"Destination":"/var/run/docker.sock","Type":"bind","Source":"/host/sock"}]}]' ;;
    esac
    ;;
  image)
    # `docker image inspect <tag>`: succeed only when the tag is in IMAGE_EXISTS.
    for t in ${IMAGE_EXISTS:-}; do
      [ "$*" = "inspect $t" ] && exit 0
    done
    exit 1
    ;;
  build)
    [ "${BUILD_FAILS:-0}" = 1 ] && exit 1
    # remember the tag we were asked to build
    prev=""
    for a in "$@"; do
      [ "$prev" = "-t" ] && echo "$a" >"${BUILT_TAG:?}"
      prev="$a"
    done
    exit 0
    ;;
  run)
    exit 0
    ;;
esac
exit 0
EOF
chmod +x "$tmp/bin/docker"
export PATH="$tmp/bin:$PATH"
export DOCKER_LOG="$tmp/docker.log"
export BUILT_TAG="$tmp/built.tag"
export AGENT_WORKFOLDER=/azp/_work
export HOSTNAME=fakeagent

pass=0; fail=0
ok() { pass=$((pass + 1)); echo "ok   $1"; }
ko() { fail=$((fail + 1)); echo "FAIL $1"; }
reset() { : >"$DOCKER_LOG"; rm -f "$BUILT_TAG"; }

# 1. No derived image yet -> builds it once, then runs the sibling from the derived tag.
reset; unset IMAGE_EXISTS BUILD_FAILS
out="$(bash "$script" true 2>&1)"; rc=$?
[ "$rc" -eq 0 ] && ok "runs when the derived image has to be built" || { ko "runs (rc=$rc)"; echo "$out"; }
grep -q '^build ' "$DOCKER_LOG" && ok "builds the derived image when missing" || ko "builds the derived image when missing"
grep -q 'host-network-sibling.Dockerfile' "$DOCKER_LOG" && ok "build uses the committed Dockerfile" || ko "build uses the committed Dockerfile"
grep -q 'run .*ado-agent-arggon:1-e2ev1' "$DOCKER_LOG" && ok "sibling runs from the derived tag" || { ko "sibling runs from the derived tag"; grep '^run ' "$DOCKER_LOG"; }

# 2. Derived image already present -> no build, sibling from the derived tag.
reset; export IMAGE_EXISTS='ado-agent-arggon:1-e2ev1'
out="$(bash "$script" true 2>&1)"; rc=$?
[ "$rc" -eq 0 ] && ! grep -q '^build ' "$DOCKER_LOG" && grep -q 'run .*ado-agent-arggon:1-e2ev1' "$DOCKER_LOG" \
  && ok "reuses a cached derived image (no rebuild)" || { ko "reuses a cached derived image"; grep '^build \|^run ' "$DOCKER_LOG"; echo "$out"; }

# 3. Build failure -> falls back to the agent image (fail-safe, still runs).
reset; unset IMAGE_EXISTS; export BUILD_FAILS=1
out="$(bash "$script" true 2>&1)"; rc=$?
[ "$rc" -eq 0 ] && grep -q 'run .*ado-agent-arggon:1 ' "$DOCKER_LOG" && ! grep -q 'run .*e2ev1' "$DOCKER_LOG" \
  && ok "build failure falls back to the agent image" || { ko "build failure falls back to the agent image"; grep '^run ' "$DOCKER_LOG"; echo "$out"; }
grep -q 'could not build' <<<"$out" && ok "fallback is reported in the log" || ko "fallback is reported in the log"

# 4. The Dockerfile is committed and pins the base image through an ARG.
grep -q '^ARG BASE_IMAGE' "$root/scripts/ci/host-network-sibling.Dockerfile" \
  && grep -q '^FROM ${BASE_IMAGE}' "$root/scripts/ci/host-network-sibling.Dockerfile" \
  && ok "Dockerfile derives from the agent image via ARG BASE_IMAGE" || ko "Dockerfile derives from ARG BASE_IMAGE"
grep -q 'install-deps chromium' "$root/azure-pipelines.yml" \
  && ok "the in-sibling install-deps fallback is still there" || ko "install-deps fallback still present"

echo
echo "run-host-network image: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
