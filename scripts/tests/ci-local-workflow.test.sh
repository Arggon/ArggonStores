#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
workflow="$root/.github/workflows/ci-local.yml"

pass=0; fail=0
check() {
  if [ "$2" = "$3" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want '$2', got '$3'"; fi
}

check "workflow exists" 1 "$([ -f "$workflow" ] && echo 1 || echo 0)"
check "dispatch trigger present" 1 "$(grep -c '^  workflow_dispatch:' "$workflow")"
check "no pull_request or push trigger" 0 "$(grep -Ec '^  (pull_request|push):' "$workflow")"
check "single ci job" 1 "$(grep -c '^  ci:' "$workflow")"
check "no Azure deploy references" 0 "$(grep -Ec 'azure-pipelines|AzureCLI|environment: production' "$workflow")"
check "domain coverage threshold matches ci" 1 "$(grep -Fc '"ArggonStores.Domain": 0.70' "$workflow")"
check "application coverage threshold matches ci" 1 "$(grep -Fc '"ArggonStores.Application": 0.50' "$workflow")"
check "E2E is an opt-in input" 1 "$(grep -c '^      include_e2e:' "$workflow")"
check "E2E step is gated by the input" 1 "$(grep -Fc "if: \${{ inputs.include_e2e }}" "$workflow")"
check "runner is selectable by repository variable" 1 "$(grep -Fc "vars.CI_LOCAL_RUNNER" "$workflow")"

echo
echo "ci-local-workflow: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
