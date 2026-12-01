#!/bin/sh
set -eu

API_URL="${API_BASE_URL:-http://localhost:5000}"
DEPLOYMENT_MODE="${DEPLOYMENT_MODE:-SelfHosted}"
MARKETPLACE_ENABLED="${MARKETPLACE_ENABLED:-false}"
STOREFRONT_ENABLED="${STOREFRONT_ENABLED:-true}"
TAXES_ENABLED="${TAXES_ENABLED:-true}"
WITHDRAWAL_ENABLED="${WITHDRAWAL_REQUESTS_ENABLED:-false}"

cat <<EOF > /usr/share/nginx/html/appsettings.json
{
  "ApiBaseUrl": "${API_URL}",
  "Deployment": {
    "Mode": "${DEPLOYMENT_MODE}"
  },
  "Features": {
    "Marketplace": {
      "Enabled": ${MARKETPLACE_ENABLED}
    },
    "Storefront": {
      "Enabled": ${STOREFRONT_ENABLED}
    },
    "Taxes": {
      "Enabled": ${TAXES_ENABLED}
    },
    "WithdrawalRequests": {
      "Enabled": ${WITHDRAWAL_ENABLED}
    }
  }
}
EOF
