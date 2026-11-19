#!/usr/bin/env bash
# ADR-0013: compile-only check for infra/postgres-chile so the module can't rot.
# Hermetic apart from fetching a pinned Bicep CLI when neither `bicep` nor
# `az bicep` is on the agent. Never deploys; needs no Azure login.
set -euo pipefail
BICEP_VERSION="v0.48.1"
# Official digest from the GitHub release asset (gh api repos/Azure/bicep/releases/tags/v0.48.1).
BICEP_SHA256="b09ec25a9d376c1f8e33ede6ed22b587f915ad68488d5db77a6f9541748c7f6e"
files=(infra/postgres-chile/main.bicep)

if command -v bicep >/dev/null 2>&1; then
  run() { bicep build "$1" --stdout >/dev/null; bicep lint "$1"; }
elif command -v az >/dev/null 2>&1 && az bicep version >/dev/null 2>&1; then
  run() { az bicep build --file "$1" --stdout >/dev/null; az bicep lint --file "$1"; }
else
  dir="${AGENT_TEMPDIRECTORY:-${TMPDIR:-/tmp}}/bicep-${BICEP_VERSION}"
  mkdir -p "$dir"
  if ! echo "${BICEP_SHA256}  $dir/bicep" | sha256sum -c --status 2>/dev/null; then
    curl -fsSL -o "$dir/bicep.tmp" "https://github.com/Azure/bicep/releases/download/${BICEP_VERSION}/bicep-linux-x64"
    if ! echo "${BICEP_SHA256}  $dir/bicep.tmp" | sha256sum -c --status; then
      rm -f "$dir/bicep.tmp"
      echo "bicep ${BICEP_VERSION} checksum mismatch; refusing to run" >&2
      exit 1
    fi
    mv "$dir/bicep.tmp" "$dir/bicep"
    chmod +x "$dir/bicep"
  fi
  run() { "$dir/bicep" build "$1" --stdout >/dev/null; "$dir/bicep" lint "$1"; }
fi

for f in "${files[@]}"; do
  echo "bicep build+lint: $f"
  run "$f"
done
echo "infra/postgres-chile bicep OK"
