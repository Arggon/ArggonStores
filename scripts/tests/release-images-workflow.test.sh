#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
workflow="$root/.github/workflows/release.yml"

pass=0; fail=0
check() {
  if [ "$2" = "$3" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want '$2', got '$3'"; fi
}
count() { grep -c -- "$1" "$workflow" || true; }

check "workflow exists" 1 "$([ -f "$workflow" ] && echo 1 || echo 0)"
check "runs on every push to master" 1 "$(grep -A3 '^  push:' "$workflow" | tr -d '\r' | grep -c '      - master$' || true)"
check "runs on release tags" 1 "$(grep -Fc '      - "v*.*.*"' "$workflow")"
check "can be dispatched by hand" 1 "$(grep -c '^  workflow_dispatch:' "$workflow")"

check "every build gets an immutable full-sha tag" 1 "$(grep -Fc 'type=sha,prefix=sha-,format=long' "$workflow")"
check "semver tags only on release tags" 2 "$(grep -Ec "type=semver,.*enable=\\\$\{\{ startsWith\(github.ref, 'refs/tags/v'\) \}\}" "$workflow")"
check "latest only on release tags" 1 "$(grep -Ec "type=raw,value=latest,enable=\\\$\{\{ startsWith\(github.ref, 'refs/tags/v'\) \}\}" "$workflow")"
check "latest is never published from a branch" 0 "$(count 'is_default_branch')"

for image in api web db-scripts backup; do
  check "image arggonstores-$image is built" 1 "$(grep -Fc "image: arggonstores-$image" "$workflow")"
done
check "db-scripts has a Dockerfile" 1 "$([ -f "$root/scripts/ArggonStores.DbScripts/Dockerfile" ] && echo 1 || echo 0)"
check "db-scripts Dockerfile is referenced" 1 "$(grep -Fc 'dockerfile: scripts/ArggonStores.DbScripts/Dockerfile' "$workflow")"
check "backup has a Dockerfile" 1 "$([ -f "$root/compose/production/backup.Dockerfile" ] && echo 1 || echo 0)"
check "backup Dockerfile is referenced" 1 "$(grep -Fc 'dockerfile: compose/production/backup.Dockerfile' "$workflow")"

check "images are multi-arch" 1 "$(grep -Fc 'platforms: linux/amd64,linux/arm64' "$workflow")"
check "images carry an SBOM" 1 "$(grep -Ec '^\s+sbom: true' "$workflow")"
check "images carry provenance" 1 "$(grep -Ec '^\s+provenance: true' "$workflow")"
check "images are attested" 1 "$(grep -c 'actions/attest-build-provenance@' "$workflow")"
check "every action is pinned by sha" 0 "$(grep -Ec 'uses: [^ ]+@v[0-9]' "$workflow")"

echo
echo "release-images-workflow: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
