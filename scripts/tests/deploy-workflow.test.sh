#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
deploy="$root/.github/workflows/deploy.yml"
provision="$root/.github/workflows/provision.yml"
release="$root/scripts/deploy/release.sh"

pass=0; fail=0
check() {
  if [ "$2" = "$3" ]; then pass=$((pass + 1)); echo "ok   $1"
  else fail=$((fail + 1)); echo "FAIL $1: want '$2', got '$3'"; fi
}
lines() { tr -d '\r' < "$1"; }
n() { lines "$1" | grep -cE -e "$2" || true; }
nf() { lines "$1" | grep -cF -e "$2" || true; }
line_of() { printf '%s\n' "$1" | grep -nF -e "$2" | head -n 1 | cut -d: -f1; }
job() { lines "$1" | awk -v header="  $2:" '$0 == header { on = 1; next } on && /^  [a-z]+:$/ { exit } on { print }'; }
ordered() { if [ -n "$1" ] && [ -n "$2" ] && [ "$1" -lt "$2" ]; then echo 1; else echo 0; fi; }
options_of() { lines "$1" | awk -v input="      $2:" '$0 == input { on = 1; next } on && /^      [a-z_]+:$/ { exit } on && /^          - /{ sub(/^ +- /, ""); print }'; }
step_if() { printf '%s\n' "$1" | awk -v text="$2" 'index($0, text) { print (condition == "" ? "none" : condition); exit } /^        if:/ { condition = $0 } /^      - name:/ { condition = "" }'; }

quote="$(printf '\42\47')"
secrets_line='^ +[A-Z_]+: \$\{\{ secrets\.[A-Z_]+ \}\}$'
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

echo "== deploy.yml"
check "workflow exists" 1 "$([ -f "$deploy" ] && echo 1 || echo 0)"
check "only runs on demand" 1 "$(n "$deploy" '^  workflow_dispatch:$')"
check "never runs on push or pull request" 0 "$(n "$deploy" '^  (pull_request|push):')"
check "inputs stay within GitHub's limit of ten" 1 "$(count="$(n "$deploy" '^      [a-z_]+:$')"; [ "$count" -le 10 ] && echo 1 || echo 0)";
check "mode is a closed set" "dry-run release rollback" "$(options_of "$deploy" mode | paste -sd' ' -)"
check "mode defaults to a read-only run" 1 "$(lines "$deploy" | awk '/^      mode:/{ on = 1; next } on && /^      [a-z_]+:$/{ exit } on && /default:/{ print }' | grep -c 'default: dry-run')"
check "the rollback colour is a closed set" "auto blue green" "$(options_of "$deploy" rollback_colour | paste -sd' ' -)"

check "every job that reaches the host uses the production environment" 3 "$(n "$deploy" '^    environment: production$')"
check "deploys never overlap" 1 "$(n "$deploy" '^  group: production-host$')";
check "a queued deploy is never cancelled" 1 "$(n "$deploy" '^  cancel-in-progress: false$')"
check "default permissions are read-only" "contents: read" "$(lines "$deploy" | awk '/^permissions:$/{ getline; gsub(/^ +/, ""); print; exit }')"
check "no job mints OIDC tokens" 0 "$(n "$deploy" 'id-token')"
check "no write permission anywhere" 0 "$(n "$deploy" '^ +(packages|pull-requests|issues|deployments|contents|attestations): write$')"
check "the job that verifies the images can read the attestations" 1 "$(job "$deploy" stage | grep -cE '^ +attestations: read$')"
check "no other job asks for anything but the repository" "contents: read contents: read" "$({ job "$deploy" cutover; job "$deploy" rollback; } | grep -E '^ +[a-z-]+: (read|write)$' | sed 's/^ *//' | paste -sd' ' -)"
check "every job refuses any branch but master" 3 "$(nf "$deploy" 'This workflow only runs on master')"
check "a cutover only follows a stage" 1 "$(job "$deploy" cutover | grep -cE '^    needs: stage$')"
check "the cutover only exists for a release" 1 "$(job "$deploy" cutover | grep -cE "^    if: inputs.mode == 'release'$")"
check "the rollback only exists for a rollback" 1 "$(job "$deploy" rollback | grep -cE "^    if: inputs.mode == 'rollback'$")"
check "the stage runs for the other modes" 1 "$(job "$deploy" stage | grep -cE "^    if: inputs.mode != 'rollback'$")"
check "every job has a timeout" "1 1 1" "$(for j in stage cutover rollback; do job "$deploy" "$j" | grep -cE '^    timeout-minutes: [0-9]+$' || true; done | paste -sd' ' -)"

stage="$(job "$deploy" stage)"
cutover="$(job "$deploy" cutover)"
rollback="$(job "$deploy" rollback)"
check "refuses half-given expectations" 1 "$(printf '%s\n' "$stage" | grep -cF 'expected_pending and expected_last_applied must be given together')"
check "never deploys the latest tag" 0 "$(n "$deploy" "(tag|image)[:=] *[$quote]?latest")"
check "the commit must be on master" 1 "$(printf '%s\n' "$stage" | grep -cF 'is not on master')"
check "the images are verified by digest with their provenance" 1 "$(printf '%s\n' "$stage" | grep -cF 'release.sh verify-images "$commit"')"
check "the API settings are built by app-env.sh and travel through stdin" 1 "$(printf '%s\n' "$stage" | grep -cF 'bash scripts/deploy/app-env.sh "$commit" | bash scripts/deploy/release.sh app-env')"
check "the API settings are only written for a release" "        if: inputs.mode == 'release'" "$(step_if "$stage" 'bash scripts/deploy/app-env.sh "$commit"')"
check "the stage deploys the four images it verified" 1 "$(printf '%s\n' "$stage" | grep -cF 'args=(--api "$API" --web "$WEB" --dbscripts "$DB_SCRIPTS" --backup "$BACKUP")')"
check "the expectations reach the stage" 1 "$(printf '%s\n' "$stage" | grep -cF 'args+=(--expect-pending "$EXPECTED_PENDING" --expect-last-applied "$EXPECTED_LAST_APPLIED")')"
check "the stage only runs for a release" "        if: inputs.mode == 'release'" "$(step_if "$stage" 'release.sh remote stage')"
check "the staged hosts are smoked after the stage" 1 "$(ordered "$(line_of "$stage" 'release.sh remote stage')" "$(line_of "$stage" 'release.sh smoke staged')")"
check "the seed only runs for a release that asks for it" "        if: inputs.mode == 'release' && inputs.seed" "$(step_if "$stage" 'release.sh remote seed')"
check "the seed runs between the stage and the smoke" "1 1" "$(echo "$(ordered "$(line_of "$stage" 'release.sh remote stage')" "$(line_of "$stage" 'release.sh remote seed')") $(ordered "$(line_of "$stage" 'release.sh remote seed')" "$(line_of "$stage" 'release.sh smoke staged')")")"
check "the smoke of the staged hosts only runs for a release" "        if: inputs.mode == 'release'" "$(step_if "$stage" 'release.sh smoke staged')"
check "a release that fails is discarded" "        if: failure() && inputs.mode == 'release'" "$(step_if "$stage" 'release.sh remote discard')"
check "the discard runs after the smoke of the staged hosts" 1 "$(ordered "$(line_of "$stage" 'release.sh smoke staged')" "$(line_of "$stage" 'release.sh remote discard')")"
check "a discard that fails does not hide the failure that caused it" 1 "$(printf '%s\n' "$stage" | grep -cF 'if out="$(bash scripts/deploy/release.sh remote discard 2>&1)"; then')"
check "a rollback never promotes a staged colour" 1 "$(nf "$deploy" 'a colour that is only staged is never promoted')"
check "a dry run stops at the plan" "        if: inputs.mode == 'dry-run'" "$(step_if "$stage" 'release.sh dry-run')"
check "a dry run never switches current" "        if: inputs.mode == 'release'" "$(step_if "$stage" 'release.sh ship')"
check "a dry run reports the migrations the release must expect" 1 "$(printf '%s\n' "$stage" | grep -cF "grep -E '^stack: (last-applied|expect|the schema)' \"\$RUNNER_TEMP/dry-run.log\"")"
check "the ssh port of the host comes from the environment" 1 "$(n "$deploy" '^  DEPLOY_SSH_PORT: \$\{\{ vars\.DEPLOY_SSH_PORT \}\}$')"
check "a missing deploy key stops the stage before anything reaches the host" 1 "$(printf '%s\n' "$stage" | grep -cF 'DEPLOY_SSH_KEY is not set on the production environment')"
check "a missing known hosts entry stops the stage" 1 "$(printf '%s\n' "$stage" | grep -cF 'DEPLOY_KNOWN_HOSTS is not set on the production environment')"
check "the order is verify, ship, settings, stage, smoke" "1 1 1 1" "$(v=$(line_of "$stage" 'release.sh verify-images'); s=$(line_of "$stage" 'release.sh ship'); a=$(line_of "$stage" 'release.sh app-env'); t=$(line_of "$stage" 'remote stage'); k=$(line_of "$stage" 'smoke staged'); echo "$(ordered "$v" "$s") $(ordered "$s" "$a") $(ordered "$a" "$t") $(ordered "$t" "$k")")"

for name in stage cutover rollback; do
  block="$(job "$deploy" "$name")"
  check "$name writes the deploy key under a private umask" 1 "$(printf '%s\n' "$block" | awk '/umask 077$/{ private = 1 } /> "\$RUNNER_TEMP\/deploy_key"$/{ if (private) ok = 1 } END { print (ok ? 1 : 0) }')"
  check "$name never puts a secret on a command line" 0 "$(printf '%s\n' "$block" | grep -cE '(ssh|release.sh|app-env.sh).*\$(DEPLOY_SSH_KEY|JWT_SECRET|ADMIN_PASSWORD|MERCADOPAGO_[A-Z_]+|PLATFORM_MERCADOPAGO_WEBHOOK_SECRET|EMAIL_SMTP_PASSWORD)')"
done

check "the cutover runs under a poller" 1 "$(printf '%s\n' "$cutover" | grep -cF "trap 'bash scripts/deploy/release.sh poll-stop \"\$RUNNER_TEMP/poll.log\"' EXIT")"
check "the poller starts before the cutover" 1 "$(ordered "$(line_of "$cutover" 'release.sh poll-start')" "$(line_of "$cutover" 'release.sh remote cutover')")"
check "the live hosts are smoked after the cutover" 1 "$(ordered "$(line_of "$cutover" 'release.sh remote cutover')" "$(line_of "$cutover" 'release.sh smoke live')")"
check "the cutover never touches the schema" 0 "$(printf '%s\n' "$cutover" | grep -c 'migrate')"
check "the cutover uses the tooling of the staged commit" 1 "$(printf '%s\n' "$cutover" | grep -cF 'ref: ${{ inputs.commit || github.sha }}')"
check "the rollback runs under a poller" 1 "$(printf '%s\n' "$rollback" | grep -cF "trap 'bash scripts/deploy/release.sh poll-stop \"\$RUNNER_TEMP/poll.log\"' EXIT")"
check "the rollback goes through stack.sh" 1 "$(printf '%s\n' "$rollback" | grep -cF 'release.sh remote rollback')"
check "the rollback never touches the schema" 0 "$(printf '%s\n' "$rollback" | grep -c 'migrate')"
check "the rollback only passes a colour" 1 "$(printf '%s\n' "$rollback" | grep -cF '[ "$ROLLBACK_COLOUR" = auto ] || args+=("$ROLLBACK_COLOUR")')"

check "every action is pinned by sha" 0 "$(n "$deploy" 'uses: [^ ]+@v[0-9]')"
check "the only action is the pinned checkout" 3 "$(n "$deploy" 'uses: actions/checkout@11d5960a326750d5838078e36cf38b85af677262$')"
check "secrets reach the jobs only as environment variables" 0 "$(lines "$deploy" | grep 'secrets\.' | grep -vcE "$secrets_line" || true)"
check "the deploy key is a secret of the environment" 1 "$(n "$deploy" '^  DEPLOY_SSH_KEY: \$\{\{ secrets\.DEPLOY_SSH_KEY \}\}$')"
check "the token of the Mercado Pago application is a secret of the environment" 1 "$(n "$deploy" '^  MERCADOPAGO_APPLICATION_ACCESS_TOKEN: \$\{\{ secrets\.MERCADOPAGO_APPLICATION_ACCESS_TOKEN \}\}$')"
check "the webhook secret of the platform is a secret of the environment" 1 "$(n "$deploy" '^  PLATFORM_MERCADOPAGO_WEBHOOK_SECRET: \$\{\{ secrets\.PLATFORM_MERCADOPAGO_WEBHOOK_SECRET \}\}$')"
check "no Azure command or login" 0 "$(( $(n "$deploy" '^ +az ') + $(n "$deploy" 'azure/login') ))"
check "no command tracing" 0 "$(n "$deploy" 'set -[a-z]*x')"
check "no yaml comment" 0 "$(n "$deploy" '^ *# ')"

echo "== the provenance check lives in release.sh"
check "release.sh verifies the attestation" 1 "$(grep -cF '"$GH" attestation verify' "$release" || true)"
check "the provenance must come from release.yml at the deployed commit" 1 "$(grep -cF 'externalParameters.workflow.path == ".github/workflows/release.yml"' "$release" || true)"
check "the provenance commit is the deployed commit" 1 "$(grep -cF '.digest.gitCommit] | index($commit) != null' "$release" || true)"
check "release.sh resolves the image digest by the sha tag of the commit" 1 "$(grep -cF ':sha-$commit" --format' "$release" || true)"
check "release.sh keeps current alone for a dry run" 1 "$(grep -cF 'ship "$commit" keep' "$release" || true)"
check "the dry run lists the migrations with the tooling of the commit" 1 "$(grep -cF "bash '\$DEPLOY_STACK_DIR/releases/\$commit/stack.sh' pending --dbscripts" "$release" || true)"

echo "== provision.yml"
check "workflow exists" 1 "$([ -f "$provision" ] && echo 1 || echo 0)"
check "only runs on demand" 1 "$(n "$provision" '^  workflow_dispatch:$')"
check "never runs on push or pull request" 0 "$(n "$provision" '^  (pull_request|push):')"
check "uses the production environment" 1 "$(n "$provision" '^    environment: production$')"
check "provisioning never overlaps with a deploy or another provisioning" 1 "$(n "$provision" '^  group: production-host$')"
check "the tooling directory is created with sudo when the provisioning user is not root" 1 "$(nf "$provision" 'set -- sudo -n')"
check "the host is reached with the key of the deploy user, never with the provisioning key" 2 "$(nf "$provision" '-i "$DEPLOY_SSH_KEY_FILE"')"
check "default permissions are read-only" "contents: read" "$(lines "$provision" | awk '/^permissions:$/{ getline; gsub(/^ +/, ""); print; exit }')"
check "refuses any branch but master" 1 "$(nf "$provision" 'This workflow only runs on master')"
check "every action is pinned by sha" 0 "$(n "$provision" 'uses: [^ ]+@v[0-9]')"
check "secrets reach the job only as environment variables" 0 "$(lines "$provision" | grep 'secrets\.' | grep -vcE "$secrets_line" || true)"
check "prepares the host with provision-host.sh" 2 "$(nf "$provision" 'scripts/deploy/provision-host.sh')"
check "never asks sudo for a password" 0 "$(( $(nf "$provision" 'sudo -S') + $(nf "$provision" 'sudo -p') ))"
check "sudo is used without a prompt" 1 "$(nf "$provision" 'sudo -n env')"
check "refuses a host name with shell characters" 1 "$(nf "$provision" 'host is not a host name')"
check "refuses a missing public key of the deploy user" 1 "$(nf "$provision" 'DEPLOY_SSH_PUBLIC_KEY is not set')"
check "the stack is checked with doctor once a release is installed" 1 "$(nf "$provision" 'release.sh remote doctor')"
check "a host without a release does not fail the provisioning" 1 "$(nf "$provision" 'no release is installed yet')"
check "the key of the deploy user comes from the production environment" 1 "$(nf "$provision" 'DEPLOY_SSH_PUBLIC_KEY: ${{ vars.DEPLOY_SSH_PUBLIC_KEY }}')"
check "every setting forwarded to the host is quoted for the remote shell" 1 "$(n "$provision" 'printf .%q. "\$item"')"
check "the ACME email reaches the host only when it is set" 1 "$(nf "$provision" 'forwarded+=("ACME_EMAIL=$ACME_EMAIL")')"
check "every ssh call of the workflow checks the known hosts" "$(n "$provision" 'ssh -o BatchMode=yes -o StrictHostKeyChecking=yes')" "$(nf "$provision" 'UserKnownHostsFile=')"
check "no Azure command or login" 0 "$(( $(n "$provision" '^ +az ') + $(n "$provision" 'azure/login') ))"
check "no command tracing" 0 "$(n "$provision" 'set -[a-z]*x')"
check "no yaml comment" 0 "$(n "$provision" '^ *# ')"

echo "== app-env.sh"
base=(JWT_SECRET=harness-only-value-with-more-than-32-characters MERCADOPAGO_CLIENT_ID=1234 MERCADOPAGO_CLIENT_SECRET=cs MERCADOPAGO_APPLICATION_ACCESS_TOKEN=at MERCADOPAGO_PLATFORM_ACCESS_TOKEN=pt MERCADOPAGO_WEBHOOK_SECRET=wh PLATFORM_MERCADOPAGO_WEBHOOK_SECRET=pwhs ADMIN_USERNAME=admin ADMIN_PASSWORD=pw ADMIN_ROLE=manager)
extra=()
app_env() { env -i PATH="$PATH" APP_ENV_EXAMPLE="$root/compose/production/app.env.example" "${base[@]}" "$@" bash "$root/scripts/deploy/app-env.sh" "${extra[@]}"; }
refused() {
  local label="$1" pattern="$2"
  shift 2
  out="$(app_env "$@" 2> "$tmp/err")"
  if [ "$?" != 0 ] && [ -z "$out" ] && grep -qF -- "$pattern" "$tmp/err"; then pass=$((pass + 1)); echo "ok   $label"
  else fail=$((fail + 1)); echo "FAIL $label: $(head -c 160 "$tmp/err")"; fi
}
count() { printf '%s\n' "$out" | grep -cF -- "$1" || true; }

out="$(app_env)"
check "builds the settings from the ten secrets" 0 "$?"
check "maps the JWT secret" 1 "$(count 'Jwt__Secret=harness-only-value-with-more-than-32-characters')"
check "maps the MercadoPago application" 1 "$(count 'MercadoPagoApplication__ClientId=1234')"
check "maps the token of the application" 1 "$(count 'MercadoPagoApplication__AccessToken=at')"
check "maps the platform token" 1 "$(count 'PlatformMercadoPago__AccessToken=pt')"
check "maps the webhook secret of the platform" 1 "$(count 'PlatformMercadoPago__WebhookSecret=pwhs')"
check "maps the webhook secret" 1 "$(count 'PosSettings__MercadoPago__WebhookSecret=wh')"
check "maps the seed account" 1 "$(count 'SEED_DEFAULT_ROLE=manager')"
check "keeps the public origins of the example" 1 "$(count 'Cors__AllowedOrigins__0=https://arggonstores.com')"
check "keeps the API origin of the example" 1 "$(count 'ARGGONSTORES_API_BASE_URL=https://api.arggonstores.com')"
check "email stays off unless asked" 1 "$(count 'Email__Provider=Off')"
check "no SMTP setting appears without a server" 0 "$(printf '%s\n' "$out" | grep -c 'Email__Smtp__' || true)"
check "leaves no release commit by default" 1 "$(count 'ARGGON_RELEASE_COMMIT=')"
check "writes no carriage return" 0 "$(printf '%s' "$out" | tr -cd '\r' | wc -c)"
check "keeps every key of the example" "$(tr -d '\r' < "$root/compose/production/app.env.example" | grep -c '=')" "$(printf '%s\n' "$out" | grep -c '=')"

out="$(app_env PUBLIC_ORIGIN=https://example.org PUBLIC_API_ORIGIN=https://api.example.org STAGED_ORIGIN=https://rel.example.org TAXES_ENABLED=True EMAIL_PROVIDER=Smtp EMAIL_FROM_ADDRESS=no-reply@example.org EMAIL_SMTP_HOST=smtp.example.net EMAIL_SMTP_PORT=587 EMAIL_SMTP_USERNAME=u EMAIL_SMTP_PASSWORD=p)"
check "rebases the site origin" 1 "$(count 'PosSettings__StorefrontBaseUrl=https://example.org')"
check "rebases the staged origin" 1 "$(count 'Cors__AllowedOrigins__1=https://rel.example.org')"
check "sets the API origin" 1 "$(count 'ARGGONSTORES_API_BASE_URL=https://api.example.org')"
check "derives the MercadoPago redirect from the API origin" 1 "$(count 'MercadoPagoApplication__RedirectUri=https://api.example.org/api/stores/settings/mercadopago/oauth/callback')"
check "normalises the tax switch" 1 "$(count 'Features__Taxes__Enabled=true')"
check "adds the SMTP server" 1 "$(count 'Email__Smtp__Host=smtp.example.net')"
check "credentials only travel over STARTTLS" 1 "$(count 'Email__Smtp__UseStartTls=true')"
check "sets the sender" 1 "$(count 'Email__FromAddress=no-reply@example.org')"
extra=("$(printf '%040d' 7)")
out="$(app_env MERCADOPAGO_REDIRECT_URI=https://api.example.org/other)"
check "an explicit redirect wins" 1 "$(count 'MercadoPagoApplication__RedirectUri=https://api.example.org/other')"
check "records the release commit" 1 "$(count "ARGGON_RELEASE_COMMIT=$(printf '%040d' 7)")"
extra=()
out="$(app_env MERCADOPAGO_CLIENT_SECRET='a#b&c\d e' ADMIN_PASSWORD='p w$')"
check "values with shell and sed characters survive" "1 1" "$(count 'MercadoPagoApplication__ClientSecret=a#b&c\d e')$(count 'SEED_DEFAULT_PASSWORD=p w$' | sed 's/^/ /')"
saved=("${base[@]}")
for key in "${!base[@]}"; do
  name="${base[$key]%%=*}"
  kept=()
  for pair in "${base[@]}"; do [ "${pair%%=*}" = "$name" ] || kept+=("$pair"); done
  base=("${kept[@]}")
  refused "refuses a run without $name" "$name is not set"
  base=("${saved[@]}")
done
refused "refuses a JWT secret shorter than 32 characters" "shorter than 32" JWT_SECRET=marker-jwt-1
printf 'ARGGONSTORES_API_BASE_URL=https://api.example.org\nJwt__Secret=\nNewSetting=\n' > "$tmp/example.env"
refused "refuses a setting the example leaves blank when nothing brings it" "still blank: NewSetting" APP_ENV_EXAMPLE="$tmp/example.env"
refused "refuses a value with a line break" "non-printable" ADMIN_PASSWORD="$(printf 'first\nsecond')"
refused "refuses the Azure email transport" "EMAIL_PROVIDER is 'Off' or 'Smtp'" EMAIL_PROVIDER=Acs
refused "refuses an origin that is not https" "must be an https origin" PUBLIC_ORIGIN=http://example.org
refused "refuses a tax switch that is not a boolean" "TAXES_ENABLED must be true or false" TAXES_ENABLED=maybe
refused "refuses an api origin with localhost" "contains 'localhost'" PUBLIC_API_ORIGIN=https://localhost
extra=(abc123)
refused "refuses a short commit" "full sha of a commit"
extra=()
extra=()
app_env JWT_SECRET=marker-jwt-1 > /dev/null 2> "$tmp/err" || true
check "the refusal never prints another secret" 0 "$(grep -c 'marker' "$tmp/err" || true)"
app_env > /dev/null 2> "$tmp/err"
check "the settings never reach stderr" 0 "$(grep -c 'harness-only\|=1234' "$tmp/err" || true)"

echo
echo "deploy-workflow: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
