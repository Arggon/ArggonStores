#!/usr/bin/env bash
# Hermetic harness for the optional-env guard (task-deploy-env-guard-unexpanded-values).
# ADO leaves an undefined variable-group variable as the literal "$(NAME)", and the pipeline maps
# EMAIL_AZURE_CLIENT_ID from $(AZURE_CLIENT_ID): forwarding either literal to `aspire deploy`
# persists it into the Container App env and broke the API managed-identity Postgres auth in
# deploy run 1651 (ADR-0013, 2026-11-12). Pure bash: sources the helper and greps the script.
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
LIB="$ROOT/scripts/deploy/lib/optional-env.sh"
DEPLOY="$ROOT/scripts/deploy/deploy-prod.sh"
pass=0; fail=0
ok() { echo "ok   $1"; pass=$((pass + 1)); }
ko() { echo "FAIL $1"; fail=$((fail + 1)); }
eq() { if [ "$1" = "$2" ]; then ok "$3"; else ko "$3 (got '$1', want '$2')"; fi; }

[ -r "$LIB" ] || { echo "missing $LIB" >&2; exit 1; }
[ -r "$DEPLOY" ] || { echo "missing $DEPLOY" >&2; exit 1; }
# shellcheck source=../deploy/lib/optional-env.sh
. "$LIB"

# sanitizer
eq "$(arggon_sanitize_optional_env '')" '' 'empty value stays empty'
eq "$(arggon_sanitize_optional_env '$(AZURE_CLIENT_ID)')" '' 'mapped macro literal is dropped'
eq "$(arggon_sanitize_optional_env '$(ANY_OTHER_VAR)')" '' 'any whole-value macro is dropped'
eq "$(arggon_sanitize_optional_env 'postgres-cl-arggonstores')" 'postgres-cl-arggonstores' 'real value survives'
eq "$(arggon_sanitize_optional_env 'literal $(not-a-macro) text')" 'literal $(not-a-macro) text' 'text around a macro is not mangled'

# forwarding simulation: the exact incident shape must add no Parameters__* entry
EMAIL_AZURE_CLIENT_ID='$(AZURE_CLIENT_ID)'
EMAIL_AZURE_CLIENT_ID="$(arggon_sanitize_optional_env "${EMAIL_AZURE_CLIENT_ID:-}")"
email_param=()
[ -z "$EMAIL_AZURE_CLIENT_ID" ] || email_param+=("$(arggon_optional_param azure_client_id "$EMAIL_AZURE_CLIENT_ID")")
if [ "${#email_param[@]}" -eq 0 ]; then ok 'unexpanded $(AZURE_CLIENT_ID) forwards no Parameters__*'; else ko 'unexpanded $(AZURE_CLIENT_ID) leaked a Parameters__* entry'; fi

# a real client id still forwards exactly the expected parameter
param="$(arggon_optional_param azure_client_id '1a4765bd-16fc-46f9-a0a4-06cb751717fc')"
eq "$param" 'Parameters__azure_client_id=1a4765bd-16fc-46f9-a0a4-06cb751717fc' 'real client id forwards the parameter'
eq "$(arggon_optional_param azure_client_id '$(WHATEVER)')" '' 'unexpanded macro produces no parameter string'

# static wiring: deploy-prod.sh sources the helper and sanitizes every forwarded optional value
grep -Fq 'lib/optional-env.sh' "$DEPLOY" && ok 'deploy-prod.sh sources the optional-env helper' || ko 'deploy-prod.sh does not source the helper'
for var in TAXES_ENABLED EMAIL_PROVIDER EMAIL_ACS_ENDPOINT EMAIL_FROM_ADDRESS EMAIL_FROM_DISPLAY_NAME \
           EMAIL_AZURE_CLIENT_ID BILLING_ACUSE_EMAIL_DELIVERY_ENABLED BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED; do
  if grep -Fq "${var}=\"\$(arggon_sanitize_optional_env" "$DEPLOY"; then ok "$var is sanitized"; else ko "$var is not sanitized"; fi
done
# the exact-literal branches this guard replaces must be gone
for literal in "'\$(EMAIL_AZURE_CLIENT_ID)'" "'\$(BILLING_ACUSE_EMAIL_DELIVERY_ENABLED)'" "'\$(BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED)'"; do
  if grep -Fq "case \"\${EMAIL_AZURE_CLIENT_ID:-}\" in \"\"|" "$DEPLOY"; then :; fi
done
if grep -Fq "\"\"|'\$(EMAIL_AZURE_CLIENT_ID)'" "$DEPLOY"; then ko 'old exact-literal EMAIL_AZURE_CLIENT_ID branch still present'; else ok 'old exact-literal EMAIL_AZURE_CLIENT_ID branch removed'; fi

# Parser contract: AppHostPublishAutoMigrateTests reads the literal `Parameters__<key>=$<VAR>` lines
# from deploy-prod.sh to replay prod parameters; building them through a helper hides the keys and
# broke the E2E publish tests (bug-publish-param-literal-contract, 2026-11-12).
for key in email_provider email_acs_endpoint email_from_address email_from_display_name azure_client_id \
           billing_acuse_email_delivery_enabled billing_constancia_email_delivery_enabled; do
  if grep -Fq "Parameters__${key}=" "$DEPLOY"; then ok "literal Parameters__${key}= kept for the publish parser"; else ko "literal Parameters__${key}= missing (publish parser would break)"; fi
done

echo "deploy-env-guard harness: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
