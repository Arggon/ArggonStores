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
lines() { tr -d '\r' < "$workflow"; }
step_of() {
  lines | awk -v pat="$1" '
    /^      - / { if (in_step && match_found) exit; buf = $0 "\n"; in_step = 1; match_found = ($0 ~ pat); next }
    in_step { buf = buf $0 "\n"; if ($0 ~ pat) match_found = 1 }
    END { if (in_step && match_found) printf "%s", buf }
  '
}
non_dry_run="\${{ !(github.event_name == 'workflow_dispatch' && inputs.dry_run) }}"

check "workflow exists" 1 "$([ -f "$workflow" ] && echo 1 || echo 0)"
check "runs on every push to master" 1 "$(grep -A3 '^  push:' "$workflow" | tr -d '\r' | grep -c '      - master$' || true)"
check "runs on release tags" 1 "$(grep -Fc '      - "v*.*.*"' "$workflow")"
check "can be dispatched by hand" 1 "$(grep -c '^  workflow_dispatch:' "$workflow")"
dry_run_input="$(lines | awk '/^  workflow_dispatch:/{ wd = 1; next } wd && /^[^ ]/{ exit } wd && /^      dry_run:/{ on = 1; next } on && /^      [a-z_]+:/{ exit } on{ print }')"
check "dry_run input is a boolean" 1 "$(printf '%s\n' "$dry_run_input" | grep -cE '^\s+type: boolean$' || true)"
check "dry_run input is optional" 1 "$(printf '%s\n' "$dry_run_input" | grep -cE '^\s+required: false$' || true)"
check "dry_run input defaults to false" 1 "$(printf '%s\n' "$dry_run_input" | grep -cE '^\s+default: false$' || true)"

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

login_step="$(step_of 'docker/login-action@')"
meta_step="$(step_of 'docker/metadata-action@')"
build_step="$(step_of 'docker/build-push-action@')"
attest_step="$(step_of 'actions/attest-build-provenance@')"
check "images are multi-arch" 1 "$(grep -Fc 'platforms: linux/amd64,linux/arm64' "$workflow")"
check "docker login is skipped on dry run" 1 "$(printf '%s\n' "$login_step" | grep -cF "if: $non_dry_run" || true)"
check "metadata still runs on dry run" 0 "$(printf '%s\n' "$meta_step" | grep -cF 'dry_run' || true)"
check "build step always runs on dry run" 0 "$(printf '%s\n' "$build_step" | grep -cE '^\s+if:' || true)"
check "push is disabled on dry run" 1 "$(printf '%s\n' "$build_step" | grep -cF "push: $non_dry_run" || true)"
check "images carry an SBOM when pushed" 1 "$(printf '%s\n' "$build_step" | grep -cF "sbom: $non_dry_run" || true)"
check "images carry provenance when pushed" 1 "$(printf '%s\n' "$build_step" | grep -cF "provenance: $non_dry_run" || true)"
check "images are attested" 1 "$(grep -c 'actions/attest-build-provenance@' "$workflow")"
check "attestation is skipped on dry run" 1 "$(printf '%s\n' "$attest_step" | grep -cF "if: $non_dry_run" || true)"
check "every action is pinned by sha" 0 "$(grep -Ec 'uses: [^ ]+@v[0-9]' "$workflow")"

echo
echo "release-images-workflow: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
