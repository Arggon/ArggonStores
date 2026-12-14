#!/usr/bin/env bash
set -euo pipefail

STACK_DIR="${STACK_DIR:-/opt/arggonstores}"
PROJECT="${STACK_PROJECT:-arggonstores}"
self="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
if [ -d "$self/compose" ]; then base="$self/compose"; else base="$(cd "$self/../../compose/production" && pwd)"; fi
stack_file="$base/docker-compose.yml"
template="$base/Caddyfile.template"
env_file="$STACK_DIR/env/stack.env"
app_env_file="$STACK_DIR/env/app.env"
identity_file="$STACK_DIR/secrets/backup-age-identity"
certificate_dir="$STACK_DIR/secrets/dataprotection"
certificate_file="$certificate_dir/certificate.pfx"
edge_dir="$STACK_DIR/edge"
edge_file="$edge_dir/Caddyfile"
history_file="$STACK_DIR/state/history.log"
compose=(docker compose)
if [ -n "${COMPOSE:-}" ]; then read -r -a compose <<<"$COMPOSE"; fi
AGE_KEYGEN="${AGE_KEYGEN:-age-keygen}"
OPENSSL="${OPENSSL:-openssl}"

usage() {
  cat >&2 <<'USAGE'
usage: stack.sh init | seed | doctor | plan | backup | restore-verify | retire | cutover | rollback [blue|green]
                     | sql <file.sql>
                     | backup-image <name@sha256:...>
                     | backup-list | backup-tar <name.age>...
                     | pending --dbscripts <name@sha256:...>
                     | restore [--clean] [--no-privileges] [--list /path/file.list] <latest | db-*.age | /path/db-*.age | /path/file.dump>
                     | stop | start
                     | discard
                     | rotate-keys [--keep-clear-key]
                     |     backs up, creates a key protected with the certificate, stages the idle colour
                     |     and cuts over to it, re-protects every stored credential, then deletes the key
                     |     file in the clear; --keep-clear-key leaves that file on disk until a run
                     |     without it
                     |     A request that fetched its antiforgery token before the clear key
                     |     file is deleted can be refused once; its next one works
                     |     Stopped with a colour staged: stack.sh cutover, or stack.sh discard, then
                     |     rotate-keys again. Stopped at reprotect or verify: fix what the report
                     |     names and run rotate-keys again. A deleted key file comes back from the
                     |     backup the command took, keys-<stamp>.age: docs/runbooks/data-protection-key-rotation.md
                     | stage --api <name@sha256:...> --web <name@sha256:...> [--dbscripts <name@sha256:...>]
                             [--backup <name@sha256:...>]
                             [--expect-pending <id,...|none> --expect-last-applied <id|none> [--target <id>]]
USAGE
  exit 2
}

die() { echo "stack: $*" >&2; exit 1; }
say() { echo "stack: $*"; }
usage_or_die() { [ "$#" -gt 0 ] || usage; }

c() { "${compose[@]}" -p "$PROJECT" -f "$stack_file" --env-file "$env_file" "$@"; }

env_get() {
  [ -f "$env_file" ] || return 0
  tr -d '\r' < "$env_file" | awk -v k="$1" 'index($0, k"=")==1 {print substr($0, length(k)+2)}' | tail -n 1
}

env_set() {
  local tmp
  [ -d "$STACK_DIR/env" ] || die "$STACK_DIR/env does not exist; run init first"
  tmp="$(mktemp "$STACK_DIR/env/.stack.XXXXXX")"
  if [ -f "$env_file" ] && tr -d '\r' < "$env_file" | grep -q "^$1="; then
    tr -d '\r' < "$env_file" | awk -v k="$1" -v v="$2" 'index($0, k"=")==1 {print k"=" v; next} {print}' > "$tmp"
  else
    { [ -f "$env_file" ] && tr -d '\r' < "$env_file"; printf '%s=%s\n' "$1" "$2"; } > "$tmp"
  fi
  chmod 600 "$tmp"
  mv -f "$tmp" "$env_file"
}

history() {
  mkdir -p "$STACK_DIR/state"
  printf '%s %s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$*" >> "$history_file"
}

upper() { printf '%s' "$1" | tr '[:lower:]' '[:upper:]'; }

colour_of() {
  case "$1" in
    api-blue:8080 | web-blue:8080) echo blue ;;
    api-green:8080 | web-green:8080) echo green ;;
    *) return 1 ;;
  esac
}

other() { if [ "$1" = blue ]; then echo green; else echo blue; fi; }

live_colour() {
  local colour
  colour="$(colour_of "$(env_get API_UPSTREAM)")" || die "API_UPSTREAM in $env_file is not the upstream of a colour"
  echo "$colour"
}

colour_in_env() { colour_of "$(env_get "$1")" || echo "$2"; }

staged_colour() { colour_in_env STAGED_API_UPSTREAM "$1"; }

status_of() {
  local status
  status="$(docker inspect -f '{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{else}}none{{end}}' "$PROJECT-$1-1" 2>/dev/null | tr -d '\r' | grep . || true)"
  echo "${status:-absent absent}"
}

require_healthy() {
  local status
  status="$(status_of "$1")"
  [ "$status" = "running healthy" ] || die "$1 is '$status', want 'running healthy'"
}

short() { printf '%s' "$1" | sed -E 's/^.*@sha256:([0-9a-f]{12}).*/\1/'; }

digest_ref_re='^[A-Za-z0-9][A-Za-z0-9._:/-]*@sha256:[0-9a-f]{64}$'

render_edge() {
  local live="$1" staged="$2" options
  if [ "$(env_get STACK_TLS)" = internal ]; then options=local_certs; else options="email $(env_get ACME_EMAIL)"; fi
  CADDY_GLOBAL_OPTIONS="$options" SITE_ADDRESS="$(env_get SITE_ADDRESS)" API_ADDRESS="$(env_get API_ADDRESS)" \
    REL_SITE_ADDRESS="$(env_get REL_SITE_ADDRESS)" REL_API_ADDRESS="$(env_get REL_API_ADDRESS)" \
    API_UPSTREAM="api-$live:8080" WEB_UPSTREAM="web-$live:8080" STAGED_API_UPSTREAM="api-$staged:8080" STAGED_WEB_UPSTREAM="web-$staged:8080" \
    envsubst '$CADDY_GLOBAL_OPTIONS $SITE_ADDRESS $API_ADDRESS $REL_SITE_ADDRESS $REL_API_ADDRESS $API_UPSTREAM $WEB_UPSTREAM $STAGED_API_UPSTREAM $STAGED_WEB_UPSTREAM' \
    < <(tr -d '\r' < "$template")
}

set_upstreams() {
  env_set API_UPSTREAM "api-$1:8080"
  env_set WEB_UPSTREAM "web-$1:8080"
  env_set STAGED_API_UPSTREAM "api-$2:8080"
  env_set STAGED_WEB_UPSTREAM "web-$2:8080"
}

apply_edge() {
  local live="$1" staged="$2" old_live old_staged candidate previous
  old_live="$(colour_in_env API_UPSTREAM "$live")"
  old_staged="$(colour_in_env STAGED_API_UPSTREAM "$staged")"
  mkdir -p "$edge_dir"
  [ -s "$edge_file" ] || { : > "$edge_file"; chmod 644 "$edge_file"; }
  candidate="$(mktemp "$edge_dir/.candidate.XXXXXX")"
  previous="$(mktemp "$edge_dir/.previous.XXXXXX")"
  cp "$edge_file" "$previous"
  render_edge "$live" "$staged" > "$candidate"
  if ! c exec -T edge caddy validate --config - --adapter caddyfile < "$candidate" > /dev/null 2>&1; then
    rm -f "$candidate" "$previous"
    die "Caddy rejected the new edge configuration; the running one is kept"
  fi
  cat "$candidate" > "$edge_file"
  set_upstreams "$live" "$staged"
  if ! c exec -T edge caddy reload --config /etc/caddy/Caddyfile --adapter caddyfile > /dev/null 2>&1; then
    cat "$previous" > "$edge_file"
    set_upstreams "$old_live" "$old_staged"
    c exec -T edge caddy reload --config /etc/caddy/Caddyfile --adapter caddyfile > /dev/null 2>&1 || true
    rm -f "$candidate" "$previous"
    die "Caddy could not reload; the previous edge configuration was restored"
  fi
  rm -f "$candidate" "$previous"
}

migrate() { c --profile ops run --rm --no-deps migrate "$@"; }

schema_summary() {
  migrate list 2>/dev/null | tr -d '\r' | grep -E '^(head|last-applied|pending-count):' | paste -sd' ' - || true
}

owner_check() {
  local rows
  rows="$(c exec -T postgres psql -X -U arggonstores_owner -d "$(env_get POSTGRES_DB)" -At \
    -c "SELECT tableowner || '.' || tablename FROM pg_tables WHERE schemaname = 'public' AND tableowner <> current_user AND NOT pg_has_role(current_user, tableowner, 'MEMBER')" \
    | tr -d '\r')"
  [ -z "$rows" ] || die "tables in public that the migrator does not own: $(printf '%s' "$rows" | paste -sd' ' -)"
}

new_secret() { "$OPENSSL" rand -hex 24; }

init() {
  local identity_recipient key
  case "$STACK_DIR" in /*[A-Za-z0-9._/-]*) ;; *) die "STACK_DIR must be an absolute path of letters, digits, '.', '_', '-' and '/': '$STACK_DIR'" ;; esac
  mkdir -p "$STACK_DIR/env" "$edge_dir" "$STACK_DIR/secrets" "$STACK_DIR/state" "$STACK_DIR/releases"
  chmod 700 "$STACK_DIR/env" "$STACK_DIR/secrets"
  if [ ! -s "$identity_file" ]; then
    identity_recipient="$("$AGE_KEYGEN" -o "$identity_file" 2>&1 | tr -d '\r' | sed -n 's/^Public key: //p' || true)"
    [ -n "$identity_recipient" ] || die "could not create the backup identity in $identity_file"
    chmod 400 "$identity_file"
    say "created the backup identity; keep a copy of $identity_file outside this host"
  else
    identity_recipient="$("$AGE_KEYGEN" -y "$identity_file" 2>/dev/null | tr -d '\r' | sed -n 's/^\(age1[A-Za-z0-9]*\)$/\1/p' || true)"
    [ -n "$identity_recipient" ] || die "could not read the backup identity in $identity_file"
  fi
  if [ ! -s "$env_file" ]; then
    umask 077
    tr -d '\r' < "$base/.env.example" | sed \
      -e "s#^STACK_DIR=.*#STACK_DIR=$STACK_DIR#" \
      -e "s#^APP_ENV_FILE=.*#APP_ENV_FILE=$app_env_file#" \
      -e "s#^POSTGRES_PASSWORD=.*#POSTGRES_PASSWORD=$(new_secret)#" \
      -e "s#^POSTGRES_OWNER_PASSWORD=.*#POSTGRES_OWNER_PASSWORD=$(new_secret)#" \
      -e "s#^POSTGRES_APP_PASSWORD=.*#POSTGRES_APP_PASSWORD=$(new_secret)#" > "$env_file"
    say "wrote $env_file with new database passwords; back it up"
  fi
  for key in SITE_ADDRESS API_ADDRESS REL_SITE_ADDRESS REL_API_ADDRESS PUBLIC_API_URL ACME_EMAIL STACK_TLS; do
    if [ -n "${!key:-}" ] && [ "$(env_get "$key")" != "${!key}" ]; then env_set "$key" "${!key}"; fi
  done
  if [ "$(env_get BACKUP_AGE_RECIPIENT)" != "$identity_recipient" ]; then env_set BACKUP_AGE_RECIPIENT "$identity_recipient"; fi
  if [ ! -e "$app_env_file" ]; then umask 077; : > "$app_env_file"; fi
  certificate
  if [ ! -s "$edge_file" ]; then
    render_edge "$(live_colour)" "$(staged_colour "$(live_colour)")" > "$edge_file"
    chmod 644 "$edge_file"
  fi
  say "ready: $STACK_DIR"
}

certificate() {
  mkdir -p "$certificate_dir"
  chmod 755 "$certificate_dir"
  if [ ! -e "$certificate_file" ]; then
    password="$(new_secret)"
    work="$(mktemp -d "$certificate_dir/.generate.XXXXXX")"
    if ! DP_CERT_PASSWORD="$password" "$OPENSSL" req -x509 -newkey rsa:3072 -nodes -sha256 -days 3650 \
      -subj /CN=arggonstores-dataprotection -keyout "$work/key.pem" -out "$work/cert.pem" > /dev/null 2>&1; then
      rm -rf "$work"
      die "openssl could not create the key material of the Data Protection certificate"
    fi
    if ! DP_CERT_PASSWORD="$password" "$OPENSSL" pkcs12 -export -inkey "$work/key.pem" -in "$work/cert.pem" \
      -name arggonstores-dataprotection -passout env:DP_CERT_PASSWORD -out "$work/certificate.pfx" > /dev/null 2>&1; then
      rm -rf "$work"
      die "openssl could not write the Data Protection certificate"
    fi
    mv -f "$work/certificate.pfx" "$certificate_file"
    rm -rf "$work"
    chmod 644 "$certificate_file"
    env_set DATA_PROTECTION_CERT_PASSWORD "$password"
    say "created the Data Protection certificate in $certificate_dir; its password went into $env_file"
  elif [ -f "$certificate_file" ] && [ -s "$certificate_file" ]; then
    [ -n "$(env_get DATA_PROTECTION_CERT_PASSWORD)" ] || die "there is no DATA_PROTECTION_CERT_PASSWORD in $env_file for the certificate in $certificate_dir; put it back, or remove the certificate and run init again"
  else
    die "$certificate_file exists but is not a usable file; remove it and run init again"
  fi
}

boot() { c up -d --wait --no-deps postgres edge > /dev/null; }

seed() {
  local live idle name="$PROJECT-seed" attempt
  require_env
  require_certificate
  live="$(live_colour)"
  idle="$(other "$live")"
  docker rm -f "$name" > /dev/null 2>&1 || true
  c --profile "$idle" run -d --rm --no-deps --name "$name" -e Database__SeedData=true "api-$idle" > /dev/null
  for attempt in $(seq 1 90); do
    if docker exec "$name" wget -qO- http://127.0.0.1:8080/health/live 2>/dev/null | grep -q '"Healthy"'; then
      docker rm -f "$name" > /dev/null
      history "seed"
      say "the default store, its users and the demo data are in place"
      return 0
    fi
    if [ "$(docker inspect -f '{{.State.Running}}' "$name" 2>/dev/null)" != true ]; then break; fi
    sleep 2
  done
  docker logs "$name" 2>&1 | tr -d '\r' | tail -n 20 >&2 || true
  docker rm -f "$name" > /dev/null 2>&1 || true
  die "the seeding API did not get healthy; SEED_DEFAULT_PASSWORD must be in the API settings"
}

backup() {
  require_backup_image
  require_certificate
  boot
  c --profile ops run --rm --no-deps backup dump
  c --profile ops run --rm --no-deps backup sync
  c --profile ops run --rm --no-deps backup prune
}

backup_list() {
  require_backup_image
  require_certificate
  c --profile ops run --rm --no-deps -T --entrypoint sh backup -c 'cd /backups && for f in *.age; do [ -f "$f" ] || continue; printf "%s\t%s\t%s\n" "$f" "$(stat -c %s "$f")" "$(sha256sum "$f" | cut -d" " -f1)"; done'
}

backup_tar() {
  local name
  usage_or_die "$@"
  for name in "$@"; do
    printf '%s' "$name" | grep -Eq '^[A-Za-z0-9][A-Za-z0-9._-]*\.age$' || die "$name is not the name of a backup of this stack"
  done
  require_backup_image
  require_certificate
  c --profile ops run --rm --no-deps -T --entrypoint sh backup -c "cd /backups && tar -cf - -- $*"
}

require_env() { [ -f "$env_file" ] || die "$env_file does not exist; run init first"; }

require_certificate() {
  [ -n "$(env_get DATA_PROTECTION_CERT_PASSWORD)" ] || die "there is no DATA_PROTECTION_CERT_PASSWORD in $env_file for the Data Protection certificate, and nothing of the stack can run without it: run init first, then try again"
  [ -f "$certificate_file" ] && [ -s "$certificate_file" ] || die "there is no certificate for the Data Protection key ring in $certificate_dir, so the API would start writing keys in the clear: run init first, then try again"
}

require_backup_image() {
  require_env
  printf '%s' "$(env_get BACKUP_IMAGE)" | grep -Eq "$digest_ref_re" || die "there is no backup image on this host yet: run a dry run of deploy.yml for the commit, or record it with: stack.sh backup-image <name@sha256:...>"
}

stage() {
  local api="" web="" dbscripts="" backup="" expect_pending="" expect_last="" target="" live idle image migrate_args=()
  usage_or_die "$@"
  while [ "$#" -gt 0 ]; do
    case "$1" in
      --api) api="${2:-}"; shift 2 ;;
      --web) web="${2:-}"; shift 2 ;;
      --dbscripts) dbscripts="${2:-}"; shift 2 ;;
      --backup) backup="${2:-}"; shift 2 ;;
      --expect-pending) expect_pending="${2:-}"; shift 2 ;;
      --expect-last-applied) expect_last="${2:-}"; shift 2 ;;
      --target) target="${2:-}"; shift 2 ;;
      *) usage ;;
    esac
  done
  for image in "$api" "$web" "${dbscripts:-}" "${backup:-}"; do
    [ -n "$image" ] || continue
    printf '%s' "$image" | grep -Eq "$digest_ref_re" || die "images are deployed by digest (name@sha256:<64 hex>), got '$image'"
  done
  if [ -z "$expect_pending" ] && [ -n "$expect_last" ] || [ -n "$expect_pending" ] && [ -z "$expect_last" ]; then usage; fi
  require_env
  require_certificate
  live="$(live_colour)"
  idle="$(other "$live")"
  say "live=$live; staging $idle"
  [ -z "$dbscripts" ] || env_set DBSCRIPTS_IMAGE "$dbscripts"
  [ -z "$backup" ] || env_set BACKUP_IMAGE "$backup"
  printf '%s' "$(env_get BACKUP_IMAGE)" | grep -Eq "$digest_ref_re" || die "there is no backup image yet; stage with --backup <name@sha256:...>"
  env_set "API_IMAGE_$(upper "$idle")" "$api"
  env_set "WEB_IMAGE_$(upper "$idle")" "$web"
  env_set "API_JOBS_$(upper "$idle")" false
  env_set ROLLBACK_TO ""
  c --profile "$live" --profile "$idle" --profile ops pull --quiet "api-$idle" "web-$idle" migrate backup
  boot
  c --profile ops run --rm --no-deps backup dump
  if [ -n "$expect_pending" ]; then
    migrate_args=(migrate --expect-pending "$expect_pending" --expect-last-applied "$expect_last")
    [ -z "$target" ] || migrate_args+=(--target "$target")
    migrate "${migrate_args[@]}" || die "the migrations were not applied; the live colour was not touched"
  else
    if ! migrate verify; then
      migrate list 2>/dev/null | tr -d '\r' | grep -E '^(head|last-applied|pending):' | sed 's/^/stack: /' || true
      die "the schema is not what this build expects; stage again with --expect-pending <ids|none> --expect-last-applied <id|none>"
    fi
  fi
  owner_check || die "the migrations were applied but an object is not owned by the migrator; the live colour was not touched"
  c --profile "$live" --profile "$idle" up -d --wait --no-deps "api-$idle" "web-$idle" > /dev/null
  apply_edge "$live" "$idle"
  history "stage $idle api=$(short "$api") web=$(short "$web")"
  say "staged on $idle; smoke https://$(env_get REL_SITE_ADDRESS) and https://$(env_get REL_API_ADDRESS), then run cutover, or discard to abandon it"
}

pending() {
  local dbscripts="" override list last ids
  usage_or_die "$@"
  while [ "$#" -gt 0 ]; do
    case "$1" in
      --dbscripts) dbscripts="${2:-}"; shift 2 ;;
      *) usage ;;
    esac
  done
  [ -n "$dbscripts" ] || die "pending needs --dbscripts <name@sha256:...>"
  printf '%s' "$dbscripts" | grep -Eq "$digest_ref_re" || die "images are deployed by digest (name@sha256:<64 hex>), got '$dbscripts'"
  require_env
  require_certificate
  case "$(status_of postgres)" in running*) ;; *) c up -d --wait --no-deps postgres > /dev/null ;; esac
  override="$(mktemp "$STACK_DIR/env/.pending.XXXXXX")"
  trap 'rm -f "${override:-}"' EXIT
  printf 'DBSCRIPTS_IMAGE=%s\n' "$dbscripts" > "$override"
  with_image() { "${compose[@]}" -p "$PROJECT" -f "$stack_file" --env-file "$env_file" --env-file "$override" --profile ops run --rm --no-deps migrate "$@"; }
  if with_image verify > /dev/null 2>&1; then
    say "the schema is what this build expects; stage needs no expectations"
    rm -f "$override"
    return 0
  fi
  if ! list="$(with_image list 2>/dev/null | tr -d '\r')"; then die "the migrations could not be listed; is the database up?"; fi
  printf '%s\n' "$list" | grep -E '^(head|last-applied|pending):' | sed 's/^/stack: /'
  last="$(printf '%s\n' "$list" | sed -n 's/^last-applied: //p')"
  ids="$(printf '%s\n' "$list" | sed -n 's/^pending: //p' | paste -sd, -)"
  [ -n "$last" ] || die "the list printed no last-applied line"
  say "expect: --expect-pending ${ids:-none} --expect-last-applied $last"
  rm -f "$override"
}

cutover() {
  local live staged previous
  require_env
  require_certificate
  live="$(live_colour)"
  staged="$(staged_colour "$live")"
  [ "$staged" != "$live" ] || die "nothing is staged: $live is live and the staged hosts point at it"
  require_healthy "api-$staged"
  require_healthy "web-$staged"
  previous=""
  case "$(status_of "api-$live")" in running*) previous="$live" ;; esac
  env_set "API_JOBS_$(upper "$staged")" true
  c --profile "$staged" up -d --wait --no-deps "api-$staged" > /dev/null \
    || die "$staged did not come back with its jobs on; the edge was not moved and still points at $live"
  apply_edge "$staged" "$staged"
  env_set ROLLBACK_TO "$previous"
  if [ -n "$previous" ]; then
    c --profile "$previous" stop "api-$previous" "web-$previous" > /dev/null 2>&1 || true
    say "live=$staged (was $previous); rollback with: stack.sh rollback $previous"
  else
    say "live=$staged; nothing was live before it, so there is nothing to roll back to yet"
  fi
  history "cutover ${previous:-none} -> $staged"
}

rollback() {
  local live target
  require_env
  live="$(live_colour)"
  target="${1:-$(other "$live")}"
  case "$target" in blue | green) ;; *) usage ;; esac
  [ "$#" -le 1 ] || usage
  [ "$target" != "$live" ] || die "$live is already live"
  require_certificate
  if [ "$(staged_colour "$live")" = "$target" ]; then
    die "$target is staged and waiting for its cutover; a rollback never promotes a staged release. Run cutover to make it live, or discard to abandon it"
  fi
  [ -n "$(env_get ROLLBACK_TO)" ] || die "nothing to roll back to: no colour was live before $live, or the release it held was replaced by a stage"
  [ "$target" = "$(env_get ROLLBACK_TO)" ] || die "$target is not the colour that was live before $live; that is $(env_get ROLLBACK_TO)"
  say "leaving $live for $target; migrations are never reverted ($(schema_summary))"
  c --profile "$live" --profile "$target" up -d --wait --no-deps "api-$target" "web-$target" > /dev/null
  apply_edge "$target" "$target"
  env_set ROLLBACK_TO "$live"
  c --profile "$live" stop "api-$live" "web-$live" > /dev/null 2>&1 || true
  history "rollback $live -> $target"
  say "live=$target"
}

discard() {
  local live staged
  require_env
  require_certificate
  live="$(live_colour)"
  staged="$(staged_colour "$live")"
  if [ "$staged" = "$live" ]; then say "nothing is staged: $live is live and the staged hosts point at it"; return 0; fi
  c --profile "$staged" stop "api-$staged" "web-$staged" > /dev/null 2>&1 || true
  apply_edge "$live" "$live"
  history "discard $staged"
  say "discarded the $staged stage; $live is live and nothing is staged"
}

retire() {
  local live idle refs=() ref repo id digest keep=" " in_use
  require_env
  require_certificate
  live="$(live_colour)"
  idle="$(other "$live")"
  [ "$(staged_colour "$live")" != "$idle" ] || die "$idle is staged and waiting for its cutover; run cutover, or discard to abandon it"
  c --profile "$idle" rm -sf "api-$idle" "web-$idle" > /dev/null 2>&1 || true
  for ref in API_IMAGE_BLUE API_IMAGE_GREEN WEB_IMAGE_BLUE WEB_IMAGE_GREEN DBSCRIPTS_IMAGE BACKUP_IMAGE; do
    ref="$(env_get "$ref")"
    printf '%s' "$ref" | grep -Eq "$digest_ref_re" || continue
    keep+="$ref "
    refs+=("${ref%@*}")
  done
  in_use="$(docker ps -aq | xargs -r docker inspect -f '{{.Image}}' | sed 's/^/ /')"
  docker image ls --no-trunc --format '{{.ID}} {{.Repository}} {{.Digest}}' | while read -r id repo digest; do
    case "$digest" in '' | '<none>') continue ;; esac
    case " ${refs[*]-} " in *" $repo "*) ;; *) continue ;; esac
    ref="$repo@$digest"
    case "$keep" in *" $ref "*) continue ;; esac
    case "$in_use" in *" $id"*) continue ;; esac
    docker image rm "$ref" > /dev/null 2>&1 || true
    say "removed $repo@$(short "$ref")"
  done
  history "retire $idle"
}

sql() {
  usage_or_die "$@"
  [ -f "$1" ] || die "$1 does not exist"
  require_env
  require_certificate
  c exec -T postgres psql -X -v ON_ERROR_STOP=1 -U arggonstores_owner -d "$(env_get POSTGRES_DB)" < <(tr -d '\r' < "$1")
}

plan() {
  local live
  require_env
  live="$(live_colour)"
  say "live=$live ($(status_of "api-$live") / $(status_of "web-$live")); staged=$(staged_colour "$live")"
  for ref in API_IMAGE_BLUE WEB_IMAGE_BLUE API_IMAGE_GREEN WEB_IMAGE_GREEN DBSCRIPTS_IMAGE BACKUP_IMAGE; do
    say "$ref=$(short "$(env_get "$ref")")"
  done
  say "schema: $(schema_summary)"
  [ -f "$history_file" ] && tail -n 5 "$history_file" | sed 's/^/stack: history /'
  say "rollback target=$(env_get ROLLBACK_TO | sed '/^$/s//none/')"
  say "the next stage targets $(other "$live")"
}

doctor() {
  local failures=0 key value live names
  check() {
    if [ "$1" = ok ]; then echo "ok    $2"
    elif [ "$1" = warn ]; then echo "warn  $2"
    else echo "FAIL  $2"; failures=$((failures + 1)); fi
  }
  docker compose version > /dev/null 2>&1 && check ok "docker compose $(docker compose version --short)" || check fail "docker compose is not available"
  docker info > /dev/null 2>&1 && check ok "docker daemon" || check fail "the docker daemon is not reachable"
  for tool in envsubst curl; do command -v "$tool" > /dev/null && check ok "$tool" || check fail "$tool is not installed"; done
  if [ -f "$env_file" ]; then
    check ok "env file present ($(stat -c %a "$env_file"))"
    [ "$(stat -c %a "$env_file")" = 600 ] || check warn "env file mode is $(stat -c %a "$env_file"), want 600"
    for key in STACK_DIR POSTGRES_DB POSTGRES_PASSWORD POSTGRES_OWNER_PASSWORD POSTGRES_APP_PASSWORD BACKUP_AGE_RECIPIENT SITE_ADDRESS API_ADDRESS REL_SITE_ADDRESS REL_API_ADDRESS PUBLIC_API_URL; do
      [ -n "$(env_get "$key")" ] || check fail "$key is empty in the env file"
    done
    [ "$(env_get STACK_DIR)" = "$STACK_DIR" ] || check fail "STACK_DIR in the env file is '$(env_get STACK_DIR)', this is '$STACK_DIR'"
    if [ "$(env_get STACK_TLS)" = internal ]; then check warn "internal certificates: never on a public host"; else [ -n "$(env_get ACME_EMAIL)" ] && check ok "ACME email" || check fail "ACME_EMAIL is empty"; fi
    c config --quiet > /dev/null 2>&1 && check ok "the stack file renders" || check fail "docker compose config rejects the stack"
  else
    check fail "$env_file is missing; run init first"
  fi
  if [ -f "$app_env_file" ]; then
    check ok "app env present ($(stat -c %a "$app_env_file"))"
    grep -qx 'Jwt__Secret=.\+' <(tr -d '\r' < "$app_env_file") && check ok "the API settings file has a JWT secret" || check warn "the API settings file has no JWT secret yet"
  else
    check warn "$app_env_file is missing until the first release"
  fi
  if [ -s "$identity_file" ]; then
    value="$(stat -c %a "$identity_file")"
    [ "$value" = 400 ] && check ok "the backup identity is 0400" || check warn "the backup identity is mode $value, want 400"
  else
    check fail "$identity_file is missing; run init"
  fi
  if [ -f "$certificate_file" ] && [ -s "$certificate_file" ] && [ -n "$(env_get DATA_PROTECTION_CERT_PASSWORD)" ]; then
    check ok "the Data Protection key ring is protected with a certificate at rest"
  else
    check fail "there is no Data Protection certificate with its password in $certificate_dir; new keys would be written in the clear: run init"
  fi
  if [ -n "$(env_get DATA_PROTECTION_PREVIOUS_CERT_PASSWORD)" ]; then
    check warn "a previous Data Protection certificate is configured for decryption only: the rotation is in progress"
  fi
  if printf '%s' "$(docker ps -q -f "name=^$PROJECT-postgres-1$")" | grep -q .; then
    check ok "postgres is up"
    live="$(live_colour)"
    if [ "$(status_of "api-$live")" = "running healthy" ]; then
      check ok "the live colour $live is healthy"
    else
      check warn "the live colour $live is '$(status_of "api-$live")'; no release is live yet or it is starting"
    fi
    if [ "$(status_of edge)" = "running healthy" ]; then check ok "the edge is healthy"; else check fail "the edge is '$(status_of edge)'"; fi
    if diff <(render_edge "$live" "$(staged_colour "$live")") <(tr -d '\r' < "$edge_file" 2>/dev/null) > /dev/null 2>&1; then
      check ok "the edge configuration matches the env file"
    else
      check fail "the edge configuration differs from what the env file would render; run stage or rollback"
    fi
    value="$(c exec -T postgres psql -X -U postgres -d "$(env_get POSTGRES_DB)" -At -c "SELECT count(*) FROM pg_roles WHERE rolname IN ('arggonstores_owner', 'arggon_app', 'arggonstores_app')" 2>/dev/null | tr -d '\r')"
    [ "$value" = 3 ] && check ok "the three database roles exist" || check fail "expected 3 database roles, found '${value:-0}'"
    value="$(c exec -T postgres psql -X -U postgres -d "$(env_get POSTGRES_DB)" -At -F '|' -c "SELECT (SELECT count(*) FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p') AND NOT has_table_privilege('arggon_app', c.oid, 'SELECT')), (SELECT count(*) FROM pg_default_acl d WHERE d.defaclrole = 'arggonstores_owner'::regrole AND d.defaclnamespace = 'public'::regnamespace AND d.defaclobjtype = 'r' AND EXISTS (SELECT 1 FROM aclexplode(d.defaclacl) x WHERE x.grantee = 'arggon_app'::regrole))" 2>/dev/null | tr -d '\r')"
    if printf '%s' "$value" | grep -Eq '^[0-9]+\|[0-9]+$'; then
      if [ "${value%%|*}" = 0 ]; then
        check ok "the API role can read every table"
      else
        names="$(c exec -T postgres psql -X -U postgres -d "$(env_get POSTGRES_DB)" -At -c "SELECT string_agg(c.relname, ', ' ORDER BY c.relname) FROM pg_class c WHERE c.relnamespace = 'public'::regnamespace AND c.relkind IN ('r', 'p') AND NOT has_table_privilege('arggon_app', c.oid, 'SELECT')" 2>/dev/null | tr -d '\r')"
        check fail "${value%%|*} table(s) cannot be read by the API role: ${names:-unknown}"
      fi
      if [ "${value##*|}" = 0 ]; then
        check fail "arggonstores_owner grants nothing by default in public: the tables the next migration creates cannot be read by the API role"
      else
        check ok "the tables the owner creates come with grants for the API role"
      fi
    else
      check fail "the grants of the API role could not be read"
    fi
    value="$(schema_summary)"
    case "$value" in *"pending-count: 0"*) check ok "schema $value" ;; *) check fail "schema ${value:-unknown: the db-scripts image could not list it}" ;; esac
    printf '%s' "$(c --profile ops run --rm --no-deps --entrypoint sh backup -c 'ls -1t /backups/db-*.age 2>/dev/null | head -n 1' 2>/dev/null | tr -d '\r' | tail -n 1)" | grep -q . \
      && check ok "a backup exists" || check warn "no backup yet; run backup"
  else
    check warn "postgres is not up; run: docker compose … up -d --wait postgres edge"
  fi
  value="$(df -Pk "$(docker info -f '{{.DockerRootDir}}' 2>/dev/null | tr -d '\r')" 2>/dev/null | awk 'NR==2 {print int($4 / 1048576)}')"
  [ -n "$value" ] && [ "$value" -ge 5 ] && check ok "free disk for docker: ${value} GiB" || check fail "less than 5 GiB free for docker (${value:-unknown} GiB)"
  if [ -d /run/systemd/system ] && command -v systemctl > /dev/null; then
    systemctl is-enabled arggonstores-backup.timer > /dev/null 2>&1 && check ok "the backup timer is enabled" || check warn "the backup timer is not enabled; run provision-host.sh"
  fi
  [ "$failures" = 0 ] && say "doctor found no blocking problem" || die "doctor found $failures blocking problem(s)"
}

restore_verify() {
  require_backup_image
  require_certificate
  boot
  c --profile ops run --rm --no-deps backup verify
}

stop() {
  require_env
  require_certificate
  c --profile blue --profile green stop api-blue web-blue api-green web-green > /dev/null
  say "stopped every API and Web; the edge answers errors until start"
}

start() {
  local live
  require_env
  require_certificate
  live="$(live_colour)"
  boot
  c --profile "$live" up -d --wait --no-deps "api-$live" "web-$live" > /dev/null
  history "start $live"
  say "live=$live ($(status_of "api-$live"))"
}

restore() {
  local file="" list="" name="" listname="" entries="" args=() colour mount=()
  usage_or_die "$@"
  while [ "$#" -gt 0 ]; do
    case "$1" in
      --clean | --no-privileges) args+=(-e "RESTORE_$(printf '%s' "${1#--}" | tr '[:lower:]-' '[:upper:]_')=1"); shift ;;
      --list) [ -z "$list" ] && [ "$#" -gt 1 ] || usage; list="$2"; shift 2 ;;
      -*) usage ;;
      *) [ -z "$file" ] || usage; file="$1"; shift ;;
    esac
  done
  [ -n "$file" ] || die "restore needs the dump to restore: restore [--clean] [--no-privileges] [--list /path/file.list] <latest | db-*.age | /path/db-*.age | /path/file.dump>"
  require_certificate
  if [ -n "$list" ]; then
    case "$list" in /*) ;; *) die "the list must be an absolute path: $list" ;; esac
    [ "$(basename "$list")" != "$(basename "$file")" ] || die "the list and the dump must not have the same name"
    [ -f "$list" ] || die "$list does not exist"
    entries="$(grep -c '^[0-9]' "$list" || true)"
    [ "$entries" -gt 0 ] || die "$list names no entry of the dump: a line starts with the number of an entry, and a line that starts with a semicolon is a comment"
  fi
  case "$file" in
    /*.age | /*.dump)
      [ -f "$file" ] || die "$file does not exist"
      mount=(-v "$file:/restore/$(basename "$file"):ro")
      ;;
    latest | db-*.age) mount=(-v "${PROJECT}_backups:/restore:ro") ;;
    *) die "a dump is latest, the name of a dump of this stack (db-*.age), or an absolute path that ends in .age or .dump" ;;
  esac
  require_backup_image
  for colour in blue green; do
    case "$(status_of "api-$colour")" in running*) die "api-$colour is running; restore only into a database that no API is using" ;; esac
  done
  case "$(status_of postgres)" in running*) ;; *) c up -d --wait --no-deps postgres > /dev/null ;; esac
  if [ "$file" = latest ]; then
    file="$(c --profile ops run --rm --no-deps --entrypoint sh backup -c 'ls -1t /backups/db-*.age 2>/dev/null | head -n 1' | tr -d '\r' | tail -n 1)"
    [ -n "$file" ] || die "no dump was found in the backups of the stack; run backup first"
  fi
  name="$(basename "$file")"
  if [ -n "$list" ]; then
    listname="$(basename "$list")"
    c --profile ops run --rm --no-deps "${args[@]}" "${mount[@]}" -v "$list:/restore/$listname:ro" backup restore-file "/restore/$name" "/restore/$listname"
    history "restore $name with a list of $entries entries"
    say "restored $name with a list of $entries entries; run doctor, then stage a release"
  else
    c --profile ops run --rm --no-deps "${args[@]}" "${mount[@]}" backup restore-file "/restore/$name"
    history "restore $name"
    say "restored $name; run doctor, then stage a release"
  fi
}

backup_image() {
  usage_or_die "$@"
  [ "$#" = 1 ] || usage
  printf '%s' "$1" | grep -Eq "$digest_ref_re" || die "the backup image is deployed by digest (name@sha256:<64 hex>), got '$1'"
  require_env
  env_set BACKUP_IMAGE "$1"
  history "backup-image"
  say "the backups and the restores of this host use $1"
}

rotation_report=""

rotation_phase() {
  local colour="$1" phase="$2" output rc=0 lines
  shift 2
  output="$(c --profile "$colour" run --rm --no-deps -T "api-$colour" --rotate-data-protection-keys "$phase" "$@")" || rc=$?
  rotation_report="$(printf '%s\n' "$output" | tr -d '\r' | sed -n 's/^ROTATION-REPORT: //p')"
  lines="$(printf '%s\n' "$rotation_report" | grep -c . || true)"
  [ "$lines" = 1 ] || die "the $phase of the key rotation printed $lines report line(s) and exited with $rc; the logs of the API above say why"
  printf '%s' "$rotation_report" | jq -e --arg phase "$phase" 'type == "object" and .phase == $phase' > /dev/null 2>&1 || die "the $phase of the key rotation printed a line after ROTATION-REPORT: that is not the JSON report of that phase: $(printf '%s' "$rotation_report" | head -c 120)"
  rotation_step=$((rotation_step + 1))
  printf '%s\n' "$rotation_report" > "$rotation_reports/$rotation_step-$phase.json"
  return "$rc"
}

rotation_field() { printf '%s' "$1" | jq -r "$2"; }

backup_names() {
  c --profile ops run --rm --no-deps -T --entrypoint sh backup -c 'ls -1 /backups 2>/dev/null | grep -E "\.age$" | sort' 2>/dev/null | tr -d '\r' | sort
}

mp_lines() {
  printf '%s' "$1" | jq -r '.mercadoPago.stores[] | "\(.storeId)\t\(.httpStatus // "no answer")\(if .idMatches == true then ", the id matches" elif .idMatches == false then ", the id differs" else "" end)\(if .error then ", " + .error else "" end)"' | sort
}

colour_alive() {
  local service
  for service in "api-$1" "web-$1"; do
    case "$(status_of "$service")" in running* | paused* | restarting*) return 0 ;; esac
  done
  return 1
}

rotate_keys() {
  local keep="" live idle previous api web schema before baseline reprotected after taken rc=0 undecryptable at_rest clear_left args=()
  while [ "$#" -gt 0 ]; do
    case "$1" in
      --keep-clear-key) [ -z "$keep" ] || usage; keep=1; shift ;;
      *) usage ;;
    esac
  done
  require_env
  require_certificate
  require_backup_image
  command -v jq > /dev/null || die "jq is not installed: the summary of the key rotation reads the reports of the API with it"
  live="$(live_colour)"
  idle="$(other "$live")"
  [ "$(staged_colour "$live")" != "$idle" ] || die "$idle is staged and waiting for its cutover; run cutover, or discard to abandon it"
  require_healthy "api-$live"
  schema="$(schema_summary)"
  case "$schema" in
    *"pending-count: 0"*) ;;
    *) die "the database has a migration to apply, or its schema cannot be listed (${schema:-nothing was listed}); bring the schema to what the release of the live colour expects, then try again" ;;
  esac
  say "rotating the Data Protection keys: live=$live"
  history "rotate-keys begin live=$live"
  rotation_reports="$STACK_DIR/state/rotate-keys/$(date -u +%Y%m%dT%H%M%SZ)"
  rotation_step=0
  mkdir -p "$rotation_reports"
  rotation_phase "$live" inspect || die "inspect exited with $? and reported $(rotation_field "$rotation_report" .outcome): nothing was changed"
  say "inspect: $rotation_report"
  before="$rotation_report"
  rotation_phase "$live" verify || true
  say "verify before the rotation: $rotation_report"
  baseline="$rotation_report"
  undecryptable="$(rotation_field "$baseline" '[.failures.items[] | select(.reason == "doesNotDecrypt" or .reason == "unparseable")] | length')"
  case "$undecryptable" in
    0) ;;
    *) die "$undecryptable stored value(s) of store(s) $(rotation_field "$baseline" '[.failures.items[] | select(.reason == "doesNotDecrypt" or .reason == "unparseable") | .storeId] | unique | join(", ")') do not decrypt before the rotation: the rotation cannot bring them back, so nothing was changed; have those stores save their credentials again" ;;
  esac
  say "taking a backup of the database and the key ring; if it fails, the rotation stops here and nothing was changed"
  taken="$(backup_names)"
  backup
  taken="$(comm -13 <(printf '%s\n' "$taken" | sort) <(backup_names) | paste -sd' ' -)"
  say "backups taken: ${taken:-the backup ran, but their names could not be listed}"
  history "rotate-keys backup ${taken:-unlisted}"
  rotation_phase "$live" create || rc=$?
  [ "$rc" = 0 ] || die "create exited with $rc and reported $(rotation_field "$rotation_report" .outcome): no colour was touched"
  say "create: $rotation_report"
  case "$(rotation_field "$rotation_report" .outcome)" in
    nothingToDo)
      say "nothing to rotate: the key that protects the stored credentials is already protected with the certificate, and the ring holds no key in the clear"
      history "rotate-keys nothing-to-do live=$live protecting=$(rotation_field "$rotation_report" .protectingKeyId)"
      return 0 ;;
    created | reused) ;;
    *) die "create reported $(rotation_field "$rotation_report" .outcome): no colour was touched" ;;
  esac
  api="$(env_get "API_IMAGE_$(upper "$live")")"
  web="$(env_get "WEB_IMAGE_$(upper "$live")")"
  for image in "$api" "$web"; do
    printf '%s' "$image" | grep -Eq "$digest_ref_re" || die "the env file does not record an image of $live by digest: '$image'"
  done
  say "staging the images of $live on $idle and cutting over to it, so that every API process loads the new key; if the stage or the cutover stops, $idle is staged: stack.sh discard abandons it, or stack.sh cutover finishes it, and rotate-keys runs again"
  stage --api "$api" --web "$web"
  cutover
  history "rotate-keys cutover $live -> $idle"
  previous="$live"
  live="$idle"
  idle="$(other "$live")"
  if colour_alive "$previous"; then
    say "$previous is still alive after the cutover; stopping it before any value is re-protected"
    c --profile "$previous" stop "api-$previous" "web-$previous" > /dev/null 2>&1 || true
    colour_alive "$previous" && die "$previous is still alive: its API keeps the old key in memory and would go on protecting with it once the clear key file is deleted, which leaves values that no fresh process can decrypt. Nothing was re-protected and nothing was deleted; $live is live: run stack.sh stop, then stack.sh start, then rotate-keys again"
  fi
  args=()
  [ -z "$keep" ] || args+=(--no-retire)
  rotation_phase "$live" reprotect "${args[@]}" || rc=$?
  say "reprotect: $rotation_report"
  [ "$rc" = 0 ] || die "reprotect exited with $rc and reported $(rotation_field "$rotation_report" .outcome): $live is live with the new key, every value it could re-protect is on it and nothing was deleted; the report above names what is missing: fix it and run rotate-keys again, which reuses the key"
  reprotected="$rotation_report"
  rotation_phase "$live" verify || rc=$?
  say "verify after the rotation: $rotation_report"
  [ "$rc" = 0 ] || die "verify exited with $rc and reported $(rotation_field "$rotation_report" .outcome): $live is live and the clear key file was deleted if reprotect retired it, but the rotation is not verified; the report above names what is missing: fix it and run rotate-keys again, which reuses the key, or bring the key file back from the backup the command took as the runbook describes"
  after="$rotation_report"
  at_rest="$(rotation_field "$after" '.protectingKeyAtRest // "unknown"')" || die "the verify after the rotation could not be read: $(printf '%s' "$after" | jq -r '.protectingKeyAtRest // "unknown"' 2>&1 | head -n 1 | cut -c1-160)"
  [ "$at_rest" = certificate ] || die "the rotation is not finished: in the verify the key that protects new values is '$at_rest' at rest, so a credential saved now would not be protected with the certificate; $live is live and nothing was deleted after the reprotect: read the report above, then run rotate-keys again"
  clear_left="$(rotation_field "$after" '[((.clearKeyIds[] | "key-" + . + ".xml"), (.unloadedKeyFiles[] | select(.atRest == "clear") | .file))] | unique | join(", ")')" || die "the verify after the rotation names its keys in the clear in a form this script cannot read; nothing was deleted after the reprotect: read the report above"
  if [ -z "$keep" ]; then
    [ -z "$clear_left" ] || die "the rotation is not finished: after the verify these key files are still in the clear on the volume: $clear_left. $live is live and every stored value is on a key protected with the certificate, so the reprotect did not delete them: read the reports above (clearKeysStillNamed, unloadedKeyFiles), then run rotate-keys again"
  fi
  history "rotate-keys done live=$live protecting=$(rotation_field "$after" .protectingKeyId) reprotected=$(rotation_field "$reprotected" .reprotected) removed=$(rotation_field "$reprotected" '.removedFiles | join(",")')"
  say "the keys are rotated and the rotation is verified"
  rc=0
  ( doctor ) || rc=$?
  say "rotate-keys summary"
  say "  protecting key: $(rotation_field "$before" '.protectingKeyId // "none"') ($(rotation_field "$before" '.protectingKeyAtRest // "unknown"')) before, $(rotation_field "$after" '.protectingKeyId // "none"') ($(rotation_field "$after" '.protectingKeyAtRest // "unknown"')) after"
  say "  values re-protected: $(rotation_field "$reprotected" .reprotected), with $(rotation_field "$reprotected" .compareAndSwapRetries) compare-and-swap retries"
  say "  values that decrypt: $(rotation_field "$baseline" '.values.total | "\(.decrypt) of \(.nonEmpty)"') before, $(rotation_field "$after" '.values.total | "\(.decrypt) of \(.nonEmpty)"') after"
  if [ -n "$keep" ]; then
    say "  key files removed: none, as asked with --keep-clear-key"
    if [ -n "$clear_left" ]; then
      say "  the clear key file is still on disk: $clear_left; another run of stack.sh rotate-keys without --keep-clear-key is needed to remove it"
    else
      say "  no key file is in the clear on the volume"
    fi
  else
    say "  key files removed: $(rotation_field "$reprotected" '.removedFiles | if length == 0 then "none" else join(", ") end')"
  fi
  say "  backups taken: ${taken:-their names could not be listed}"
  say "  reports kept in $rotation_reports"
  if [ -z "$(mp_lines "$baseline")$(mp_lines "$after")" ]; then
    say "  Mercado Pago: no store has Mercado Pago enabled with an access token"
  fi
  while IFS="$(printf '\t')" read -r store answer; do
    say "  Mercado Pago before, store $store: HTTP $answer"
  done < <(mp_lines "$baseline")
  while IFS="$(printf '\t')" read -r store answer; do
    say "  Mercado Pago after, store $store: HTTP $answer"
  done < <(mp_lines "$after")
  [ "$rc" = 0 ] || die "the rotation is done; what doctor found above is something else of the stack"
}

cmd="${1:-}"
[ "$#" -gt 0 ] && shift
case "$cmd" in
  init) init ;;
  seed) seed ;;
  doctor) doctor ;;
  plan) plan ;;
  stage) stage "$@" ;;
  pending) pending "$@" ;;
  cutover) cutover ;;
  rollback) rollback "$@" ;;
  discard) discard ;;
  retire) retire ;;
  backup) backup ;;
  backup-list) backup_list ;;
  backup-tar) backup_tar "$@" ;;
  restore-verify) restore_verify ;;
  restore) restore "$@" ;;
  backup-image) backup_image "$@" ;;
  rotate-keys) rotate_keys "$@" ;;
  stop) stop ;;
  start) start ;;
  sql) sql "$@" ;;
  *) usage ;;
esac
