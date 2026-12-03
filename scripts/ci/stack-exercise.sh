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
remote() { bash "$repo/scripts/deploy/release.sh" remote "$@" 2>&1 | sed "$noise" | tr -d '\r'; }
release() { bash "$repo/scripts/deploy/release.sh" "$@" 2>&1 | sed "$noise" | tr -d '\r'; }
host_state() { ssh_stack "cd '$STACK_DIR/current/compose' && docker compose -p '$PROJECT' --profile blue --profile green --profile ops --env-file '$STACK_DIR/env/stack.env' ps -a --format '{{.Service}} {{.State}}'" 2>/dev/null | sort | tr '\n' ';'; }

step "ship this commit, then install the stack directory over ssh"
commit="$(git -C "$repo" rev-parse HEAD)"
release ship "$commit" > "$work/ship.log"
check $? "release.sh ship"
ssh_stack "test -f '$STACK_DIR/current/stack.sh' && test -f '$STACK_DIR/current/compose/docker-compose.yml' && test -f '$STACK_DIR/current/compose/postgres-init/10-roles.sh' && test -L '$STACK_DIR/current'"
check $? "current points at a release with stack.sh and compose/"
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

step "first stage: refused without the expected migrations, then applied"
remote stage --api "$API" --web "$WEB" --dbscripts "$DB_SCRIPTS" --backup "$BACKUP" > "$work/stage1.log"
rc=$?
if [ "$rc" != 0 ] && grep -q "stage again with --expect-pending" "$work/stage1.log"; then ok "stage refuses a schema that is not what the build expects"; else ko "the first stage did not stop on the pending migrations"; fi
pending="$(grep '^stack: pending: ' "$work/stage1.log" | sed 's/^stack: pending: //' | paste -sd, -)"
last="$(grep '^stack: last-applied: ' "$work/stage1.log" | sed 's/^stack: last-applied: //')"
if [ -n "$pending" ]; then args=(--expect-pending "$pending"); else args=(--expect-pending none); fi
args+=(--expect-last-applied "${last:-none}")
remote stage --api "$API" --web "$WEB" "${args[@]}" > "$work/stage2.log"
check $? "stage with the expected migrations ($(printf '%s' "$pending" | tr ',' '\n' | grep -c .) applied)"
if [ -n "$pending" ]; then last="${pending##*,}"; fi
state="$(host_state)"
case "$state" in *"api-green running"*"web-green running"*) ok "green is staged and running" ;; *) ko "green is not running: $state" ;; esac

step "trust the internal certificates of the edge"
docker exec "$PROJECT-edge-1" cat /data/caddy/pki/authorities/local/root.crt > "$work/root.crt"
[ -s "$work/root.crt" ] || { echo "stack-exercise: the edge root certificate was not found" >&2; exit 1; }
mkdir -p "$work/bin"
resolve=""
for h in arggonstores.com api.arggonstores.com rel.arggonstores.com rel.api.arggonstores.com; do resolve="$resolve --resolve $h:443:${STACK_RESOLVE_IP:-127.0.0.1}"; done
printf '#!/usr/bin/env bash\nexec %s "$@" --cacert %s%s\n' "$(command -v curl)" "$work/root.crt" "$resolve" > "$work/bin/curl"
chmod 755 "$work/bin/curl"
export CURL="$work/bin/curl"

step "seed, cutover and smoke the live hosts"
remote seed > "$work/seed.log"
check $? "stack.sh seed"
remote cutover > "$work/cutover1.log"
check $? "the first cutover"
release smoke live > "$work/smoke1.log"
check $? "smokes on the live hosts"
docker inspect "$PROJECT-seed" > /dev/null 2>&1 && ko "the seeding container is still around" || ok "the seeding container is gone"

step "stage the other colour, cut over and roll back while polling the live hosts"
release poll-start "$work/poll.log" > "$work/poll-start.log"
check $? "the poller started"
sleep 2
remote stage --api "$API" --web "$WEB" --expect-pending none --expect-last-applied "$last" > "$work/stage3.log"
check $? "the second stage (blue)"
release smoke staged > "$work/smoke2.log"
check $? "smokes on the staged hosts"
remote cutover > "$work/cutover2.log"
check $? "the second cutover (blue live)"
release smoke live > "$work/smoke3.log"
check $? "smokes on the live hosts after the cutover"
remote rollback green > "$work/rollback.log"
check $? "rollback (green live again)"
release smoke live > "$work/smoke4.log"
check $? "smokes on the live hosts after the rollback"
release poll-stop "$work/poll.log" > "$work/poll-stop.log"
check $? "$(tail -n 1 "$work/poll-stop.log")"
state="$(host_state)"
case "$state" in *"api-blue exited"*"web-blue exited"*) ok "blue is stopped and kept for a fast rollback" ;; *) ko "blue should be stopped: $state" ;; esac

step "guards"
abort_on_fail=0
remote cutover > "$work/guard1.log"
[ $? != 0 ] && ok "cutover without a staged colour is refused" || ko "cutover without a staged colour was accepted"
remote stage --api "${API%@*}:tag" --web "$WEB" > "$work/guard2.log"
[ $? != 0 ] && ok "an image by tag is refused" || ko "an image by tag was accepted"
before="$(ssh_stack "tr -d '\r' < '$STACK_DIR/edge/Caddyfile' | sha256sum")"
ssh_stack "sed -i 's#^SITE_ADDRESS=.*#SITE_ADDRESS=bad host{#' '$STACK_DIR/env/stack.env'; STACK_DIR='$STACK_DIR' bash '$STACK_DIR/current/stack.sh' rollback blue" > "$work/guard3.log" 2>&1
rc=$?
ssh_stack "sed -i 's#^SITE_ADDRESS=.*#SITE_ADDRESS=arggonstores.com#' '$STACK_DIR/env/stack.env'"
if [ "$rc" = 0 ]; then ko "a broken edge configuration was accepted"; else ok "a broken edge configuration is refused: $(tail -n 1 "$work/guard3.log" | cut -c1-90)"; fi
[ "$(ssh_stack "tr -d '\r' < '$STACK_DIR/edge/Caddyfile' | sha256sum")" = "$before" ] && ok "the edge file was left alone" || ko "the edge file changed"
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
code="$(ssh_stack "curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1/")"
[ "$code" = 308 ] && ok "plain HTTP only redirects to HTTPS" || ko "plain HTTP answered $code, want 308"
docker stats --no-stream --format '{{.Name}} {{.MemUsage}}' | grep "$PROJECT-" | sed 's/^/stack-exercise: memory /'
remote doctor > "$work/doctor.log"
rc=$?
grep -E '^(FAIL|warn)' "$work/doctor.log" | sed 's/^/stack-exercise: doctor /'
[ "$rc" = 0 ] && [ -z "$(grep '^FAIL' "$work/doctor.log")" ] && ok "doctor finds no blocking problem" || ko "doctor: $(grep '^FAIL' "$work/doctor.log" | tr '\n' ' ' | cut -c1-200)"

step "teardown"
ssh_stack "cd '$STACK_DIR/current/compose' && docker compose -p '$PROJECT' --profile blue --profile green --profile ops --env-file '$STACK_DIR/env/stack.env' down -v --remove-orphans" > "$work/down.log" 2>&1
check $? "the stack is gone"
ssh_stack "rm -rf '$STACK_DIR'"
echo
echo "stack-exercise: $pass passed, $fail failed"
exit $((fail > 0))
