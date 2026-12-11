#!/usr/bin/env bash
set -euo pipefail
set +x

self="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
example="${APP_ENV_EXAMPLE:-$self/../../compose/production/app.env.example}"

usage() {
  cat >&2 <<'USAGE'
usage: app-env.sh [<commit>] > app.env
       writes the API settings of the stack from the environment of the release run
USAGE
  exit 2
}

die() { echo "app-env: $*" >&2; exit 1; }

[ "$#" -le 1 ] || usage
[ -r "$example" ] || die "$example was not found"

required=(JWT_SECRET MERCADOPAGO_CLIENT_ID MERCADOPAGO_CLIENT_SECRET MERCADOPAGO_APPLICATION_ACCESS_TOKEN
  MERCADOPAGO_PLATFORM_ACCESS_TOKEN MERCADOPAGO_WEBHOOK_SECRET PLATFORM_MERCADOPAGO_WEBHOOK_SECRET
  ADMIN_USERNAME ADMIN_PASSWORD ADMIN_ROLE)
optional=(MERCADOPAGO_REDIRECT_URI TAXES_ENABLED PUBLIC_ORIGIN PUBLIC_API_ORIGIN STAGED_ORIGIN EMAIL_PROVIDER
  EMAIL_FROM_ADDRESS EMAIL_FROM_DISPLAY_NAME EMAIL_SMTP_HOST EMAIL_SMTP_PORT EMAIL_SMTP_USERNAME EMAIL_SMTP_PASSWORD)
for key in "${required[@]}"; do
  [ -n "${!key:-}" ] || die "$key is not set"
done
for key in "${required[@]}" "${optional[@]}"; do
  case "${!key:-}" in *[![:print:]]*) die "$key has non-printable characters" ;; esac
done
[ "${#JWT_SECRET}" -ge 32 ] || die "JWT_SECRET is shorter than 32 characters"
for key in MERCADOPAGO_REDIRECT_URI PUBLIC_ORIGIN PUBLIC_API_ORIGIN STAGED_ORIGIN; do
  case "${!key:-}" in "" | https://*) ;; *) die "$key must be an https origin" ;; esac
done
case "${PUBLIC_API_ORIGIN:-https://api.arggonstores.com}" in *localhost*) die "PUBLIC_API_ORIGIN contains 'localhost'" ;; esac
case "${TAXES_ENABLED:-}" in
  "" | true | false) ;;
  True | TRUE) TAXES_ENABLED=true ;;
  False | FALSE) TAXES_ENABLED=false ;;
  *) die "TAXES_ENABLED must be true or false" ;;
esac
case "${EMAIL_PROVIDER:-Off}" in
  Off | Smtp) ;;
  *) die "EMAIL_PROVIDER is 'Off' or 'Smtp'; the Azure communication services transport is not part of this deployment" ;;
esac
commit="${1:-}"
[ -z "$commit" ] || printf '%s' "$commit" | grep -Eq '^[0-9a-f]{40}$' || die "the commit must be the full sha of a commit"

umask 077
file="$(mktemp)"
trap 'rm -f "$file" "$file.next"' EXIT
tr -d '\r' < "$example" > "$file"

set_key() {
  APPENV_VALUE="$2" awk -v key="$1" 'index($0, key "=") == 1 { print key "=" ENVIRON["APPENV_VALUE"]; found = 1; next } { print } END { if (!found) print key "=" ENVIRON["APPENV_VALUE"] }' "$file" > "$file.next"
  mv "$file.next" "$file"
}

rebase_key() {
  APPENV_FROM="$2" APPENV_TO="$3" awk -v key="$1" 'index($0, key "=") == 1 { value = substr($0, length(key) + 2); from = ENVIRON["APPENV_FROM"]; if (index(value, from) == 1) value = ENVIRON["APPENV_TO"] substr(value, length(from) + 1); print key "=" value; next } { print }' "$file" > "$file.next"
  mv "$file.next" "$file"
}

api_origin=https://api.arggonstores.com
set_key Jwt__Secret "$JWT_SECRET"
set_key MercadoPagoApplication__ClientId "$MERCADOPAGO_CLIENT_ID"
set_key MercadoPagoApplication__ClientSecret "$MERCADOPAGO_CLIENT_SECRET"
set_key MercadoPagoApplication__AccessToken "$MERCADOPAGO_APPLICATION_ACCESS_TOKEN"
set_key PlatformMercadoPago__AccessToken "$MERCADOPAGO_PLATFORM_ACCESS_TOKEN"
set_key PlatformMercadoPago__WebhookSecret "$PLATFORM_MERCADOPAGO_WEBHOOK_SECRET"
set_key PosSettings__MercadoPago__WebhookSecret "$MERCADOPAGO_WEBHOOK_SECRET"
set_key SEED_DEFAULT_USERNAME "$ADMIN_USERNAME"
set_key SEED_DEFAULT_PASSWORD "$ADMIN_PASSWORD"
set_key SEED_DEFAULT_ROLE "$ADMIN_ROLE"
[ -z "${TAXES_ENABLED:-}" ] || set_key Features__Taxes__Enabled "$TAXES_ENABLED"
if [ -n "${PUBLIC_API_ORIGIN:-}" ]; then
  api_origin="$PUBLIC_API_ORIGIN"
  set_key ARGGONSTORES_API_BASE_URL "$api_origin"
  [ -n "${MERCADOPAGO_REDIRECT_URI:-}" ] || MERCADOPAGO_REDIRECT_URI="$api_origin/api/stores/settings/mercadopago/oauth/callback"
fi
[ -z "${MERCADOPAGO_REDIRECT_URI:-}" ] || set_key MercadoPagoApplication__RedirectUri "$MERCADOPAGO_REDIRECT_URI"
if [ -n "${PUBLIC_ORIGIN:-}" ]; then
  for key in Cors__AllowedOrigins__0 Billing__PublicAppBaseUrl PosSettings__StorefrontBaseUrl MercadoPagoApplication__OAuthFailureRedirectUri MercadoPagoApplication__OAuthSuccessRedirectUri; do
    rebase_key "$key" https://arggonstores.com "$PUBLIC_ORIGIN"
  done
fi
[ -z "${STAGED_ORIGIN:-}" ] || rebase_key Cors__AllowedOrigins__1 https://rel.arggonstores.com "$STAGED_ORIGIN"
[ -z "${EMAIL_PROVIDER:-}" ] || set_key Email__Provider "$EMAIL_PROVIDER"
[ -z "${EMAIL_FROM_ADDRESS:-}" ] || set_key Email__FromAddress "$EMAIL_FROM_ADDRESS"
[ -z "${EMAIL_FROM_DISPLAY_NAME:-}" ] || set_key Email__FromDisplayName "$EMAIL_FROM_DISPLAY_NAME"
[ -z "${EMAIL_SMTP_HOST:-}" ] || set_key Email__Smtp__Host "$EMAIL_SMTP_HOST"
[ -z "${EMAIL_SMTP_PORT:-}" ] || set_key Email__Smtp__Port "$EMAIL_SMTP_PORT"
[ -z "${EMAIL_SMTP_USERNAME:-}" ] || set_key Email__Smtp__Username "$EMAIL_SMTP_USERNAME"
[ -z "${EMAIL_SMTP_PASSWORD:-}" ] || set_key Email__Smtp__Password "$EMAIL_SMTP_PASSWORD"
[ -z "${EMAIL_SMTP_USERNAME:-}" ] || set_key Email__Smtp__UseStartTls true
[ -z "$commit" ] || set_key ARGGON_RELEASE_COMMIT "$commit"

blank="$(tr -d '\r' < "$example" | sed -n -E 's/^([A-Za-z0-9_]+)=$/\1/p' | sed '/^ARGGON_RELEASE_COMMIT$/d' | paste -sd'|' -)"
[ -n "$blank" ] || die "no setting of the example is blank, so nothing tells which values the release must bring"
still="$(grep -E "^($blank)=$" "$file" | sed -E 's/=$//' | paste -sd' ' - || true)"
[ -z "$still" ] || die "a setting the example leaves blank is still blank: $still"
cat "$file"
