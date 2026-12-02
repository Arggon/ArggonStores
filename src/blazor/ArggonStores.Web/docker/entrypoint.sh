#!/bin/sh
set -eu

API_URL="${API_BASE_URL:-http://localhost:5000}"
API_ORIGIN="${API_ORIGIN:-$(printf '%s' "$API_URL" | sed -E 's#^(https?://[^/]+).*#\1#')}"
CSP_EXTRA_ORIGINS="${CSP_EXTRA_ORIGINS:-}"
DEPLOYMENT_MODE="${DEPLOYMENT_MODE:-SelfHosted}"
MARKETPLACE_ENABLED="${MARKETPLACE_ENABLED:-false}"
STOREFRONT_ENABLED="${STOREFRONT_ENABLED:-true}"
TAXES_ENABLED="${TAXES_ENABLED:-true}"
WITHDRAWAL_ENABLED="${WITHDRAWAL_REQUESTS_ENABLED:-false}"

for value in "$API_ORIGIN" "$CSP_EXTRA_ORIGINS"; do
    case "$value" in
        *'"'*|*';'*) echo "API_ORIGIN and CSP_EXTRA_ORIGINS may only list origins" >&2; exit 1 ;;
    esac
done
printf '%s' "$API_ORIGIN" | grep -Eq '^https?://[A-Za-z0-9.-]+(:[0-9]+)?$' || {
    echo "API_ORIGIN must be an origin such as https://api.example.com, without a path" >&2
    exit 1
}
CSP_UPGRADE_INSECURE=""
case "$API_ORIGIN" in https://*) CSP_UPGRADE_INSECURE=" upgrade-insecure-requests" ;; esac

config="{
  \"ApiBaseUrl\": \"${API_URL}\",
  \"Deployment\": {
    \"Mode\": \"${DEPLOYMENT_MODE}\"
  },
  \"Features\": {
    \"Marketplace\": {
      \"Enabled\": ${MARKETPLACE_ENABLED}
    },
    \"Storefront\": {
      \"Enabled\": ${STOREFRONT_ENABLED}
    },
    \"Taxes\": {
      \"Enabled\": ${TAXES_ENABLED}
    },
    \"WithdrawalRequests\": {
      \"Enabled\": ${WITHDRAWAL_ENABLED}
    }
  }
}"

html=/usr/share/nginx/html
printf '%s\n' "$config" > "$html/appsettings.json"
printf '%s\n' "$config" > "$html/appsettings.Production.json"
rm -f "$html/appsettings.json.br" "$html/appsettings.json.gz" \
    "$html/appsettings.Production.json.br" "$html/appsettings.Production.json.gz"

snippets=/etc/nginx/snippets/arggonstores
mkdir -p "$snippets"
export API_ORIGIN CSP_EXTRA_ORIGINS CSP_UPGRADE_INSECURE
vars='$API_ORIGIN $CSP_EXTRA_ORIGINS $CSP_UPGRADE_INSECURE'
envsubst "$vars" < /etc/nginx/arggonstores/default.conf.template > /etc/nginx/conf.d/default.conf
envsubst "$vars" < /etc/nginx/arggonstores/security.conf.template > "$snippets/security.conf"
cp /etc/nginx/arggonstores/cache.conf "$snippets/cache.conf"
