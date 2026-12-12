#!/usr/bin/env bash
set -uo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
images="${STACK_IMAGES:?STACK_IMAGES is the file with the API, WEB, DB_SCRIPTS and BACKUP image references}"
STACK_DIR="${STACK_DIR:?STACK_DIR is the directory the stack is installed into}"
PROJECT="${STACK_PROJECT:-arggonstores}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
pass=0
fail=0
abort_on_fail=1

ok() { pass=$((pass + 1)); echo "ok   $*"; }
ko() { fail=$((fail + 1)); echo "FAIL $*"; if [ "$abort_on_fail" = 1 ]; then diagnostics; exit 1; fi; }
check() { if [ "$1" = 0 ]; then ok "$2"; else ko "$2"; fi; }
step() { echo "== $*"; }
refused() {
  if [ "$1" != 0 ] && grep -q -- "$3" "$2"; then ok "$4"; else ko "$4 (rc=$1): $(tail -n 2 "$2" | tr '\n' ' ' | cut -c1-200)"; fi
}
diagnostics() {
  local newest
  newest="$(ls -t "$work"/*.log 2>/dev/null | grep -v poll | head -n 1)"
  if [ -n "$newest" ]; then
    echo "--- $(basename "$newest")"
    grep -v '^ Container\|^ Image\|^ Volume\|^ Network\|Waiting\|Healthy\|Running\|^applied:' "$newest" | tail -n 30 | cut -c1-220
  fi
  ssh_stack "cd '$STACK_DIR/current/compose' && docker compose -p '$PROJECT' --profile blue --profile green --profile ops --env-file '$STACK_DIR/env/stack.env' ps -a" 2>&1 | tr -d '\r' | cut -c1-160
  for service in edge postgres api-blue api-green web-blue web-green; do
    echo "--- $service"
    docker logs "$PROJECT-$service-1" 2>&1 | tr -d '\r' | grep -v "^      at " | tail -n 12 | cut -c1-200
  done
}

for tool in docker ssh curl jq; do
  command -v "$tool" > /dev/null || { echo "stack-exercise: $tool is required" >&2; exit 1; }
done
for key in DEPLOY_HOST DEPLOY_SSH_USER DEPLOY_SSH_PORT DEPLOY_SSH_KEY_FILE DEPLOY_KNOWN_HOSTS_FILE; do
  [ -n "${!key:-}" ] || { echo "stack-exercise: $key must be set; scripts/ci/ssh-localhost.sh prints them" >&2; exit 1; }
done
printf '%s' "$STACK_DIR" | grep -Eq '^/[A-Za-z0-9._/-]+$' && [ "$STACK_DIR" != / ] || { echo "stack-exercise: STACK_DIR must be an absolute path" >&2; exit 1; }
. "$images"
for key in API WEB DB_SCRIPTS BACKUP; do
  printf '%s' "${!key:-}" | grep -Eq '^[a-z0-9][a-z0-9._:/-]*@sha256:[0-9a-f]{64}$' || { echo "stack-exercise: $key is not an image by digest" >&2; exit 1; }
done
[ ! -e "$STACK_DIR" ] || { echo "stack-exercise: $STACK_DIR already exists; the exercise installs into an empty directory" >&2; exit 1; }

export DEPLOY_STACK_DIR="$STACK_DIR" STACK_TLS=internal
export PUBLIC_ORIGIN=https://arggonstores.com PUBLIC_API_ORIGIN=https://api.arggonstores.com
export STAGED_ORIGIN=https://rel.arggonstores.com STAGED_API_ORIGIN=https://rel.api.arggonstores.com
export ADMIN_USERNAME=admin ADMIN_PASSWORD="${EXERCISE_ADMIN_PASSWORD:-Exercise-Admin-Pass-1}"

ssh_stack() {
  ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o "UserKnownHostsFile=$DEPLOY_KNOWN_HOSTS_FILE" -i "$DEPLOY_SSH_KEY_FILE" -p "$DEPLOY_SSH_PORT" "$DEPLOY_SSH_USER@$DEPLOY_HOST" "$@"
}
noise='/^ Container\|^ Volume\|^ Network\|^ Image /d'
compose_cmd="cd '$STACK_DIR/current/compose' && docker compose -p '$PROJECT' --profile blue --profile green --profile ops --env-file '$STACK_DIR/env/stack.env'"
sql_count() { printf '%s\n' "$1" | ssh_stack "$compose_cmd exec -T postgres sh -c 'psql -X -U postgres -d \"\$POSTGRES_DB\" -At -f -'" 2>/dev/null | tr -d '\r'; }
untangle() {
  local raw glued
  raw="$(tr -d '\r')"
  [ -n "$raw" ] || return 0
  glued="$(printf '%s\n' "$raw" | grep -c '.stack: ' || true)"
  [ "$glued" = 0 ] || echo "stack-exercise: $glued line(s) of stack.sh arrived glued to the end of a line that came without a newline; the capture splits them. The first, as it arrived: $(printf '%s\n' "$raw" | grep -m1 -o '.\{0,80\}stack: ')" >&2
  printf '%s\n' "$raw" | sed 's/\(.\)stack: /\1\nstack: /g' | sed "$noise"
}
remote() { bash "$repo/scripts/deploy/release.sh" remote "$@" 2>&1 | untangle; }
release() { bash "$repo/scripts/deploy/release.sh" "$@" 2>&1 | untangle; }
host_state() { ssh_stack "cd '$STACK_DIR/current/compose' && docker compose -p '$PROJECT' --profile blue --profile green --profile ops --env-file '$STACK_DIR/env/stack.env' ps -a --format '{{.Service}} {{.State}}'" 2>/dev/null | sort | tr '\n' ';'; }
env_hash() { ssh_stack "sha256sum < '$STACK_DIR/env/stack.env'"; }
env_hash_sans_backup() { ssh_stack "grep -v '^BACKUP_IMAGE=' '$STACK_DIR/env/stack.env' | sha256sum"; }
edge_hash() { ssh_stack "tr -d '\r' < '$STACK_DIR/edge/Caddyfile' | sha256sum"; }
current_release() { ssh_stack "readlink '$STACK_DIR/current'"; }
no_colour() {
  case "$(host_state)" in
    *api-* | *web-*) ko "$1: $(host_state)" ;;
    *) ok "$1" ;;
  esac
}
has_state() { case "$(host_state)" in *"$1 $2"*) return 0 ;; *) return 1 ;; esac; }
code_of() { "$CURL" -sS -o /dev/null --max-time 20 -w '%{http_code}' "$1" || true; }

step "ship this commit, then install the stack directory over ssh"
commit="$(git -C "$repo" rev-parse HEAD)"
release ship "$commit" > "$work/ship.log"
check $? "release.sh ship"
[ "$(current_release)" = "$STACK_DIR/releases/$commit" ] && ok "current points at a release of the commit" || ko "current points at $(current_release)"
ssh_stack "test -f '$STACK_DIR/current/stack.sh' && test -f '$STACK_DIR/current/compose/docker-compose.yml' && test -f '$STACK_DIR/current/compose/postgres-init/10-roles.sh' && test -L '$STACK_DIR/current'"
check $? "the release has stack.sh and compose/"
remote init > "$work/init.log"
check $? "stack.sh init"
modes="$(ssh_stack "stat -c %a '$STACK_DIR/env/stack.env' '$STACK_DIR/env/app.env' '$STACK_DIR/secrets/backup-age-identity' | tr '\n' ' '")"
identity="${modes% }"
case "$modes" in
  "600 600 400 ") ok "the env files are 0600 and the identity ${identity##* }" ;;
  *) ko "the env files and the identity have modes '$modes'" ;;
esac
[ "$(ssh_stack "grep -c 'replace-with' '$STACK_DIR/env/stack.env'")" = 0 ] && ok "the database passwords were generated" || ko "the database passwords are still the examples"
[ "$(ssh_stack "grep -c '^local_certs\$' '$STACK_DIR/edge/Caddyfile'")" = 1 ] && ok "the edge is rendered with internal certificates" || ko "the edge was not rendered"
[ "$(ssh_stack "grep -c '^BACKUP_AGE_RECIPIENT=age1' '$STACK_DIR/env/stack.env'")" = 1 ] && ok "the backup recipient is the identity just created" || ko "the backup recipient"
installed="$(env_hash)"
identity_before="$(ssh_stack "sha256sum < '$STACK_DIR/secrets/backup-age-identity'")"
remote init > "$work/init2.log"
check $? "stack.sh init a second time"
[ "$(env_hash)" = "$installed" ] && ok "a second init changes nothing in stack.env" || ko "a second init changed stack.env"
[ "$(ssh_stack "sha256sum < '$STACK_DIR/secrets/backup-age-identity'")" = "$identity_before" ] && ok "a second init keeps the backup identity" || ko "a second init changed the backup identity"

step "pending lists the migrations of the commit and changes nothing"
env_before="$(env_hash)"
env_sans_backup="$(env_hash_sans_backup)"
release pending "$commit" "$images" > "$work/pending.log"
check $? "release.sh pending"
expect="$(grep '^stack: expect: ' "$work/pending.log" | sed 's/^stack: expect: //')"
case "$expect" in
  "--expect-pending "*" --expect-last-applied "*) ok "pending prints the expectations: $(printf '%s' "$expect" | sed 's/--expect-pending [0-9A-Za-z_,]*/--expect-pending <ids>/')" ;;
  *) ko "pending printed no expectations: $(tail -n 3 "$work/pending.log" | tr '\n' ' ' | cut -c1-200)" ;;
esac
count="$(grep -c '^stack: pending: ' "$work/pending.log" || true)"
[ "$count" -gt 0 ] && ok "an empty database has $count pending migrations" || ko "pending listed ${count} migrations for an empty database"
no_colour "pending started no colour"
[ "$(env_hash)" = "$env_before" ] && ok "pending leaves stack.env as it was" || ko "pending changed stack.env"
[ "$(ssh_stack "ls -A '$STACK_DIR/env' | tr '\n' ' '")" = "app.env stack.env " ] && ok "pending leaves no override file behind" || ko "pending left a file in env/: $(ssh_stack "ls -A '$STACK_DIR/env' | tr '\n' ' '")"

step "write the API settings"
tr -d '\r' < "$repo/compose/production/app.env.example" \
  | sed -e "s#^Jwt__Secret=.*#Jwt__Secret=exercise-only-value-with-more-than-32-characters#" \
        -e "s#^MercadoPagoApplication__ClientId=.*#MercadoPagoApplication__ClientId=1234#" \
        -e "s#^MercadoPagoApplication__ClientSecret=.*#MercadoPagoApplication__ClientSecret=exercise#" \
        -e "s#^MercadoPagoApplication__AccessToken=.*#MercadoPagoApplication__AccessToken=exercise#" \
        -e "s#^PlatformMercadoPago__AccessToken=.*#PlatformMercadoPago__AccessToken=exercise#" \
        -e "s#^PlatformMercadoPago__WebhookSecret=.*#PlatformMercadoPago__WebhookSecret=exercise#" \
        -e "s#^PosSettings__MercadoPago__WebhookSecret=.*#PosSettings__MercadoPago__WebhookSecret=exercise#" \
        -e "s#^SEED_DEFAULT_USERNAME=.*#SEED_DEFAULT_USERNAME=$ADMIN_USERNAME#" \
        -e "s#^SEED_DEFAULT_PASSWORD=.*#SEED_DEFAULT_PASSWORD=$ADMIN_PASSWORD#" | grep -v '=$' > "$work/app.env"
release app-env < "$work/app.env" > "$work/app-env.log"
check $? "release.sh app-env"

step "dry run: the tooling of the commit goes to the host, current stays where it is"
older="$STACK_DIR/releases/0000000000000000000000000000000000000000"
ssh_stack "mkdir -p '$older/compose' && cp '$STACK_DIR/current/stack.sh' '$older/' && cp -r '$STACK_DIR/current/compose/.' '$older/compose/' && ln -sfn '$older' '$STACK_DIR/current'" > "$work/older.log" 2>&1
check $? "a release that is not the commit stands in for what current names"
release dry-run "$commit" "$images" > "$work/dry-run.log"
check $? "release.sh dry-run"
[ "$(current_release)" = "$older" ] && ok "the dry run did not replace current" || ko "the dry run moved current to $(current_release)"
[ "$(ssh_stack "test -f '$STACK_DIR/releases/$commit/compose/docker-compose.yml' && echo yes")" = yes ] && ok "the dry run shipped the tooling of the commit" || ko "the dry run did not ship the commit"
grep -qF "shipped $commit to $DEPLOY_HOST without replacing current" "$work/dry-run.log" && ok "the dry run says that current was kept" || ko "the dry run did not say that current was kept"
[ "$(grep '^stack: expect: ' "$work/dry-run.log" | tail -n 1)" = "stack: expect: $expect" ] && ok "the dry run prints the expectations of the commit" || ko "the dry run printed: $(grep '^stack: expect:' "$work/dry-run.log" | cut -c1-160)"
grep -q '^stack: the next stage targets green' "$work/dry-run.log" && ok "the dry run prints the plan of the release that current names" || ko "the dry run printed no plan: $(tail -n 3 "$work/dry-run.log" | tr '\n' ' ' | cut -c1-200)"
no_colour "the dry run started no colour"
[ "$(env_hash_sans_backup)" = "$env_sans_backup" ] && ok "the dry run leaves stack.env as it was, but for the backup image" || ko "the dry run changed more than the backup image in stack.env"
[ "$(ssh_stack "grep '^BACKUP_IMAGE=' '$STACK_DIR/env/stack.env'")" = "BACKUP_IMAGE=$BACKUP" ] && ok "the dry run records the backup image of the commit" || ko "the dry run did not record the backup image"

step "a fresh host backs up and restores before its first release"
remote backup > "$work/fresh-backup.log"
check $? "backup before any release"
grep -q "^backup: wrote /backups/db-" "$work/fresh-backup.log" && ok "a dump of the empty database was written" || ko "no dump was written before the first release"
remote restore --clean latest > "$work/fresh-restore.log"
check $? "stack.sh restore --clean latest before any release"
no_colour "the backup and the restore started no colour"
release ship "$commit" > "$work/ship.log"
check $? "release.sh ship points current at the commit again"
[ "$(current_release)" = "$STACK_DIR/releases/$commit" ] && ok "current points at the commit again" || ko "current points at $(current_release)"

step "first stage: refused without the expected migrations, then applied"
remote stage --api "$API" --web "$WEB" --dbscripts "$DB_SCRIPTS" --backup "$BACKUP" > "$work/stage1.log"
refused $? "$work/stage1.log" "stage again with --expect-pending" "stage refuses a schema that is not what the build expects"
if diff <(grep '^stack: pending: ' "$work/stage1.log") <(grep '^stack: pending: ' "$work/pending.log") > /dev/null \
  && [ "$(grep '^stack: last-applied: ' "$work/stage1.log")" = "$(grep '^stack: last-applied: ' "$work/pending.log")" ]; then
  ok "the refused stage names the same migrations as pending"
else ko "the refused stage and pending disagree: $(grep -c '^stack: pending: ' "$work/stage1.log") against $count"; fi
pending="$(grep '^stack: pending: ' "$work/stage1.log" | sed 's/^stack: pending: //' | paste -sd, -)"
last="$(grep '^stack: last-applied: ' "$work/stage1.log" | sed 's/^stack: last-applied: //')"
if [ -n "$pending" ]; then args=(--expect-pending "$pending"); else args=(--expect-pending none); fi
args+=(--expect-last-applied "${last:-none}")
remote stage --api "$API" --web "$WEB" "${args[@]}" > "$work/stage2.log"
check $? "stage with the expected migrations ($(printf '%s' "$pending" | tr ',' '\n' | grep -c .) applied)"
if [ -n "$pending" ]; then last="${pending##*,}"; fi
if has_state api-green running && has_state web-green running; then ok "green is staged and running"; else ko "green is not running: $(host_state)"; fi

step "trust the internal certificates of the edge"
docker exec "$PROJECT-edge-1" cat /data/caddy/pki/authorities/local/root.crt > "$work/root.crt"
[ -s "$work/root.crt" ] || { echo "stack-exercise: the edge root certificate was not found" >&2; exit 1; }
mkdir -p "$work/bin"
resolve=""
for h in arggonstores.com api.arggonstores.com rel.arggonstores.com rel.api.arggonstores.com; do resolve="$resolve --resolve $h:443:${STACK_RESOLVE_IP:-127.0.0.1}"; done
printf '#!/usr/bin/env bash\nexec %s "$@" --cacert %s%s\n' "$(command -v curl)" "$work/root.crt" "$resolve" > "$work/bin/curl"
chmod 755 "$work/bin/curl"
export CURL="$work/bin/curl"

step "seed, cut over and smoke the live hosts"
remote seed > "$work/seed.log"
check $? "stack.sh seed"
release poll-start "$work/poll-first.log" > "$work/poll-first-start.log"
check $? "the poller started before the first cutover"
grep -q "were not answering before the change" "$work/poll-first-start.log" && ok "nothing answers on the live hosts before the first cutover" || ko "the poller found the live hosts answering before the first cutover: $(tail -n 1 "$work/poll-first-start.log" | cut -c1-120)"
remote cutover > "$work/cutover1.log"
check $? "the first cutover"
grep -q "nothing was live before" "$work/cutover1.log" && ok "the first cutover records no rollback target" || ko "the first cutover recorded a rollback target: $(tail -n 1 "$work/cutover1.log" | cut -c1-120)"
release poll-stop "$work/poll-first.log" > "$work/poll-first-stop.log"
check $? "the first cutover passes under the poller: $(tail -n 1 "$work/poll-first-stop.log")"
release smoke live > "$work/smoke1.log"
check $? "smokes on the live hosts"
[ "$(docker logs "$PROJECT-api-green-1" 2>&1 | grep -c libgssapi_krb5)" = 0 ] && ok "the API does not look for the GSSAPI library at its first connection" || ko "the API printed the GSSAPI library line at its first connection"
docker inspect "$PROJECT-seed" > /dev/null 2>&1 && ko "the seeding container is still around" || ok "the seeding container is gone"

step "the key ring is protected with the certificate at rest"
ring_script='f=$(ls -1t /keys/key-*.xml 2>/dev/null | head -n 1); [ -n "$f" ] || exit 3; if grep -q masterKey "$f"; then echo plaintext; else grep -q encryptedSecret "$f" && echo encrypted; fi'
ring="$(ssh_stack "docker run --rm --network none -v '${PROJECT}_dataprotection_keys:/keys:ro' --entrypoint sh '$BACKUP' -c '$ring_script'")"
rc=$?
if [ "$rc" = 0 ] && [ "$ring" = encrypted ]; then ok "the newest key of the ring is encrypted with the certificate"; else ko "the key ring is not protected (rc=$rc): $ring"; fi
keys_script='ls -1 /keys/key-*.xml | wc -l'
keys_files="$(ssh_stack "docker run --rm --network none -v '${PROJECT}_dataprotection_keys:/keys:ro' --entrypoint sh '$BACKUP' -c '$keys_script'")"
case "$keys_files" in *[!0-9\ ]*) ko "the ring could not be listed: $keys_files" ;; 0) ko "the ring has no key file on the shared volume" ;; *) ok "the ring has $keys_files key file(s) on the shared volume" ;; esac

step "rotate the keys of a stack that had them in the clear before the certificate"
rotation_report() { ssh_stack "$compose_cmd --profile '$1' run --rm --no-deps -T 'api-$1' --rotate-data-protection-keys '$2'" 2>/dev/null | tr -d '\r' | sed -n 's/^ROTATION-REPORT: //p'; }
ring_of() { ssh_stack "docker run --rm --network none -v '${PROJECT}_dataprotection_keys:/keys:ro' --entrypoint sh '$BACKUP' -c '$1'"; }
report_of() { sed -n "s/^stack: $1: //p" "$work/rotate-keys.log" | head -n 1; }
legacy=http://127.0.0.1:18080
rotation_report green inspect > "$work/rotate-inspect-0.json"
if jq -e '.exitCode == 0 and .protectingKeyAtRest == "certificate" and .values.total.nonEmpty == 0' "$work/rotate-inspect-0.json" > /dev/null; then ok "inspect before: the protecting key is encrypted with the certificate and nothing is protected yet"; else ko "inspect before the rotation: $(head -c 300 "$work/rotate-inspect-0.json")"; fi
remote stop > "$work/rotate-stop.log"
check $? "stack.sh stop: no API keeps the ring in memory while it goes back to what a stack without a certificate has"
ssh_stack "docker run --rm --network none -v '${PROJECT}_dataprotection_keys:/keys' --entrypoint sh '$BACKUP' -c 'rm -f /keys/key-*.xml && ls -A /keys | wc -l'" > "$work/rotate-wipe.log" 2>&1
[ "$?" = 0 ] && [ "$(tr -d '\r' < "$work/rotate-wipe.log" | tail -n 1)" = 0 ] && ok "the ring is emptied through the backup image, which can write the volume of the keys" || ko "the ring could not be emptied: $(tail -n 2 "$work/rotate-wipe.log" | tr '\n' '|' | cut -c1-200)"
ssh_stack "$compose_cmd --profile green run -d --rm --no-deps --name '$PROJECT-legacy' -p 127.0.0.1:18080:8080 -e DataProtection__CertificatePath= -e Deployment__Mode=SelfHosted -e CloudFederation__Enabled=false api-green" > "$work/rotate-legacy.log" 2>&1
check $? "an API of this stack starts as a self-hoster without certificate, the way a stack that had keys before the certificate wrote them"
legacy_up=""
for _ in $(seq 1 60); do
  [ "$("$CURL" -s -o /dev/null --max-time 5 -w '%{http_code}' "$legacy/health/live" 2>/dev/null)" = 200 ] && { legacy_up=1; break; }
  sleep 2
done
[ -n "$legacy_up" ] && ok "the API without certificate is up" || ko "the API without certificate did not answer: $(docker logs "$PROJECT-legacy" 2>&1 | tail -n 5 | tr '\n' '|' | cut -c1-300)"
jq -cn --arg u "$ADMIN_USERNAME" --arg p "$ADMIN_PASSWORD" '{username:$u,password:$p}' \
  | "$CURL" -sS --max-time 20 -o "$work/rotate-login.json" -w '%{http_code}' -X POST -H 'Content-Type: application/json' --data-binary @- "$legacy/api/auth/login" > "$work/rotate-login.code"
token="$(jq -r '.accessToken // empty' "$work/rotate-login.json" 2>/dev/null)"
[ "$(cat "$work/rotate-login.code")" = 200 ] && [ -n "$token" ] && ok "the administrator logs in on the API without certificate" || ko "the login on the API without certificate answered $(cat "$work/rotate-login.code")"
printf 'Authorization: Bearer %s\n' "$token" > "$work/rotate-auth.hdr"
store="$(sql_count 'SELECT "StoreId" FROM "StoreSettings" LIMIT 1')"
code="$("$CURL" -sS --max-time 20 -o "$work/rotate-settings.json" -w '%{http_code}' -H @"$work/rotate-auth.hdr" "$legacy/api/stores/$store/settings")"
[ "$code" = 200 ] && ok "the administrator reads the settings of the store" || ko "GET /api/stores/<id>/settings answered $code"
jq -c '{requireIndependentApprover, timezone, mercadoPagoWebhookSecret: "exercise-webhook-secret-1"}' "$work/rotate-settings.json" > "$work/rotate-settings-put.json"
code="$("$CURL" -sS --max-time 20 -o "$work/rotate-put.json" -w '%{http_code}' -X PUT -H 'Content-Type: application/json' -H @"$work/rotate-auth.hdr" --data-binary @"$work/rotate-settings-put.json" "$legacy/api/stores/$store/settings")"
[ "$code" = 200 ] && ok "the store saves a webhook secret through the API, which protects it with a key of its ring" || ko "PUT /api/stores/<id>/settings answered $code: $(head -c 200 "$work/rotate-put.json")"
ring="$(ring_of 'n=0; for f in /keys/key-*.xml; do [ -e "$f" ] || continue; n=$((n + 1)); grep -q masterKey "$f" || exit 4; grep -q encryptedSecret "$f" && exit 5; done; echo "$n"')"
rc=$?
if [ "$rc" = 0 ] && [ "$ring" = 1 ]; then ok "the ring holds one key and it is in the clear: a stack that had keys before the certificate"; else ko "the ring without certificate (rc=$rc): $ring"; fi
[ "$(sql_count 'SELECT count(*) FROM "StoreSettings" WHERE "MercadoPagoWebhookSecretEncrypted" IS NOT NULL')" = 1 ] && ok "the webhook secret is stored in the database, protected" || ko "the webhook secret is not stored"
docker rm -f "$PROJECT-legacy" > /dev/null 2>&1
remote start > "$work/rotate-start.log"
check $? "stack.sh start: the live colour comes back with the certificate over a ring in the clear"
rotation_report green inspect > "$work/rotate-inspect.json"
if jq -e '.exitCode == 0 and .certificateConfigured and .protectingKeyAtRest == "clear" and (.keys | length) == 1 and .values.mercadoPagoWebhookSecretEncrypted.decrypt == 1 and (.clearKeyIds | length) == 1' "$work/rotate-inspect.json" > /dev/null; then ok "inspect: the ring holds one key in the clear, the certificate is configured and the webhook secret decrypts with that key"; else ko "inspect on the ring in the clear: $(head -c 400 "$work/rotate-inspect.json")"; fi
clear_id="$(jq -r '.clearKeyIds[0] // empty' "$work/rotate-inspect.json")"

release poll-start "$work/poll-rotate.log" > "$work/poll-rotate-start.log"
check $? "the poller started before the rotations"
sleep 2
remote rotate-keys --keep-clear-key > "$work/rotate-keys.log"
check $? "stack.sh rotate-keys --keep-clear-key"
reprotected="$(report_of reprotect)"
verified="$(report_of "verify after the rotation")"
if jq -e --arg clear "$clear_id" '.outcome == "reprotected" and .verified == true and .reprotected == 1 and .retire == false and .removedFiles == [] and .clearKeysLeft == [$clear]' <<< "$reprotected" > /dev/null; then ok "reprotect moves the webhook secret to the new key and leaves the clear key on disk, as asked"; else ko "reprotect with --keep-clear-key: $(head -c 400 <<< "$reprotected")"; fi
new_id="$(jq -r '.protectingKeyId // empty' <<< "$verified")"
ring="$(ring_of 'for f in /keys/key-*.xml; do if grep -q masterKey "$f"; then echo clear; else grep -q encryptedSecret "$f" && echo encrypted || exit 5; fi; done' | sort | paste -sd' ' -)"
[ "$ring" = "clear encrypted" ] && ok "with --keep-clear-key the ring holds the clear key and the new key encrypted with the certificate" || ko "the ring after --keep-clear-key: $ring"
if has_state api-blue running && has_state api-green exited; then ok "the rotation cut over to blue"; else ko "after the first rotation: $(host_state)"; fi

remote rotate-keys > "$work/rotate-keys.log"
check $? "stack.sh rotate-keys"
created="$(report_of create)"
reprotected="$(report_of reprotected)"
verified="$(report_of "verify after the rotation")"
if jq -e --arg new "$new_id" '.outcome == "reused" and .reusedKeyId == $new' <<< "$created" > /dev/null; then ok "create finds nothing to create: the key of the first rotation is reused"; else ko "create on the second rotation: $(head -c 400 <<< "$created")"; fi
if jq -e --arg clear "$clear_id" '.outcome == "alreadyOnProtectingKey" and .verified == true and .reprotected == 0 and .retire == true and .removedFiles == ["key-" + $clear + ".xml"] and .clearKeysLeft == []' <<< "$reprotected" > /dev/null; then ok "reprotect re-protects nothing and retires the clear key that was kept"; else ko "reprotect on the second rotation: $(head -c 400 <<< "$reprotected")"; fi
if jq -e --arg new "$new_id" '.outcome == "verified" and .verified == true and .protectingKeyId == $new and .protectingKeyAtRest == "certificate" and .values.total.nonEmpty == 1 and .values.total.decrypt == 1 and .values.mercadoPagoWebhookSecretEncrypted.decrypt == 1 and .antiforgery.roundTrip == true' <<< "$verified" > /dev/null; then ok "verify after: the webhook secret decrypts with the key that is encrypted with the certificate, and an antiforgery token round-trips"; else ko "verify after the rotation: $(head -c 400 <<< "$verified")"; fi
release poll-stop "$work/poll-rotate.log" > "$work/poll-rotate-stop.log"
check $? "two rotations pass under the poller: $(tail -n 1 "$work/poll-rotate-stop.log")"
ring="$(ring_of 'for f in /keys/key-*.xml; do [ -e "$f" ] || exit 3; grep -q masterKey "$f" && { echo clear; exit 4; }; grep -q encryptedSecret "$f" || exit 5; done; ls -1 /keys/key-*.xml | wc -l')"
rc=$?
if [ "$rc" = 0 ] && [ "$ring" = 1 ]; then ok "the clear key file is gone and the one key file left has encryptedSecret and no masterKey"; else ko "the ring after the rotation (rc=$rc): $ring"; fi
code="$(code_of https://api.arggonstores.com/health/ready)"
[ "$code" = 200 ] && ok "the API is ready on the live host after the rotation" || ko "GET /health/ready answered $code, want 200"
code="$("$CURL" -sS --max-time 20 -o "$work/rotate-antiforgery.json" -w '%{http_code}' https://api.arggonstores.com/api/account/antiforgery/token)"
[ "$code" = 200 ] && [ "$(jq -r '.token // empty' "$work/rotate-antiforgery.json" | wc -c)" -gt 1 ] && ok "the live API issues antiforgery tokens with the ring as it is now" || ko "the antiforgery token after the rotation answered $code"
state="$(host_state)"
remote rotate-keys > "$work/rotate-keys-again.log"
if [ $? = 0 ] && grep -q '^stack: nothing to rotate: the key that protects the stored credentials is already protected with the certificate' "$work/rotate-keys-again.log" && [ "$(host_state)" = "$state" ]; then ok "a rotate-keys after that reports nothing to rotate and touches no colour"; else ko "rotate-keys with nothing to rotate: $(tail -n 2 "$work/rotate-keys-again.log" | tr '\n' '|' | cut -c1-200)"; fi
release smoke live > "$work/smoke-rotate.log"
check $? "smokes on the live hosts after the rotations"
if has_state api-green running && has_state web-green running && has_state api-blue exited && has_state web-blue exited; then ok "the two cut overs leave green live and blue stopped"; else ko "after the rotations: $(host_state)"; fi

step "a staged colour is never a rollback target"
remote stage --api "$API" --web "$WEB" --expect-pending none --expect-last-applied "$last" > "$work/stage3.log"
check $? "stage the idle colour (blue)"
edge_before="$(edge_hash)"
remote rollback blue > "$work/rollback-blue.log"
refused $? "$work/rollback-blue.log" "blue is staged and waiting for its cutover" "rollback blue is refused while blue is only staged"
remote rollback green > "$work/rollback-green.log"
refused $? "$work/rollback-green.log" "green is already live" "rollback green is refused because green is already live"
remote rollback > "$work/rollback-auto.log"
refused $? "$work/rollback-auto.log" "blue is staged and waiting for its cutover" "rollback without a colour never promotes a staged release"
[ "$(edge_hash)" = "$edge_before" ] && ok "the refused rollbacks left the edge alone" || ko "a refused rollback changed the edge"
if has_state api-blue running && has_state web-blue running && has_state api-green running && has_state web-green running; then ok "blue is still staged and green is still live"; else ko "after the refused rollbacks: $(host_state)"; fi

step "discard a stage that will not go live"
remote discard > "$work/discard.log"
check $? "stack.sh discard"
grep -q "discarded the blue stage; green is live and nothing is staged" "$work/discard.log" && ok "discard says what it did" || ko "discard said: $(tail -n 1 "$work/discard.log" | cut -c1-160)"
if has_state api-blue exited && has_state web-blue exited && has_state api-green running && has_state web-green running; then ok "blue is stopped and green is still live"; else ko "after the discard: $(host_state)"; fi
code="$(code_of https://rel.arggonstores.com/)"
[ "$code" = 200 ] && ok "the staged site answers from the live colour again" || ko "GET https://rel.arggonstores.com/ answered $code, want 200"
code="$(code_of https://rel.api.arggonstores.com/health/live)"
[ "$code" = 200 ] && ok "the staged API answers from the live colour again" || ko "GET https://rel.api.arggonstores.com/health/live answered $code, want 200"
remote cutover > "$work/guard-cutover.log"
refused $? "$work/guard-cutover.log" "nothing is staged" "cutover is refused after a discard"
remote discard > "$work/guard-discard.log"
if [ $? = 0 ] && grep -q "nothing is staged" "$work/guard-discard.log"; then ok "discard with nothing staged succeeds and changes nothing"; else ko "discard with nothing staged: $(tail -n 1 "$work/guard-discard.log" | cut -c1-160)"; fi
remote rollback blue > "$work/guard-rollback.log"
refused $? "$work/guard-rollback.log" "nothing to roll back to" "a stage, even a discarded one, leaves no release to roll back to"

step "stage the other colour, cut over and roll back while polling the live hosts"
release poll-start "$work/poll.log" > "$work/poll-start.log"
check $? "the poller started"
sleep 2
remote stage --api "$API" --web "$WEB" --expect-pending none --expect-last-applied "$last" > "$work/stage4.log"
check $? "the second stage (blue)"
release smoke staged > "$work/smoke2.log"
check $? "smokes on the staged hosts"
remote cutover > "$work/cutover2.log"
check $? "the second cutover (blue live)"
grep -qF "live=blue (was green); rollback with: stack.sh rollback green" "$work/cutover2.log" && ok "the cutover names the colour to roll back to" || ko "the cutover said: $(tail -n 1 "$work/cutover2.log" | cut -c1-160)"
release smoke live > "$work/smoke3.log"
check $? "smokes on the live hosts after the cutover"
remote rollback blue > "$work/rollback-live.log"
refused $? "$work/rollback-live.log" "blue is already live" "rolling back to the live colour is refused"
remote rollback green > "$work/rollback2.log"
check $? "rollback by name (green live again)"
remote rollback > "$work/rollback3.log"
check $? "rollback without a colour (blue live again)"
release smoke live > "$work/smoke4.log"
check $? "smokes on the live hosts after two rollbacks"
remote rollback green > "$work/rollback4.log"
check $? "rollback by name once more (green live)"
release poll-stop "$work/poll.log" > "$work/poll-stop.log"
check $? "$(tail -n 1 "$work/poll-stop.log")"
if has_state api-green running && has_state web-green running && has_state api-blue exited && has_state web-blue exited; then ok "green is live and blue is stopped, kept for a rollback"; else ko "after the rollbacks: $(host_state)"; fi

step "guards"
abort_on_fail=0
remote cutover > "$work/guard1.log"
refused $? "$work/guard1.log" "nothing is staged" "cutover without a staged colour is refused"
remote stage --api "${API%@*}:tag" --web "$WEB" > "$work/guard2.log"
[ $? != 0 ] && ok "an image by tag is refused" || ko "an image by tag was accepted"
before="$(edge_hash)"
ssh_stack "sed -i 's#^SITE_ADDRESS=.*#SITE_ADDRESS=bad host{#' '$STACK_DIR/env/stack.env'; STACK_DIR='$STACK_DIR' bash '$STACK_DIR/current/stack.sh' rollback blue" > "$work/guard3.log" 2>&1
rc=$?
ssh_stack "sed -i 's#^SITE_ADDRESS=.*#SITE_ADDRESS=arggonstores.com#' '$STACK_DIR/env/stack.env'"
if [ "$rc" = 0 ]; then ko "a broken edge configuration was accepted"; else ok "a broken edge configuration is refused: $(tail -n 1 "$work/guard3.log" | cut -c1-90)"; fi
[ "$(edge_hash)" = "$before" ] && ok "the edge file was left alone" || ko "the edge file changed"
[ "$(ssh_stack "grep '^API_UPSTREAM=' '$STACK_DIR/env/stack.env'")" = "API_UPSTREAM=api-green:8080" ] && ok "the env file still names the live colour" || ko "the env file no longer names the live colour"
remote retire > "$work/retire.log"
check $? "retire"
docker ps -a --format '{{.Names}}' | grep -q "^$PROJECT-api-blue-1$" && ko "retire left blue around" || ok "retire removed blue"
abort_on_fail=1

step "backup, restore verification and doctor"
remote backup > "$work/backup.log"
check $? "backup"
grep -q "^backup: wrote /backups/db-" "$work/backup.log" && ok "a dump was written" || ko "no dump"
remote restore-verify > "$work/verify.log"
check $? "restore-verify: $(grep -o 'restore-verify: OK.*' "$work/verify.log" | cut -c1-80)"
comments="$(sql_count "SELECT count(*) FROM pg_description d JOIN pg_class c ON c.oid = d.objoid WHERE c.relnamespace = 'public'::regnamespace")"
[ "$comments" -gt 0 ] && ok "the schema carries $comments comments, which a list can leave out of a restore" || ko "the schema carries no comments"
code="$(ssh_stack "curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1/")"
[ "$code" = 308 ] && ok "plain HTTP only redirects to HTTPS" || ko "plain HTTP answered $code, want 308"
docker stats --no-stream --format '{{.Name}} {{.MemUsage}}' | grep "$PROJECT-" | sed 's/^/stack-exercise: memory /'
remote doctor > "$work/doctor.log"
rc=$?
grep -E '^(FAIL|warn)' "$work/doctor.log" | sed 's/^/stack-exercise: doctor /'
[ "$rc" = 0 ] && [ -z "$(grep '^FAIL' "$work/doctor.log")" ] && ok "doctor finds no blocking problem" || ko "doctor: $(grep '^FAIL' "$work/doctor.log" | tr '\n' ' ' | cut -c1-200)"

step "restore the latest dump on the same host, then serve from it"
remote restore latest > "$work/restore-refused.log"
refused $? "$work/restore-refused.log" "api-green is running; restore only into a database that no API is using" "restore refuses while an API is running"
remote stop > "$work/stop.log"
check $? "stack.sh stop"
code="$(code_of https://arggonstores.com/)"
case "$code" in 502 | 503) ok "nothing serves while the colour is stopped (HTTP $code)" ;; *) ko "the site answered $code with every colour stopped, want 502 or 503" ;; esac
remote restore --clean latest > "$work/restore.log"
check $? "stack.sh restore --clean latest"
grep -q "^restore-file: OK /restore/db-" "$work/restore.log" && ok "the latest dump was restored into the database" || ko "the restore said: $(tail -n 2 "$work/restore.log" | tr '\n' ' ' | cut -c1-200)"
remote start > "$work/start.log"
check $? "stack.sh start"
release smoke live > "$work/smoke5.log"
check $? "smokes on the live hosts after the restore"
remote doctor > "$work/doctor2.log"
rc=$?
[ "$rc" = 0 ] && [ -z "$(grep '^FAIL' "$work/doctor2.log")" ] && ok "doctor finds no blocking problem after the restore" || ko "doctor after the restore: $(grep '^FAIL' "$work/doctor2.log" | tr '\n' ' ' | cut -c1-200)"

step "a list chooses what a restore puts back, and a restore that fails changes nothing"
ssh_stack "$compose_cmd exec -T postgres sh -c 'pg_dump -U arggonstores_owner -d \"\$POSTGRES_DB\" --format=custom'" > "$work/plain.dump" 2> "$work/plain.err"
rc=$?
if [ "$rc" = 0 ] && [ -s "$work/plain.dump" ]; then ok "a plain dump of the database was written on the host"; else ko "the plain dump failed: $(tail -n 2 "$work/plain.err" | tr '\n' ' ' | cut -c1-200)"; fi
ssh_stack "docker run --rm -v '$work/plain.dump:/d.dump:ro' --entrypoint pg_restore '$BACKUP' --list /d.dump" > "$work/plain.list" 2> "$work/list.err"
check $? "the backup image lists the entries of the dump"
total="$(grep -c '^[0-9]' "$work/plain.list")"
notes="$(grep -c ' COMMENT ' "$work/plain.list" || true)"
tables="$(grep -c ' TABLE public ' "$work/plain.list" || true)"
if [ "$total" -gt 0 ] && [ "$tables" -gt 0 ] && [ "$notes" -gt 0 ]; then ok "the dump has $total entries, among them $tables tables and $notes comments"; else ko "the list has $total entries, $tables tables and $notes comments"; fi
tr -d '\r' < "$work/plain.list" | grep -v ' COMMENT ' > "$work/no-comments.list"
tr -d '\r' < "$work/plain.list" | grep -v ' TABLE public Stores ' > "$work/no-stores.list"
stores="$(sql_count 'SELECT count(*) FROM "Stores"')"
triggers="$(sql_count 'SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal')"
remote stop > "$work/stop2.log"
check $? "stack.sh stop"
remote restore --clean --list "$work/no-stores.list" "$work/plain.dump" > "$work/restore-broken.log"
refused $? "$work/restore-broken.log" "is duplicated" "a restore whose list keeps the table Stores, and with it its rows, fails when its primary key comes back"
if [ "$(sql_count 'SELECT count(*) FROM "Stores"')" = "$stores" ] && [ "$(sql_count 'SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal')" = "$triggers" ]; then ok "the failed restore left the database as it was"; else ko "the failed restore changed the database: stores=$(sql_count 'SELECT count(*) FROM "Stores"') triggers=$(sql_count 'SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal')"; fi
: > "$work/empty.list"
remote restore --list "$work/empty.list" "$work/plain.dump" > "$work/restore-empty.log"
refused $? "$work/restore-empty.log" "names no entry" "restore refuses a list that names no entry"
remote restore --clean --list "$work/no-comments.list" "$work/plain.dump" > "$work/restore-list.log"
check $? "stack.sh restore --clean with a list"
grep -qF "restored plain.dump with a list of $((total - notes)) entries" "$work/restore-list.log" && ok "the restore says how many entries its list names" || ko "the restore said: $(tail -n 1 "$work/restore-list.log" | cut -c1-140)"
if [ "$(sql_count "SELECT count(*) FROM pg_description d JOIN pg_class c ON c.oid = d.objoid WHERE c.relnamespace = 'public'::regnamespace")" = 0 ]; then ok "the comments were left out"; else ko "the comments came back with a list that leaves them out"; fi
[ "$(sql_count 'SELECT count(*) FROM "Stores"')" = "$stores" ] && ok "the data came back with the list" || ko "the stores did not come back"
remote restore --clean "$work/plain.dump" > "$work/restore-plain.log"
check $? "stack.sh restore --clean without a list"
[ "$(sql_count "SELECT count(*) FROM pg_description d JOIN pg_class c ON c.oid = d.objoid WHERE c.relnamespace = 'public'::regnamespace")" = "$comments" ] && ok "without the list the comments come back" || ko "the comments did not come back"
remote start > "$work/start2.log"
check $? "stack.sh start"
release smoke live > "$work/smoke6.log"
check $? "smokes on the live hosts after the restores"
printf 'REVOKE SELECT ON TABLE public."PlatformFiscalIssuers" FROM arggon_app;\n' > "$work/unreadable.sql"
remote sql "$work/unreadable.sql" > "$work/unreadable.log"
check $? "a grant is taken from the API role"
remote doctor > "$work/doctor3.log"
if [ "$?" != 0 ] && grep -q '^FAIL  1 table(s) cannot be read by the API role: PlatformFiscalIssuers$' "$work/doctor3.log"; then ok "doctor names the table the API role cannot read"; else ko "doctor with an unreadable table: $(grep '^FAIL' "$work/doctor3.log" | tr '\n' ' ' | cut -c1-200)"; fi
printf 'GRANT SELECT ON TABLE public."PlatformFiscalIssuers" TO arggon_app;\n' > "$work/readable.sql"
remote sql "$work/readable.sql" > "$work/readable.log"
check $? "the grant is given back"
remote doctor > "$work/doctor4.log"
rc=$?
[ "$rc" = 0 ] && [ -z "$(grep '^FAIL' "$work/doctor4.log")" ] && ok "doctor finds no blocking problem once the API role reads every table" || ko "doctor after the grant came back: $(grep '^FAIL' "$work/doctor4.log" | tr '\n' ' ' | cut -c1-200)"

step "teardown"
ssh_stack "cd '$STACK_DIR/current/compose' && docker compose -p '$PROJECT' --profile blue --profile green --profile ops --env-file '$STACK_DIR/env/stack.env' down -v --remove-orphans" > "$work/down.log" 2>&1
check $? "the stack is gone"
ssh_stack "rm -rf '$STACK_DIR'"
echo
echo "stack-exercise: $pass passed, $fail failed"
exit $((fail > 0))
