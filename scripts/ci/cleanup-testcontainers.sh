#!/usr/bin/env bash
# Remove Api.Tests Testcontainers left on the self-hosted Docker daemon.
# ONLY containers with label arggon.testcontainers=1. Never ado-agent-* or
# unlabeled containers (including Gonzalo's own postgres).
#
# Usage:
#   BUILD_BUILDID=123 scripts/ci/cleanup-testcontainers.sh   # this build only
#   scripts/ci/cleanup-testcontainers.sh                     # every labeled leftover
#   scripts/ci/cleanup-testcontainers.sh --stale-hours 4     # labeled + created >4h ago
set -euo pipefail

STALE_HOURS=""
while [ $# -gt 0 ]; do
  case "$1" in
    --stale-hours)
      STALE_HOURS="${2:?--stale-hours needs a number}"
      shift 2
      ;;
    -h|--help)
      sed -n '2,12p' "$0"
      exit 0
      ;;
    *)
      echo "cleanup-testcontainers: unknown arg: $1" >&2
      exit 2
      ;;
  esac
done

if ! command -v docker >/dev/null 2>&1; then
  echo "cleanup-testcontainers: docker not on PATH; nothing to do"
  exit 0
fi

filters=(--filter "label=arggon.testcontainers=1")
if [ -n "${BUILD_BUILDID:-}" ]; then
  filters+=(--filter "label=arggon.ci.build=${BUILD_BUILDID}")
fi

mapfile -t ids < <(docker ps -aq "${filters[@]}" 2>/dev/null || true)
if [ "${#ids[@]}" -eq 0 ] || [ -z "${ids[0]:-}" ]; then
  echo "cleanup-testcontainers: no labeled Testcontainers to remove"
  exit 0
fi

now_epoch="$(date +%s)"
removed=0
skipped=0
for id in "${ids[@]}"; do
  [ -n "$id" ] || continue
  # Name + image for the log; refuse anything that looks like an ADO agent.
  meta="$(docker inspect -f '{{.Name}} {{.Config.Image}} {{.Created}}' "$id" 2>/dev/null || true)"
  [ -n "$meta" ] || continue
  name="$(awk '{print $1}' <<<"$meta")"
  image="$(awk '{print $2}' <<<"$meta")"
  created="$(awk '{print $3}' <<<"$meta")"
  base="${name#/}"
  case "$base" in
    ado-agent*|ado-agent-arggon*)
      echo "cleanup-testcontainers: REFUSING agent-like container $name ($id)"
      skipped=$((skipped + 1))
      continue
      ;;
  esac

  if [ -n "$STALE_HOURS" ]; then
    # Created is RFC3339; refuse if we can't parse.
    created_epoch="$(date -d "$created" +%s 2>/dev/null || date -j -f '%Y-%m-%dT%H:%M:%S' "${created%%.*}" +%s 2>/dev/null || echo "")"
    if [ -z "$created_epoch" ]; then
      echo "cleanup-testcontainers: skip $id (unparseable Created=$created)"
      skipped=$((skipped + 1))
      continue
    fi
    age_h=$(( (now_epoch - created_epoch) / 3600 ))
    if [ "$age_h" -lt "$STALE_HOURS" ]; then
      echo "cleanup-testcontainers: keep $id ($base, age ${age_h}h < ${STALE_HOURS}h)"
      skipped=$((skipped + 1))
      continue
    fi
  fi

  echo "cleanup-testcontainers: removing $id name=$base image=$image"
  docker rm -f "$id" >/dev/null
  removed=$((removed + 1))
done

echo "cleanup-testcontainers: removed=$removed skipped=$skipped"
