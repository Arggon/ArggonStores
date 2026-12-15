#!/usr/bin/env bash
set -uo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
images="${STACK_IMAGES:?STACK_IMAGES is the file with the API, DB_SCRIPTS and BACKUP image references}"
runbook="$repo/docs/runbooks/deploy-stack.md"
suffix="$$"
src_project="ringsrc$suffix"
dst_project="ringdst$suffix"
empty_volume="ringempty$suffix"
api_uid=1654
work="$(mktemp -d)"
src="$work/source"
dst="$work/new-host"
admin_user="admin"
admin_password="${EXERCISE_ADMIN_PASSWORD:-Exercise-Admin-Pass-1}"
pass=0
fail=0

ok() { pass=$((pass + 1)); echo "ok   $*"; }
ko() { fail=$((fail + 1)); echo "FAIL $*"; }
check() { if [ "$1" = 0 ]; then ok "$2"; else ko "$2"; fi; }
step() { echo "== $*"; }

for tool in docker openssl envsubst awk sed tar curl jq; do
  command -v "$tool" > /dev/null || { echo "key-ring-recovery: $tool is required" >&2; exit 1; }
done
. "$images"
for key in API DB_SCRIPTS BACKUP; do
  printf '%s' "${!key:-}" | grep -Eq '^[a-z0-9][a-z0-9._:/-]*@sha256:[0-9a-f]{64}$' || { echo "key-ring-recovery: $key is not an image by digest" >&2; exit 1; }
done
export BACKUP_IMAGE="$BACKUP"

compose() {
  local project="$1" dir="$2"
  shift 2
  docker compose -p "$project" -f "$repo/compose/production/docker-compose.yml" --env-file "$dir/env/stack.env" "$@"
}

cleanup() {
  docker rm -f "$src_project-legacy" > /dev/null 2>&1 || true
  compose "$src_project" "$src" --profile blue --profile green --profile ops down -v --remove-orphans > /dev/null 2>&1 || true
  compose "$dst_project" "$dst" --profile blue --profile green --profile ops down -v --remove-orphans > /dev/null 2>&1 || true
  docker volume rm "$empty_volume" > /dev/null 2>&1 || true
  rm -rf "$work"
}
trap cleanup EXIT

stack_of() {
  local dir="$1" project="$2"
  shift 2
  STACK_DIR="$dir" STACK_PROJECT="$project" STACK_TLS=internal bash "$repo/scripts/deploy/stack.sh" "$@"
}

in_volume() {
  local volume="$1"
  shift
  docker run --rm --user 0:0 -v "$volume" --entrypoint sh "$BACKUP_IMAGE" -c "$@"
}

rotation_report() {
  local project="$1" dir="$2" phase="$3"
  compose "$project" "$dir" --profile green run --rm --no-deps -T api-green --rotate-data-protection-keys "$phase" 2> /dev/null | tr -d '\r' | sed -n 's/^ROTATION-REPORT: //p'
}

snippet() {
  tr -d '\r' < "$runbook" | awk -v marker="$1" 'index($0, marker) == 1 { on = 1; next } on && /^```bash$/ { grab = 1; next } grab && /^```$/ { exit } grab { print }'
}

set_env() {
  local file="$1" key="$2" value="$3" tmp
  tmp="$(mktemp)"
  awk -v k="$key" -v v="$value" 'index($0, k "=") == 1 { print k "=" v; found = 1; next } { print } END { if (!found) print k "=" v }' "$file" > "$tmp"
  chmod 600 "$tmp"
  mv -f "$tmp" "$file"
}

step "a source host stores a credential protected by a clear key and takes a backup"
stack_of "$src" "$src_project" init > "$work/init-src.log" 2>&1
check $? "init on the source host"
tr -d '\r' < "$repo/compose/production/app.env.example" \
  | sed -e "s#^Jwt__Secret=.*#Jwt__Secret=recovery-exercise-value-with-more-than-32-characters#" \
        -e "s#^MercadoPagoApplication__ClientId=.*#MercadoPagoApplication__ClientId=1234#" \
        -e "s#^MercadoPagoApplication__ClientSecret=.*#MercadoPagoApplication__ClientSecret=exercise#" \
        -e "s#^MercadoPagoApplication__AccessToken=.*#MercadoPagoApplication__AccessToken=exercise#" \
        -e "s#^PlatformMercadoPago__AccessToken=.*#PlatformMercadoPago__AccessToken=exercise#" \
        -e "s#^PlatformMercadoPago__WebhookSecret=.*#PlatformMercadoPago__WebhookSecret=exercise#" \
        -e "s#^PosSettings__MercadoPago__WebhookSecret=.*#PosSettings__MercadoPago__WebhookSecret=exercise#" \
        -e "s#^SEED_DEFAULT_USERNAME=.*#SEED_DEFAULT_USERNAME=$admin_user#" \
        -e "s#^SEED_DEFAULT_PASSWORD=.*#SEED_DEFAULT_PASSWORD=$admin_password#" | grep -v '=$' > "$src/env/app.env"
chmod 600 "$src/env/app.env"
set_env "$src/env/stack.env" BACKUP_IMAGE "$BACKUP"
set_env "$src/env/stack.env" DBSCRIPTS_IMAGE "$DB_SCRIPTS"
set_env "$src/env/stack.env" API_IMAGE_GREEN "$API"
compose "$src_project" "$src" up -d --wait --no-deps postgres > "$work/src-postgres.log" 2>&1
check $? "source postgres is up"
pending_ids="$(compose "$src_project" "$src" --profile ops run --rm --no-deps migrate list 2> /dev/null | tr -d '\r' | sed -n 's/^pending: //p' | paste -sd, -)"
compose "$src_project" "$src" --profile ops run --rm --no-deps migrate migrate --expect-pending "${pending_ids:-none}" --expect-last-applied none > "$work/src-migrate.log" 2>&1
check $? "source database is migrated"
compose "$src_project" "$src" --profile green run -d --rm --no-deps --name "$src_project-legacy" -p 127.0.0.1:18186:8080 \
  -e Database__SeedData=true -e DataProtection__CertificatePath= -e Deployment__Mode=SelfHosted -e CloudFederation__Enabled=false api-green > "$work/src-legacy.log" 2>&1
check $? "an API without certificate starts and seeds the source host"
legacy_up=""
for _ in $(seq 1 60); do
  [ "$(curl -s -o /dev/null --max-time 5 -w '%{http_code}' http://127.0.0.1:18186/health/live 2> /dev/null)" = 200 ] && { legacy_up=1; break; }
  sleep 2
done
[ -n "$legacy_up" ] && ok "the source API without certificate is up" || { ko "the source API did not answer: $(docker logs "$src_project-legacy" 2>&1 | tail -n 5 | tr '\n' '|' | cut -c1-240)"; exit 1; }
jq -cn --arg u "$admin_user" --arg p "$admin_password" '{username:$u,password:$p}' \
  | curl -sS --max-time 20 -o "$work/login.json" -w '%{http_code}' -X POST -H 'Content-Type: application/json' --data-binary @- http://127.0.0.1:18186/api/auth/login > "$work/login.code"
token="$(jq -r '.accessToken // empty' "$work/login.json" 2> /dev/null)"
[ "$(cat "$work/login.code")" = 200 ] && [ -n "$token" ] && ok "the administrator logs in on the source API" || { ko "source login answered $(cat "$work/login.code")"; exit 1; }
printf 'Authorization: Bearer %s\n' "$token" > "$work/auth.hdr"
store="$(compose "$src_project" "$src" exec -T postgres sh -c 'psql -X -U postgres -d "$POSTGRES_DB" -At -c "SELECT \"StoreId\" FROM \"StoreSettings\" LIMIT 1"' 2> /dev/null | tr -d '\r')"
code="$(curl -sS --max-time 20 -o "$work/settings.json" -w '%{http_code}' -H @"$work/auth.hdr" "http://127.0.0.1:18186/api/stores/$store/settings")"
[ "$code" = 200 ] && ok "the administrator reads the store settings" || { ko "GET store settings answered $code"; exit 1; }
jq -c '{requireIndependentApprover, timezone, mercadoPagoWebhookSecret: "recovery-webhook-secret-1"}' "$work/settings.json" > "$work/settings-put.json"
code="$(curl -sS --max-time 20 -o "$work/settings-put.out" -w '%{http_code}' -X PUT -H 'Content-Type: application/json' -H @"$work/auth.hdr" --data-binary @"$work/settings-put.json" "http://127.0.0.1:18186/api/stores/$store/settings")"
[ "$code" = 200 ] && ok "the source store saves a webhook secret protected with a clear key" || { ko "PUT store settings answered $code"; exit 1; }
docker rm -f "$src_project-legacy" > /dev/null 2>&1
rotation_report "$src_project" "$src" create > "$work/src-create.json"
jq -e '.exitCode == 0 and .outcome == "created"' "$work/src-create.json" > /dev/null && ok "the source ring also holds a key protected with the certificate" || ko "source create: $(head -c 240 "$work/src-create.json")"
rotation_report "$src_project" "$src" inspect > "$work/src-inspect.json"
jq -e '.exitCode == 0 and .certificateConfigured and .protectingKeyAtRest == "certificate" and (.keys | length) == 2 and (.unloadedKeyFiles | length) == 0 and (.clearKeyIds | length) == 1 and .values.total.nonEmpty == 1 and .values.total.decrypt == 1 and .values.total.notDecrypting == 0 and .values.mercadoPagoWebhookSecretEncrypted.decrypt == 1' "$work/src-inspect.json" > /dev/null \
  && ok "source inspect sees one clear key, one encrypted key, and the stored webhook secret decrypting" \
  || ko "source inspect: $(head -c 300 "$work/src-inspect.json")"
compose "$src_project" "$src" --profile ops run --rm --no-deps backup dump > "$work/src-dump.log" 2>&1
check $? "the source host takes a backup of the database and the key ring"
stamp="$(stack_of "$src" "$src_project" backup-list 2> /dev/null | cut -f1 | sed -n 's/^keys-\(.*\)\.age$/\1/p' | tail -n 1)"
[ -n "$stamp" ] && ok "the source backup wrote keys-$stamp.age and db-$stamp.age" || { ko "no keys-*.age was written"; exit 1; }
in_volume "${src_project}_dataprotection_keys:/keys:ro" 'sha256sum /keys/key-*.xml | sort' > "$work/src-keys.sha256"
in_volume "${src_project}_backups:/backups:ro" "cat /backups/db-$stamp.age" > "$work/db-$stamp.age"
[ -s "$work/db-$stamp.age" ] && ok "the database dump is ready for the new host" || { ko "db-$stamp.age could not be copied"; exit 1; }

step "the key-listing snippet in the runbook reports clear, encrypted and unreadable files"
snippet "To see where the ring stands" | sed "s#arggonstores_dataprotection_keys#${src_project}_dataprotection_keys#g" > "$work/list.sh"
[ -s "$work/list.sh" ] && ok "the listing snippet was found in the runbook" || { ko "the listing snippet is not in the runbook"; exit 1; }
bash "$work/list.sh" > "$work/list.out" 2> "$work/list.err"
check $? "the listing runs as written"
[ "$(grep -c ' plaintext$' "$work/list.out")" = 1 ] && ok "the clear key is listed as plaintext" || ko "clear key listing: $(cat "$work/list.out")"
[ "$(grep -c ' encrypted$' "$work/list.out")" = 1 ] && ok "the encrypted key is listed as encrypted" || ko "encrypted key listing: $(cat "$work/list.out")"
sed 's#--user 0:0#--user 65534:65534#' "$work/list.sh" > "$work/list-unreadable.sh"
bash "$work/list-unreadable.sh" > "$work/list-unreadable.out" 2> "$work/list-unreadable.err"
if [ "$(grep -c ' unreadable$' "$work/list-unreadable.out")" = 2 ] && ! grep -q ' encrypted$' "$work/list-unreadable.out" && [ ! -s "$work/list-unreadable.err" ]; then
  ok "unreadable key files are listed as unreadable, never as encrypted, with no stderr noise"
else
  ko "unreadable listing: out=$(tr '\n' '|' < "$work/list-unreadable.out") err=$(tr '\n' '|' < "$work/list-unreadable.err")"
fi
docker volume create "$empty_volume" > /dev/null
snippet "To see where the ring stands" | sed "s#arggonstores_dataprotection_keys#$empty_volume#g" > "$work/list-empty.sh"
bash "$work/list-empty.sh" > "$work/list-empty.out" 2> "$work/list-empty.err"
[ "$?" = 0 ] && [ ! -s "$work/list-empty.out" ] && [ ! -s "$work/list-empty.err" ] && ok "an empty ring prints nothing" || ko "empty ring listing: $(cat "$work/list-empty.out" "$work/list-empty.err")"

step "a fresh host restores the database and recovers the ring as the runbook says"
compose "$src_project" "$src" --profile blue --profile green --profile ops down > /dev/null 2>&1
mkdir -p "$dst/secrets"
chmod 700 "$dst/secrets"
cp "$src/secrets/backup-age-identity" "$dst/secrets/backup-age-identity"
chmod 400 "$dst/secrets/backup-age-identity"
stack_of "$dst" "$dst_project" init > "$work/init-dst.log" 2>&1
check $? "init on the fresh host with the old backup identity"
cp "$src/env/app.env" "$dst/env/app.env"
chmod 600 "$dst/env/app.env"
set_env "$dst/env/stack.env" BACKUP_IMAGE "$BACKUP"
set_env "$dst/env/stack.env" DBSCRIPTS_IMAGE "$DB_SCRIPTS"
set_env "$dst/env/stack.env" API_IMAGE_GREEN "$API"
cmp -s "$src/secrets/dataprotection/certificate.pfx" "$dst/secrets/dataprotection/certificate.pfx" \
  && ko "the fresh host already holds the old certificate" || ok "the fresh host has its own certificate before recovery"
stack_of "$dst" "$dst_project" restore "$work/db-$stamp.age" > "$work/dst-restore.log" 2>&1
check $? "stack.sh restore loads the database dump on the fresh host"
docker run --rm --user 0:0 -v "${src_project}_backups:/from:ro" -v "${dst_project}_backups:/to" --entrypoint sh "$BACKUP_IMAGE" -c "cp /from/keys-$stamp.age /to/" > /dev/null 2>&1
check $? "keys-$stamp.age is present in the backups volume of the fresh host"
before_owner="$(in_volume "${dst_project}_dataprotection_keys:/keys:ro" 'stat -c "%u:%g" /keys' | tr -d '\r')"
[ "$before_owner" = "0:0" ] && ok "before recovery the fresh keys volume is still owned by root (no API has started yet)" || ko "expected 0:0 on fresh volume, got $before_owner"
password="$(sed -n 's/^DATA_PROTECTION_CERT_PASSWORD=//p' "$src/env/stack.env")"
set_env "$dst/env/stack.env" DATA_PROTECTION_CERT_PASSWORD "$password"
[ "$(sed -n 's/^DATA_PROTECTION_CERT_PASSWORD=//p' "$dst/env/stack.env")" = "$password" ] && ok "DATA_PROTECTION_CERT_PASSWORD from the old host is in stack.env" || ko "DATA_PROTECTION_CERT_PASSWORD was not updated"
mkdir -p "$dst/current"
cp "$repo/scripts/deploy/stack.sh" "$dst/current/stack.sh"
cp -r "$repo/compose/production" "$dst/current/compose"
mkdir -p "$work/bin"
cat > "$work/bin/ssh" <<'SH'
#!/usr/bin/env bash
for last; do :; done
exec bash -c "$last"
SH
chmod 755 "$work/bin/ssh"
snippet "### Recovering the ring on a new host" \
  | sed -e "s#<deploy user>@<host>#runner@localhost#g" \
        -e "s#/opt/arggonstores#$dst#g" \
        -e "s#arggonstores_dataprotection_keys#${dst_project}_dataprotection_keys#g" \
        -e "s#/tmp/ring#$work/ring#g" \
        -e "s#/tmp/keys.tar#$work/keys.tar#g" \
        -e "s#<stamp>#$stamp#g" \
        -e "s#<BACKUP_IMAGE>#$BACKUP_IMAGE#g" > "$work/recover.sh"
[ -s "$work/recover.sh" ] && ok "the recovery snippet was found in the runbook" || { ko "the recovery snippet is not in the runbook"; exit 1; }
PATH="$work/bin:$PATH" STACK_PROJECT="$dst_project" bash "$work/recover.sh" > "$work/recover.log" 2>&1
check $? "the recovery snippet runs to its end: $(tail -n 2 "$work/recover.log" | tr '\n' ' ' | cut -c1-200)"
[ ! -e "$work/ring" ] && [ ! -e "$work/keys.tar" ] && ok "the recovery snippet cleans up temporary files" || ko "the snippet left $work/ring or $work/keys.tar"

step "doctor and the API confirm the recovered ring on the fresh host"
cmp -s "$src/secrets/dataprotection/certificate.pfx" "$dst/secrets/dataprotection/certificate.pfx" \
  && ok "certificate.pfx matches the old host byte for byte" || ko "certificate.pfx differs from the old host"
[ "$(stat -c %a "$dst/secrets/dataprotection/certificate.pfx")" = 644 ] \
  && ok "certificate.pfx is 0644" || ko "certificate.pfx mode is $(stat -c %a "$dst/secrets/dataprotection/certificate.pfx")"
DP_PASSWORD="$password" openssl pkcs12 -in "$dst/secrets/dataprotection/certificate.pfx" -passin env:DP_PASSWORD -nokeys -noout > /dev/null 2>&1
check $? "the password in stack.env opens the recovered certificate"
in_volume "${dst_project}_dataprotection_keys:/keys:ro" 'stat -c "%u:%g %a" /keys; for f in /keys/key-*.xml; do stat -c "%u:%g %a" "$f"; done' | tr -d '\r' > "$work/dst-perms.out"
[ "$(head -n 1 "$work/dst-perms.out")" = "$api_uid:$api_uid 755" ] && [ "$(tail -n +2 "$work/dst-perms.out" | grep -cx "$api_uid:$api_uid 600")" = 2 ] \
  && ok "the keys directory and both key files belong to $api_uid:$api_uid with mode 0600" \
  || ko "recovered permissions: $(tr '\n' '|' < "$work/dst-perms.out")"
in_volume "${dst_project}_dataprotection_keys:/keys:ro" 'sha256sum /keys/key-*.xml | sort' > "$work/dst-keys.sha256"
cmp -s "$work/src-keys.sha256" "$work/dst-keys.sha256" \
  && ok "the recovered key files match the old host byte for byte" || ko "recovered key files differ from the old host"
compose "$dst_project" "$dst" up -d --wait --no-deps edge > "$work/dst-edge.log" 2>&1
check $? "the edge starts on the fresh host"
stack_of "$dst" "$dst_project" doctor > "$work/doctor.log" 2>&1
rc=$?
grep -E '^(FAIL|warn)' "$work/doctor.log" | sed 's/^/key-ring-recovery: doctor /'
[ "$rc" = 0 ] && [ -z "$(grep '^FAIL' "$work/doctor.log")" ] \
  && ok "doctor finds no blocking problem on the fresh host" \
  || ko "doctor failed (rc=$rc): $(grep '^FAIL' "$work/doctor.log" | tr '\n' ' ' | cut -c1-200)"
grep -q '^ok    the Data Protection key ring is protected with a certificate at rest$' "$work/doctor.log" \
  && ok "doctor reports the key ring as protected with a certificate at rest" || ko "doctor did not report the ring as protected"
rotation_report "$dst_project" "$dst" inspect > "$work/dst-inspect.json"
jq -e '.exitCode == 0 and .certificateConfigured and .protectingKeyAtRest == "certificate" and (.keys | length) == 2 and (.unloadedKeyFiles | length) == 0 and (.clearKeyIds | length) == 1 and .values.total.nonEmpty == 1 and .values.total.decrypt == 1 and .values.total.notDecrypting == 0 and .values.mercadoPagoWebhookSecretEncrypted.decrypt == 1' "$work/dst-inspect.json" > /dev/null \
  && ok "the API on the fresh host reads the recovered ring, loads the certificate, and decrypts the stored webhook secret" \
  || ko "fresh host inspect: $(head -c 350 "$work/dst-inspect.json")"
echo
echo "key-ring-recovery: $pass passed, $fail failed"
exit $((fail > 0))
