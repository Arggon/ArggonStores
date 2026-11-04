#!/usr/bin/env bash
# #1005 L5: compile-only check for infra/email so the template can't rot.
# Hermetic apart from fetching a pinned Bicep CLI when neither `bicep` nor
# `az bicep` is on the agent. Never deploys; needs no Azure login.
set -euo pipefail
BICEP_VERSION="v0.48.1"
files=(infra/email/acs-email.bicep)

if command -v bicep >/dev/null 2>&1; then
  run() { bicep build "$1" --stdout >/dev/null; bicep lint "$1"; }
elif command -v az >/dev/null 2>&1 && az bicep version >/dev/null 2>&1; then
  run() { az bicep build --file "$1" --stdout >/dev/null; az bicep lint --file "$1"; }
else
  dir="${AGENT_TEMPDIRECTORY:-${TMPDIR:-/tmp}}/bicep-${BICEP_VERSION}"
  mkdir -p "$dir"
  if [ ! -x "$dir/bicep" ]; then
    curl -fsSL -o "$dir/bicep" "https://github.com/Azure/bicep/releases/download/${BICEP_VERSION}/bicep-linux-x64"
    chmod +x "$dir/bicep"
  fi
  run() { "$dir/bicep" build "$1" --stdout >/dev/null; "$dir/bicep" lint "$1"; }
fi

for f in "${files[@]}"; do
  echo "bicep build+lint: $f"
  run "$f"
done
echo "infra/email bicep OK"
