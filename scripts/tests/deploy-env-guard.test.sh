#!/usr/bin/env bash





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

. "$LIB"


eq "$(arggon_sanitize_optional_env '')" '' 'empty value stays empty'
eq "$(arggon_sanitize_optional_env '$(AZURE_CLIENT_ID)')" '' 'mapped macro literal is dropped'
eq "$(arggon_sanitize_optional_env '$(ANY_OTHER_VAR)')" '' 'any whole-value macro is dropped'
eq "$(arggon_sanitize_optional_env 'postgres-cl-arggonstores')" 'postgres-cl-arggonstores' 'real value survives'
eq "$(arggon_sanitize_optional_env 'literal $(not-a-macro) text')" 'literal $(not-a-macro) text' 'text around a macro is not mangled'


EMAIL_AZURE_CLIENT_ID='$(AZURE_CLIENT_ID)'
EMAIL_AZURE_CLIENT_ID="$(arggon_sanitize_optional_env "${EMAIL_AZURE_CLIENT_ID:-}")"
email_param=()
[ -z "$EMAIL_AZURE_CLIENT_ID" ] || email_param+=("$(arggon_optional_param azure_client_id "$EMAIL_AZURE_CLIENT_ID")")
if [ "${#email_param[@]}" -eq 0 ]; then ok 'unexpanded $(AZURE_CLIENT_ID) forwards no Parameters__*'; else ko 'unexpanded $(AZURE_CLIENT_ID) leaked a Parameters__* entry'; fi


param="$(arggon_optional_param azure_client_id '1a4765bd-16fc-46f9-a0a4-06cb751717fc')"
eq "$param" 'Parameters__azure_client_id=1a4765bd-16fc-46f9-a0a4-06cb751717fc' 'real client id forwards the parameter'
eq "$(arggon_optional_param azure_client_id '$(WHATEVER)')" '' 'unexpanded macro produces no parameter string'


grep -Fq 'lib/optional-env.sh' "$DEPLOY" && ok 'deploy-prod.sh sources the optional-env helper' || ko 'deploy-prod.sh does not source the helper'
for var in TAXES_ENABLED EMAIL_PROVIDER EMAIL_ACS_ENDPOINT EMAIL_FROM_ADDRESS EMAIL_FROM_DISPLAY_NAME \
           EMAIL_AZURE_CLIENT_ID BILLING_ACUSE_EMAIL_DELIVERY_ENABLED BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED; do
  if grep -Fq "${var}=\"\$(arggon_sanitize_optional_env" "$DEPLOY"; then ok "$var is sanitized"; else ko "$var is not sanitized"; fi
done

for literal in "'\$(EMAIL_AZURE_CLIENT_ID)'" "'\$(BILLING_ACUSE_EMAIL_DELIVERY_ENABLED)'" "'\$(BILLING_CONSTANCIA_EMAIL_DELIVERY_ENABLED)'"; do
  if grep -Fq "case \"\${EMAIL_AZURE_CLIENT_ID:-}\" in \"\"|" "$DEPLOY"; then :; fi
done
if grep -Fq "\"\"|'\$(EMAIL_AZURE_CLIENT_ID)'" "$DEPLOY"; then ko 'old exact-literal EMAIL_AZURE_CLIENT_ID branch still present'; else ok 'old exact-literal EMAIL_AZURE_CLIENT_ID branch removed'; fi




for key in email_provider email_acs_endpoint email_from_address email_from_display_name azure_client_id \
           billing_acuse_email_delivery_enabled billing_constancia_email_delivery_enabled; do
  if grep -Fq "Parameters__${key}=" "$DEPLOY"; then ok "literal Parameters__${key}= kept for the publish parser"; else ko "literal Parameters__${key}= missing (publish parser would break)"; fi
done

echo "deploy-env-guard harness: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
