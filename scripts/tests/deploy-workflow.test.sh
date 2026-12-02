#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
workflow="$root/.github/workflows/deploy.yml"

pass=0; fail=0
check() {
  if [ "$2" = "$3" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want '$2', got '$3'"; fi
}
lines() { tr -d '\r' < "$workflow"; }
n() { lines | grep -cE -e "$1" || true; }
nf() { lines | grep -cF -e "$1" || true; }
after() { lines | awk -v key="$1" -v take="$2" '$0==key{for(i=0;i<take;i++){if((getline l)>0)print l}; exit}'; }

check "workflow exists" 1 "$([ -f "$workflow" ] && echo 1 || echo 0)"
check "only runs on demand" 1 "$(n '^  workflow_dispatch:$')"
check "never runs on push or pull request" 0 "$(n '^  (pull_request|push):')"
check "inputs stay within GitHub's limit of ten" 10 "$(n '^      [a-z_]+:$')"

check "deploy job uses the production environment" 1 "$(n '^    environment: production$')"
check "one deploy at a time" 1 "$(n '^  group: deploy-production$')"
check "a queued deploy is never cancelled" 1 "$(n '^  cancel-in-progress: false$')"
check "default permissions are read-only" "contents: read" "$(lines | awk '/^permissions:$/{getline; gsub(/^ +/,""); print; exit}')"
check "no write permission besides the OIDC token" 0 "$(n '^ +(packages|pull-requests|issues|deployments|contents): write$')"
check "the deploy job can mint OIDC tokens" 1 "$(n '^      id-token: write$')"
check "refuses any branch but master" 1 "$(nf 'refs/heads/master')"
check "refuses a traffic shift without a labeled rollout" 1 "$(nf 'api_traffic_shift only applies to api_revision_rollout=labeled')"
check "refuses migrate-only with a hand-applied acknowledgement" 1 "$(nf 'migrate-only applies the migrations itself; migrations_applied acknowledges migrations applied by hand')"
check "has a job timeout" 1 "$(n '^    timeout-minutes: [0-9]+$')"

check "mode defaults to a read-only run" 1 "$(after '      mode:' 9 | grep -c 'default: dry-run')"
check "rollout defaults to holding the new revision at zero" 1 "$(after '      api_revision_rollout:' 7 | grep -c 'default: labeled')"
check "mode is a closed set" 4 "$(after '      mode:' 7 | grep -cE '^          - (dry-run|prechecks-only|migrate-only|deploy)$')"
check "rollout is a closed set" 3 "$(after '      api_revision_rollout:' 7 | grep -cE '^          - (off|labeled|cutover)$')"
check "prechecks phase is a closed set" 5 "$(after '      prechecks_phase:' 7 | grep -cE '^          - (dayB|dayA|dayA-post|dayB-post|dayB-validate)$')"
check "validate stage is a closed set" 4 "$(after '      validate_stage:' 7 | grep -cE '^          - (notSet|dayB-preW3|dayB-postW3|dayC-run0)$')"
check "traffic shift is opt-in" 1 "$(after '      api_traffic_shift:' 3 | grep -c 'default: false')"
check "migrations applied is opt-in" 1 "$(after '      migrations_applied:' 3 | grep -c 'default: false')"

check "images are the immutable sha tag of the commit" 1 "$(nf 'tag="sha-$commit"')"
quotes="$(printf '\42\47')"
check "never deploys the latest tag" 0 "$(n "(tag|image)[:=] *[$quotes]?latest")"
check "verifies the image attestation before deploying" 1 "$(nf 'gh attestation verify')"
check "can read the attestations it verifies" 1 "$(n '^      attestations: read$')"
check "the provenance must come from release.yml at the deployed commit" 1 "$(nf 'externalParameters.workflow.path == ".github/workflows/release.yml"')"
check "the provenance commit is the deployed commit" 1 "$(nf '.digest.gitCommit] | index($commit) != null')"
check "resolves the image digest by tag" 1 "$(nf 'docker buildx imagetools inspect "$subject:$tag"')"
check "refuses a commit that is not on master" 1 "$(nf 'is not on master')"

check "logs in to Azure with a federated identity" 1 "$(n 'uses: azure/login@[0-9a-f]{40}$')"
check "never uses a client secret for Azure" 0 "$(n '^ +creds:')"
check "every action is pinned by sha" 0 "$(n 'uses: [^ ]+@v[0-9]')"
check "secrets reach the job only as environment variables" 0 "$(lines | grep 'secrets\.' | grep -vcE '^ +[A-Z_]+: \$\{\{ secrets\.[A-Z_]+ \}\}$' || true)"
check "the Data Protection key store is a repository variable" 1 "$(n '^      DATAPROTECTION_BLOB_URI: \$\{\{ vars\.DATAPROTECTION_BLOB_URI \}\}$')"
check "the key store reaches the deploy environment file" 1 "$(nf 'DATAPROTECTION_BLOB_URI EXPECTED_PENDING')"

check "all mutations go through deploy-local.sh" 1 "$(nf 'bash scripts/deploy/deploy-local.sh')"
check "no mutating Azure command in the workflow" 0 "$(n '^\s+az [a-z-]+ [a-z-]+ (update|set|create|delete|start|stop|deactivate)')"
check "no direct aspire, swa or deploy-prod in the workflow" 0 "$(n '^\s+(aspire deploy|swa deploy|bash scripts/deploy/deploy-prod\.sh)')"
check "the wrapper keeps the CI markers for masking" 1 "$(nf '--ci --allow-commit')"
check "modes that do not deploy carry no rollout settings" 1 "$(after '            deploy | dry-run)' 5 | grep -c 'API_REVISION_ROLLOUT=')"
check "the PostgreSQL client is present before the gates" 1 "$(n 'command -v psql >/dev/null')"
check "no command tracing" 0 "$(n 'set -[a-z]*x')"

echo
echo "deploy-workflow: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
