#!/usr/bin/env bash
set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
pass=0
fail=0
T="$(mktemp -d)"
trap 'rm -rf "$T"' EXIT
export T
LOG="$T/calls.log"
export LOG
: > "$LOG"

ok() { pass=$((pass + 1)); echo "ok   $*"; }
ko() { fail=$((fail + 1)); echo "FAIL $*"; }
has() { grep -qF -- "$1" "$LOG" && ok "$2" || ko "$2 (missing: $1)"; }
lacks() { grep -qF -- "$1" "$LOG" && ko "$2 (found: $1)" || ok "$2"; }
reset_log() { : > "$LOG"; }

in_order_at() {
  local file="$1" label="$2" spec at last=0
  shift 2
  for spec in "$@"; do
    at="$(grep -nF -- "${spec#*:}" "$file" | sed -n "${spec%%:*}p" | cut -d: -f1)"
    if [ -z "$at" ]; then ko "$label (missing: ${spec#*:})"; return; fi
    if [ "$at" -le "$last" ]; then ko "$label (out of order at: ${spec#*:})"; return; fi
    last="$at"
  done
  ok "$label"
}
in_order() { in_order_at "$LOG" "$@"; }

refuses() {
  local label="$1" pattern="$2" rc
  shift 2
  "$@" > "$out" 2>&1
  rc=$?
  if [ "$rc" = 0 ]; then ko "$label was accepted"
  elif grep -q -- "$pattern" "$out"; then ok "$label"
  else ko "$label (rc=$rc): $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
}

for tool in envsubst jq tar; do
  command -v "$tool" > /dev/null || { echo "stack-scripts: $tool is required" >&2; exit 1; }
done
mkdir -p "$T/bin"

cat > "$T/bin/docker" <<'SH'
#!/usr/bin/env bash
case "$*" in compose\ *\ up\ *) set -- "$@" "jobs=$(grep -E '^API_JOBS_' "$T/stack/env/stack.env" 2>/dev/null | sort | paste -sd, -)";; esac
printf '%s\n' "docker $*" >> "$LOG"
args="$*"
h() { printf "$1%.0s" $(seq 1 64); }
case "$args" in
  "compose version --short") echo 2.39.0 ;;
  "compose version") echo "Docker Compose version v2.39.0" ;;
  info) ;;
  "info -f "*) echo "$T" ;;
  "buildx imagetools inspect"*) echo "{\"digest\":\"sha256:$(h a)\"}" ;;
  inspect*)
    name="${@: -1}"
    case "$*" in
      *State.Running*) echo true ;;
      *{{.Image}}*) echo "sha256:$(h b)" ;;
      *)
        service="${name#arggonstores-}"
        service="${service%-1}"
        state="$(awk -v s="$service" '$1 == s {print $2, $3}' "$T/state" 2>/dev/null)"
        if [ -z "$state" ]; then echo; echo "Error: No such object: $name" >&2; exit 1; fi
        echo "$state" ;;
    esac ;;
  image\ ls*)
    printf 'sha256:%s localhost:5000/arggonstores-web sha256:%s\n' "$(h 2)" "$(h 5)"
    printf 'sha256:%s localhost:5000/arggonstores-db-scripts sha256:%s\n' "$(h 3)" "$(h 6)"
    printf 'sha256:%s localhost:5000/arggonstores-api sha256:%s\n' "$(h b)" "$(h 7)"
    printf 'sha256:%s docker.io/library/nginx sha256:%s\n' "$(h c)" "$(h d)"
    printf 'sha256:%s localhost:5000/arggonstores-api sha256:%s\n' "$(h e)" "$(h 1)" ;;
  'ps -q -f name=^arggonstores-postgres-1$') echo cafe ;;
  "ps -aq") echo deadbeef ;;
  rm\ * | image\ rm*) ;;
  compose\ *)
    case "$args" in
      *"--rotate-data-protection-keys "*)
        phase="${args#*--rotate-data-protection-keys }"
        phase="${phase%% *}"
        file="$T/rotate-$phase.json"
        if [ "$phase" = verify ]; then
          if [ -e "$T/rotate-verified" ]; then file="$T/rotate-after.json"; else : > "$T/rotate-verified"; fi
        fi
        printf 'info: a line the API wrote to stdout that is not the report\r\n  ROTATION-REPORT: {"phase":"indented"}\r\ndecoy\rROTATION-REPORT: {"phase":"glued"}\r\n'
        [ -z "${FAKE_ROTATE_SILENT:-}" ] || { echo 'Unhandled exception. System.Exception: the container died before its report' >&2; exit 1; }
        [ -z "${FAKE_ROTATE_JUNK:-}" ] || { printf 'ROTATION-REPORT: not the report\n'; exit 1; }
        printf 'ROTATION-REPORT: '
        cat "$file"
        printf '\r\n'
        [ -z "${FAKE_ROTATE_TWICE:-}" ] || { printf 'ROTATION-REPORT: '; cat "$file"; printf '\r\n'; }
        exit "$(jq -r .exitCode "$file")" ;;
      *" stop "*)
        stopped=""
        for service in $args; do
          case "$service" in api-blue | api-green | web-blue | web-green) ;; *) continue ;; esac
          case " ${FAKE_STOP_IGNORES:-} " in *" $service "*) continue ;; esac
          if case " ${FAKE_STOP_IGNORES_ONCE:-} " in *" $service "*) ! grep -qx "$service" "$T/stop-ignored-once" 2>/dev/null ;; *) false ;; esac; then
            echo "$service" >> "$T/stop-ignored-once"
            continue
          fi
          stopped="$stopped $service"
        done
        [ -n "$stopped" ] || exit 0
        awk -v s="$stopped" 'BEGIN { n = split(s, a, " "); for (i = 1; i <= n; i++) if (a[i] != "") gone[a[i]] = 1 } { if ($1 in gone) print $1, "exited"; else print }' "$T/state" > "$T/state.next" && mv "$T/state.next" "$T/state" ;;
      *" config --quiet") ;;
      *"count(*) FROM pg_roles"*) echo 3 ;;
      *"pg_default_acl"*) echo "${FAKE_GRANTS:-0|1}" ;;
      *"string_agg(c.relname"*) echo "${FAKE_UNREADABLE:-}" ;;
      *psql*)
        [ "${FAKE_OWNERS:-}" = 1 ] && echo someone.Else
        case "$args" in *"psql -X -v ON_ERROR_STOP=1"*) cat > "$T/sql-stdin" ;; esac ;;
      *"exec -T edge caddy validate --config -"*) cat > "$T/candidate"; exit "${FAKE_VALIDATE_RC:-0}" ;;
      *"exec -T edge caddy reload"*) echo reload >> "$T/reloads"; exit "${FAKE_RELOAD_RC:-0}" ;;
      *"run --rm --no-deps migrate verify")
        if [ -n "${FAKE_VERIFY_RC:-}" ]; then echo "FAILED: 2 migration(s) are pending: B, C."; echo "Nothing was changed."; exit "$FAKE_VERIFY_RC"; fi ;;
      *"run --rm --no-deps migrate list")
        printf 'head: H\nlast-applied: %s\napplied: A\n' "${FAKE_LAST_APPLIED:-A}"
        if [ -n "${FAKE_VERIFY_RC:-}" ]; then printf 'pending: B\npending: C\npending-count: 2\n'; else printf 'pending: none\npending-count: 0\n'; fi ;;
      *"run --rm --no-deps migrate migrate"*) exit "${FAKE_MIGRATE_RC:-0}" ;;
      *"ls -1 /backups 2>/dev/null | grep -E"*) sort "$T/backups" 2>/dev/null ;;
      *"--entrypoint sh backup"*) echo /backups/db-test.age ;;
      *"run --rm --no-deps backup dump")
        echo "backup: wrote /backups/db-test.age (1.2M)"
        n=$(( $(cat "$T/dumps" 2>/dev/null || echo 0) + 1 ))
        echo "$n" > "$T/dumps"
        printf 'db-%s.age\nkeys-%s.age\n' "$n" "$n" >> "$T/backups" ;;
    esac ;;
esac
exit 0
SH

cat > "$T/bin/openssl" <<'SH'
#!/usr/bin/env bash
n=$(( $(cat "$T/rand" 2>/dev/null || echo 0) + 1 ))
echo "$n" > "$T/rand"
case "$1" in
  req)
    key=""; cert=""
    while [ "$#" -gt 0 ]; do
      case "$1" in
        -keyout) key="$2"; shift 2 ;;
        -out) cert="$2"; shift 2 ;;
        *) shift ;;
      esac
    done
    printf 'fake-key-%s\n' "$n" > "$key"
    printf 'fake-cert-%s\n' "$n" > "$cert" ;;
  pkcs12)
    out=""
    while [ "$#" -gt 0 ]; do
      case "$1" in
        -out) out="$2"; shift 2 ;;
        *) shift ;;
      esac
    done
    printf 'fake-pfx-%s\n' "$n" > "$out" ;;
  *) printf '%s%x\n' "$(printf 'f%.0s' $(seq 1 44))" "$n" ;;
esac
SH

cat > "$T/bin/age-keygen" <<'SH'
#!/usr/bin/env bash
case "$1" in
  -o) printf 'AGE-SECRET-KEY-1TEST\n' > "$2"; echo "Public key: age1testrecipient" >&2 ;;
  -y) grep -q '^AGE-SECRET-KEY-1' "$2" && echo age1testrecipient ;;
  *) echo "flag provided but not defined: $1" >&2; exit 2 ;;
esac
SH

cat > "$T/bin/ssh" <<'SH'
#!/usr/bin/env bash
printf '%s\n' "ssh $*" >> "$LOG"
case "$*" in
  *"stack.sh' backup-list"*) [ -z "${FAKE_SSH_MANIFEST:-}" ] || printf '%s' "$FAKE_SSH_MANIFEST"; exit 0 ;;
  *"stack.sh' backup-tar "*)
    rest="${*##*backup-tar }"
    names=""
    for name in $rest; do
      case " ${FAKE_SSH_TAR_SKIP:-} " in *" $name "*) ;; *) names="$names$name " ;; esac
    done
    tar -cf - -C "$FAKE_SSH_BACKUP_DIR" $names
    exit 0 ;;
  *"tar -C "*) cat > "$T/ship.tar" ;;
  *"cat > "*) cat > "$T/app.env" ;;
esac
exit "${FAKE_SSH_RC:-0}"
SH

cat > "$T/bin/curl" <<'SH'
#!/usr/bin/env bash
printf '%s\n' "curl $*" >> "$LOG"
out=""
while [ "$#" -gt 0 ]; do
  case "$1" in
    -o) out="$2" ;;
    --data-binary) [ "$2" = @- ] && cat > "$T/login-body" ;;
  esac
  shift
done
if [ -n "$out" ] && [ "$out" != /dev/null ]; then printf '{"accessToken":"token-1"}\n' > "$out"; fi
printf '%s\n' "$(( $(cat "$T/curl-calls" 2>/dev/null || echo 0) + 1 ))" > "$T/curl-calls"
case " ${FAKE_POLL_FAIL_AT:-} " in *" $(cat "$T/curl-calls") "*) echo 502; exit 0 ;; esac
case " ${FAKE_POLL_REFUSE_AT:-} " in *" $(cat "$T/curl-calls") "*) echo '000 7 Failed to connect to arggonstores.com port 443: Connection refused'; exit 7 ;; esac
echo 200
SH

cat > "$T/bin/gh" <<'SH'
#!/usr/bin/env bash
printf '%s\n' "gh $*" >> "$LOG"
cat "$T/attestations.json"
SH

cat > "$T/bin/smoke.sh" <<'SH'
#!/usr/bin/env bash
printf 'smoke %s site=%s\n' "$*" "${SMOKE_SITE_FQDN:-}" >> "$LOG"
if [ "$1" = auth-read ]; then cat > "$T/auth-token"; fi
SH
case "$(uname -m)" in
  aarch64 | arm64) arch=arm64 ;;
  *) arch=amd64 ;;
esac
printf '#!/usr/bin/env bash\necho %s\n' "$arch" > "$T/bin/dpkg"
cat > "$T/bin/release" <<SH
#!/usr/bin/env bash
exec bash "$root/scripts/deploy/release.sh" "\$@"
SH
cat > "$T/bin/provision" <<SH
#!/usr/bin/env bash
export RELEASE="\${RELEASE:-$root}" PROVISION_OS_RELEASE="\${PROVISION_OS_RELEASE:-$T/os-release}" SSH_USER="\${SSH_USER:-deploy}"
exec bash "$root/scripts/deploy/provision-host.sh" "\$@"
SH
chmod 755 "$T/bin"/*

export PATH="$T/bin:$PATH"
export SSH=ssh CURL=curl GH=gh SMOKE_SCRIPT="$T/bin/smoke.sh"
export GITHUB_REPOSITORY=Arggon/ArggonStores GITHUB_REPOSITORY_OWNER=Arggon
export DEPLOY_HOST=stack.example.com DEPLOY_SSH_USER=deploy DEPLOY_STACK_DIR=/opt/arggonstores
export PUBLIC_ORIGIN=https://arggonstores.com PUBLIC_API_ORIGIN=https://api.arggonstores.com
export STAGED_ORIGIN=https://rel.arggonstores.com STAGED_API_ORIGIN=https://rel.api.arggonstores.com
export ADMIN_USERNAME=admin ADMIN_PASSWORD='p w d$1'
stack() { AGE_KEYGEN="$T/bin/age-keygen" OPENSSL="$T/bin/openssl" ACME_EMAIL="${ACME_EMAIL:-ops@arggonstores.com}" STACK_DIR="$T/stack" bash "$root/scripts/deploy/stack.sh" "$@"; }
digest() { printf 'localhost:5000/arggonstores-%s@sha256:%s' "$1" "$(printf "${2}%.0s" $(seq 1 64))"; }
all_healthy() { printf 'api-blue running healthy\nweb-blue running healthy\napi-green running healthy\nweb-green running healthy\nedge running healthy\n' > "$T/state"; }
upstreams() { tr -d '\r' < "$T/stack/env/stack.env" | grep -E '^(API_UPSTREAM|WEB_UPSTREAM|STAGED_API_UPSTREAM|STAGED_WEB_UPSTREAM)=' | sort | paste -sd' ' -; }
edge_hash() { tr -d '\r' < "$T/stack/edge/Caddyfile" | sha256sum; }
out="$(mktemp)"
API="$(digest api 1)"
WEB="$(digest web 2)"
: > "$T/state"
green_upstreams="API_UPSTREAM=api-green:8080 STAGED_API_UPSTREAM=api-green:8080 STAGED_WEB_UPSTREAM=web-green:8080 WEB_UPSTREAM=web-green:8080"
blue_upstreams="API_UPSTREAM=api-blue:8080 STAGED_API_UPSTREAM=api-blue:8080 STAGED_WEB_UPSTREAM=web-blue:8080 WEB_UPSTREAM=web-blue:8080"

echo "== stack.sh init"
stack init > "$out" 2>&1
if [ "$?" = 0 ]; then ok "init succeeds"; else ko "init: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
[ "$(stat -c %a "$T/stack/env/stack.env")" = 600 ] && ok "the env file is 0600" || ko "the env file mode is $(stat -c %a "$T/stack/env/stack.env")"
[ "$(stat -c %a "$T/stack/env/app.env")" = 600 ] && ok "the API settings file is created empty and 0600" || ko "the API settings file mode is $(stat -c %a "$T/stack/env/app.env")"
[ "$(stat -c %a "$T/stack/secrets/backup-age-identity")" = 400 ] && ok "the backup identity is created 0400" || ko "the backup identity mode is $(stat -c %a "$T/stack/secrets/backup-age-identity")"
grep -qx "STACK_DIR=$T/stack" "$T/stack/env/stack.env" && ok "STACK_DIR points at this directory" || ko "STACK_DIR in the env file"
grep -qx "APP_ENV_FILE=$T/stack/env/app.env" "$T/stack/env/stack.env" && ok "APP_ENV_FILE points at this directory" || ko "APP_ENV_FILE in the env file"
[ "$(grep -c 'PASSWORD=f' "$T/stack/env/stack.env")" = 4 ] && ok "the three database passwords and the certificate password were generated" || ko "the generated secrets are not four: $(grep -c 'PASSWORD=f' "$T/stack/env/stack.env")"
[ "$(grep 'PASSWORD=f' "$T/stack/env/stack.env" | sed 's/.*\(.\)$/\1/' | tr -d '\n')" = 1234 ] && ok "the four secrets differ" || ko "the secrets repeat: $(grep 'PASSWORD=f' "$T/stack/env/stack.env" | tr '\n' ' ')"
grep -qx 'BACKUP_AGE_RECIPIENT=age1testrecipient' "$T/stack/env/stack.env" && ok "the recipient of the new identity lands in the env file" || ko "the recipient is missing"
grep -qx 'ACME_EMAIL=ops@arggonstores.com' "$T/stack/env/stack.env" && ok "the ACME email is set" || ko "ACME_EMAIL"
[ "$(grep -c 'replace-with' "$T/stack/env/stack.env")" = 0 ] && ok "no example password is left" || ko "an example password is left in the env file"
grep -q '^email ops@arggonstores.com$' "$T/stack/edge/Caddyfile" && ok "the edge is rendered with the ACME email" || ko "the edge was not rendered at init"
[ "$(upstreams)" = "API_UPSTREAM=api-blue:8080 STAGED_API_UPSTREAM=api-blue:8080 STAGED_WEB_UPSTREAM=web-blue:8080 WEB_UPSTREAM=web-blue:8080" ] && ok "nothing is staged after init" || ko "the upstreams after init: $(upstreams)"
first_pw="$(grep '^POSTGRES_APP_PASSWORD=' "$T/stack/env/stack.env")"
stack init > "$out" 2>&1 && ok "a second init succeeds" || ko "a second init failed"
[ "$(grep '^POSTGRES_APP_PASSWORD=' "$T/stack/env/stack.env")" = "$first_pw" ] && ok "a second init keeps the passwords" || ko "a second init changed a password"
grep -qx 'BACKUP_AGE_RECIPIENT=age1testrecipient' "$T/stack/env/stack.env" && ok "a second init reads the identity it finds and keeps the recipient" || ko "a second init changed the recipient: $(grep '^BACKUP_AGE_RECIPIENT=' "$T/stack/env/stack.env")"
cp "$T/stack/secrets/backup-age-identity" "$T/identity.copy"
chmod u+w "$T/stack/secrets/backup-age-identity"
printf 'not a key\n' > "$T/stack/secrets/backup-age-identity"
refuses "init stops when the backup identity cannot be read" "could not read the backup identity" stack init
grep -qx 'BACKUP_AGE_RECIPIENT=age1testrecipient' "$T/stack/env/stack.env" && ok "an unreadable identity never empties the recipient" || ko "an unreadable identity emptied the recipient"
cat "$T/identity.copy" > "$T/stack/secrets/backup-age-identity"
chmod 400 "$T/stack/secrets/backup-age-identity"
STACK_DIR="$T/stack-internal" STACK_TLS=internal ACME_EMAIL=ops@arggonstores.com bash "$root/scripts/deploy/stack.sh" init > "$out" 2>&1
grep -qx 'local_certs' "$T/stack-internal/edge/Caddyfile" && ok "STACK_TLS=internal renders local_certs" || ko "STACK_TLS=internal was not honoured"
refuses "init refuses a relative STACK_DIR" "absolute path" env STACK_DIR=relative/path bash "$root/scripts/deploy/stack.sh" init

echo "== the Data Protection certificate"
[ "$(stat -c %a "$T/stack/secrets/dataprotection")" = 755 ] && ok "the certificate directory is 0755 so the API user reads it through the mount" || ko "the certificate directory mode is $(stat -c %a "$T/stack/secrets/dataprotection")"
[ "$(stat -c %a "$T/stack/secrets/dataprotection/certificate.pfx")" = 644 ] && ok "the certificate is 0644 inside a private directory" || ko "the certificate mode is $(stat -c %a "$T/stack/secrets/dataprotection/certificate.pfx")"
cert_hash="$(sha256sum < "$T/stack/secrets/dataprotection/certificate.pfx")"
cert_password="$(grep '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env" | cut -d= -f2)"
[ -n "$cert_password" ] && ok "init put the certificate password in the env file" || ko "the certificate password is missing from the env file"
stack init > "$out" 2>&1
if [ "$?" = 0 ]; then ok "a third init succeeds"; else ko "a third init failed"; fi
[ "$(sha256sum < "$T/stack/secrets/dataprotection/certificate.pfx")" = "$cert_hash" ] && ok "a second init keeps the certificate" || ko "a second init regenerated the certificate"
[ "$(grep '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env" | cut -d= -f2)" = "$cert_password" ] && ok "a second init keeps the certificate password" || ko "a second init changed the certificate password"
grep -rqF "$cert_password" "$T" --include='*.log' 2>/dev/null && ko "the certificate password leaked into a log" || ok "the certificate password never reaches the output"
stack doctor > "$out" 2>&1
grep -q '^ok    the Data Protection key ring is protected with a certificate at rest$' "$out" && ok "doctor reports the key ring as protected" || ko "doctor does not report the protection: $(grep -i 'data protection' "$out" | tr '\n' '|' | cut -c1-160)"
env_before="$(sha256sum < "$T/stack/env/stack.env")"
mv "$T/stack/secrets/dataprotection" "$T/certificate-away"
reset_log
refuses "stage is refused without the certificate" "run init first" stack stage --api "$API" --web "$WEB"
[ ! -s "$LOG" ] && ok "a stage without a certificate changes nothing" || ko "docker ran without a certificate"
[ "$(sha256sum < "$T/stack/env/stack.env")" = "$env_before" ] && ok "a stage without a certificate leaves the env file alone" || ko "a stage without a certificate changed the env file"
stack doctor > "$out" 2>&1
[ "$?" != 0 ] && grep -q '^FAIL  there is no Data Protection certificate' "$out" && ok "doctor fails without the certificate" || ko "doctor did not fail without the certificate"
stack init > "$out" 2>&1
[ "$(grep '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env" | cut -d= -f2)" != "$cert_password" ] && ok "init generates a fresh certificate after the directory disappears" || ko "init did not regenerate the certificate password"
rm -f "$T/stack/secrets/dataprotection/certificate.pfx"
mkdir "$T/stack/secrets/dataprotection/certificate.pfx"
refuses "init refuses a certificate path that is not a file" "not a usable file" stack init
rm -rf "$T/stack/secrets/dataprotection/certificate.pfx" "$T/certificate-away"
stack init > "$out" 2>&1
if [ "$?" = 0 ] && [ -s "$T/stack/secrets/dataprotection/certificate.pfx" ]; then ok "init regenerates the certificate once the unusable path is gone"; else ko "init did not recover: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log

echo "== a second init on an installed stack changes nothing"
[ "$(find "$T/stack/secrets/dataprotection" -name '*.pfx' | wc -l)" = 1 ] && ok "the stack keeps one certificate" || ko "the stack keeps $(find "$T/stack/secrets/dataprotection" -name '*.pfx' | wc -l) certificates"
[ "$(grep -c '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env")" = 1 ] && ok "the env file keeps one certificate password" || ko "the env file keeps $(grep -c '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env") certificate passwords"
stack_files="$(cd "$T/stack" && find env edge secrets state -type f -print0 | sort -z | xargs -0 sha256sum | sha256sum)"
stack init > "$out" 2>&1
if [ "$?" = 0 ]; then ok "a fourth init succeeds"; else ko "a fourth init failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
[ "$(cd "$T/stack" && find env edge secrets state -type f -print0 | sort -z | xargs -0 sha256sum | sha256sum)" = "$stack_files" ] && ok "a second init on an installed stack rewrites no file" || ko "a second init rewrote files of the stack"
reset_log

echo "== every command that runs compose names init without the password"
env_with_password="$(cat "$T/stack/env/stack.env")"
grep -v '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env" > "$T/stack/env/stack.stripped" && mv "$T/stack/env/stack.stripped" "$T/stack/env/stack.env"
chmod 600 "$T/stack/env/stack.env"
reset_log
refuses "stop names init without the password" "run init first" stack stop
[ ! -s "$LOG" ] && ok "nothing reached docker without the password" || ko "docker ran without the password"
refuses "restore names init without the password" "run init first" stack restore --clean latest
refuses "pending names init without the password" "run init first" stack pending --dbscripts "$(digest db-scripts 3)"
refuses "stage names init without the password before its first change" "run init first" stack stage --api "$API" --web "$WEB"
env_hash="$(sha256sum < "$T/stack/env/stack.env")"
[ "$(sha256sum < "$T/stack/env/stack.env")" = "$env_hash" ] && ok "the refused commands left the env file alone" || ko "a refused command changed the env file"
printf '%s\n' "$env_with_password" > "$T/stack/env/stack.env"
chmod 600 "$T/stack/env/stack.env"
stack stop > "$out" 2>&1
if [ "$?" = 0 ]; then ok "the commands run again once the password is back"; else ko "stop with the password back failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
refuses "backup refuses before a backup image is recorded" "there is no backup image on this host yet" stack backup
refuses "restore-verify refuses before a backup image is recorded" "there is no backup image on this host yet" stack restore-verify
refuses "restore refuses before a backup image is recorded" "there is no backup image on this host yet" stack restore --clean latest
lacks "run --rm" "nothing of the backup ran without a backup image"

echo "== stack.sh stage"
reset_log
refuses "an image by tag is refused before docker runs" "deployed by digest" stack stage --api "localhost:5000/arggonstores-api:tag" --web "$WEB"
[ ! -s "$LOG" ] && ok "nothing reached docker for the image by tag" || ko "docker ran for the image by tag"
stack stage --api "$API" --web "$WEB" --expect-pending a > "$out" 2>&1
[ "$?" = 2 ] && ok "one expectation without the other is a usage error" || ko "the expectations were accepted half given"
reset_log
refuses "the first stage without a backup image is refused" "no backup image yet" stack stage --api "$API" --web "$WEB"
[ ! -s "$LOG" ] && ok "nothing reached docker without a backup image" || ko "docker ran without a backup image"
refuses "backup-image refuses an image by tag" "deployed by digest" stack backup-image localhost:5000/arggonstores-backup:tag
stack backup-image > "$out" 2>&1
[ "$?" = 2 ] && ok "backup-image without an image prints the usage" || ko "backup-image without an image"
reset_log
stack backup-image "$(digest backup 9)" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "backup-image records the image"; else ko "backup-image: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
grep -qx "BACKUP_IMAGE=$(digest backup 9)" "$T/stack/env/stack.env" && ok "the backup image is in the env file" || ko "BACKUP_IMAGE was not recorded: $(grep '^BACKUP_IMAGE=' "$T/stack/env/stack.env")"
grep -q "backup-image" "$T/stack/state/history.log" && ok "recording the backup image is written to the history" || ko "the recorded backup image is not in the history"
[ -z "$(cat "$LOG")" ] && ok "recording a backup image runs nothing" || ko "recording a backup image ran: $(head -n 1 "$LOG" | cut -c1-120)"
reset_log
stack backup > "$out" 2>&1
if [ "$?" = 0 ]; then ok "backup runs once the image is recorded"; has "run --rm --no-deps backup dump" "backup dumps with the recorded image"; else ko "backup with a recorded image: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
reset_log
stack backup-list > "$out" 2>&1
if [ "$?" = 0 ]; then has "--entrypoint sh backup -c cd /backups && for f in *.age" "backup-list reads the backups of the volume through the backup image"; else ko "backup-list: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
stack backup-tar db-1.age keys-1.age > "$out" 2>&1
if [ "$?" = 0 ]; then has "--entrypoint sh backup -c cd /backups && tar -cf - -- db-1.age keys-1.age" "backup-tar writes one stream with the named backups"; else ko "backup-tar: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
refuses "backup-tar refuses a name that is not a backup" "is not the name of a backup" stack backup-tar ../etc/passwd
lacks "tar -cf" "nothing is streamed for a name that is refused"
stack backup-tar > "$out" 2>&1
[ "$?" = 2 ] && ok "backup-tar without names prints the usage" || ko "backup-tar without names"
reset_log
stack stage --api "$API" --web "$WEB" --dbscripts "$(digest db-scripts 3)" --backup "$(digest backup 4)" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "stage succeeds"; else ko "stage failed: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
grep -q '^stack: live=blue; staging green$' "$out" && ok "stage reports the live colour and the one it stages" || ko "stage output: $(tr '\n' '|' < "$out" | cut -c1-160)"
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile blue --profile green --profile ops pull --quiet api-green web-green migrate backup" "stage pulls the idle colour and the one-shot images"
has "up -d --wait --no-deps postgres edge" "stage boots postgres and the edge"
has "run --rm --no-deps backup dump" "stage takes a backup before touching the schema"
has "run --rm --no-deps migrate verify" "stage verifies the schema when no expectation is given"
has "exec -T postgres psql -X -U arggonstores_owner -d stores -At -c SELECT tableowner" "stage checks the table owners as the migrator"
has "up -d --wait --no-deps api-green web-green" "stage starts the idle colour"
has "caddy validate --config - --adapter caddyfile" "stage validates the new edge configuration before loading it"
has "caddy reload --config /etc/caddy/Caddyfile --adapter caddyfile" "stage reloads the edge"
lacks "stop api-blue" "stage never stops the live colour"
lacks "migrate migrate" "stage does not migrate when the schema already matches"
grep -qx "API_IMAGE_GREEN=$API" "$T/stack/env/stack.env" && ok "the idle API image is recorded" || ko "API_IMAGE_GREEN"
grep -qx "WEB_IMAGE_GREEN=$WEB" "$T/stack/env/stack.env" && ok "the idle Web image is recorded" || ko "WEB_IMAGE_GREEN"
grep -qx "DBSCRIPTS_IMAGE=$(digest db-scripts 3)" "$T/stack/env/stack.env" && ok "the db-scripts image is recorded" || ko "DBSCRIPTS_IMAGE"
grep -qx "BACKUP_IMAGE=$(digest backup 4)" "$T/stack/env/stack.env" && ok "the backup image is recorded" || ko "BACKUP_IMAGE"
[ "$(upstreams)" = "API_UPSTREAM=api-blue:8080 STAGED_API_UPSTREAM=api-green:8080 STAGED_WEB_UPSTREAM=web-green:8080 WEB_UPSTREAM=web-blue:8080" ] && ok "the live colour did not change and the staged hosts point at the idle colour" || ko "the upstreams after stage: $(upstreams)"
if grep -q "reverse_proxy api-blue:8080" "$T/stack/edge/Caddyfile" && grep -q "reverse_proxy api-green:8080" "$T/stack/edge/Caddyfile" && grep -q "reverse_proxy web-green:8080" "$T/stack/edge/Caddyfile"; then ok "the edge routes the live hosts to blue and the staged hosts to green"; else ko "the rendered edge routes"; fi
grep -Eq "^$(date -u +%Y-%m-%d)T[0-9:]+Z stage green api=111111111111 web=222222222222$" "$T/stack/state/history.log" && ok "the stage is written to the history" || ko "the history line: $(tail -n 1 "$T/stack/state/history.log")"
has "up -d --wait --no-deps api-green web-green jobs=API_JOBS_BLUE=true,API_JOBS_GREEN=false" "stage starts the idle colour without its jobs, and the live colour keeps its own"
reset_log
stack stage --api "$API" --web "$WEB" --expect-pending a,b --expect-last-applied none --target b > "$out" 2>&1
if [ "$?" = 0 ]; then has "run --rm --no-deps migrate migrate --expect-pending a,b --expect-last-applied none --target b" "stage applies the migrations with the expectation"; else ko "stage with expectations failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
lacks "migrate verify" "stage does not verify when it is told what to migrate"
reset_log
FAKE_VERIFY_RC=3 stack stage --api "$API" --web "$WEB" > "$out" 2>&1
if [ "$?" != 0 ]; then lacks "up -d --wait --no-deps api-" "stage stops before starting a colour when the schema does not match"; else ko "stage went on after a failed verify"; fi
grep -q '^stack: pending: B$' "$out" && grep -q "stage again with --expect-pending" "$out" && ok "stage lists what is pending and how to continue" || ko "stage does not explain a failed verify: $(tr '\n' '|' < "$out" | cut -c1-200)"
reset_log
FAKE_MIGRATE_RC=3 stack stage --api "$API" --web "$WEB" --expect-pending a --expect-last-applied z > "$out" 2>&1
if [ "$?" != 0 ]; then lacks "up -d --wait --no-deps api-" "a failed migration stops the stage"; else ko "stage went on after a failed migration"; fi
lacks "caddy reload" "a failed migration leaves the edge alone"
reset_log
FAKE_OWNERS=1 stack stage --api "$API" --web "$WEB" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "not own: someone.Else" "$out"; then lacks "up -d --wait --no-deps api-" "a table the migrator does not own stops the stage"; else ko "the owner check did not stop the stage"; fi

echo "== stack.sh pending"
pending_img="$(digest db-scripts 3)"
env_before="$(sha256sum < "$T/stack/env/stack.env")"
reset_log
stack pending > "$out" 2>&1
if [ "$?" = 2 ] && [ ! -s "$LOG" ]; then ok "pending without arguments prints the usage without touching docker"; else ko "pending without arguments"; fi
stack pending --dbscripts api:latest > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "images are deployed by digest" "$out" && [ ! -s "$LOG" ]; then ok "pending refuses an image that is not by digest"; else ko "pending with a tag"; fi
reset_log
state_without_postgres="$(grep -v "^postgres " "$T/state")"
printf "%s\npostgres running healthy\n" "$state_without_postgres" > "$T/state"
FAKE_VERIFY_RC=2 stack pending --dbscripts "$pending_img" > "$out" 2>&1
if [ "$?" = 0 ] && grep -qx "stack: expect: --expect-pending B,C --expect-last-applied A" "$out" && grep -qx "stack: pending: C" "$out"; then ok "pending prints the expectations of the next stage"; else ko "pending with migrations to apply: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
has "run --rm --no-deps migrate list" "pending lists the migrations"
has "--env-file $T/stack/env/stack.env --env-file $T/stack/env/.pending." "pending passes the db-scripts image of the commit without touching stack.env"
lacks "up -d --wait --no-deps postgres" "pending does not start a database that is running"
lacks "migrate migrate" "pending never applies a migration"
reset_log
stack pending --dbscripts "$pending_img" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "the schema is what this build expects" "$out"; then ok "pending says when nothing is to be applied"; else ko "pending with nothing to apply: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
lacks "migrate list" "pending stops at verify when the schema is the expected one"
[ "$(find "$T/stack/env" -name '.pending.*' | wc -l)" = 0 ] && ok "pending removes its override file" || ko "pending left its override file"
[ "$(sha256sum < "$T/stack/env/stack.env")" = "$env_before" ] && ok "pending leaves stack.env as it was" || ko "pending changed stack.env"
printf "%s\n" "$state_without_postgres" > "$T/state"
reset_log
stack pending --dbscripts "$pending_img" > "$out" 2>&1
if [ "$?" = 0 ]; then has "up -d --wait --no-deps postgres" "pending starts the database when it is down"; else ko "pending with the database down: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi


echo "== stack.sh restore"
: > "$T/db-1.age"
: > "$T/db-1.dump"
reset_log
stack restore > "$out" 2>&1
if [ "$?" = 2 ] && [ ! -s "$LOG" ]; then ok "restore without a file prints the usage"; else ko "restore without a file"; fi
stack restore dumps/db-1.age > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "a dump is latest" "$out" && [ ! -s "$LOG" ]; then ok "restore refuses a path that is neither a dump of the stack nor absolute, before touching docker"; else ko "restore with a relative path"; fi
stack restore /nowhere/db.age > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "does not exist" "$out" && [ ! -s "$LOG" ]; then ok "restore refuses a file that is not there"; else ko "restore with a missing file"; fi
all_healthy
reset_log
stack restore "$T/db-1.age" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "api-blue is running" "$out"; then ok "restore refuses while an API is running"; else ko "restore with a running API: $(tr '\n' '|' < "$out" | cut -c1-160)"; fi
lacks "restore-file" "a refused restore runs nothing"
printf 'api-green exited\nweb-green exited\napi-blue exited\nweb-blue exited\npostgres running healthy\n' > "$T/state"
reset_log
stack restore --clean "$T/db-1.age" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "restore runs with no API up"; else ko "restore: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
has "run --rm --no-deps -e RESTORE_CLEAN=1 -v $T/db-1.age:/restore/db-1.age:ro backup restore-file /restore/db-1.age" "restore mounts the dump read-only and restores it as the owner"
lacks "RESTORE_NO_PRIVILEGES" "restore keeps the privileges unless told otherwise"
reset_log
stack restore --no-privileges "$T/db-1.dump" > "$out" 2>&1
if [ "$?" = 0 ]; then has "-e RESTORE_NO_PRIVILEGES=1 -v $T/db-1.dump:/restore/db-1.dump:ro backup restore-file /restore/db-1.dump" "restore can drop the privileges"; else ko "restore --no-privileges: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
lacks "RESTORE_CLEAN" "restore does not drop objects unless told to"
reset_log
stack restore db-7.age > "$out" 2>&1
if [ "$?" = 0 ]; then has "run --rm --no-deps -v arggonstores_backups:/restore:ro backup restore-file /restore/db-7.age" "restore takes the name of a dump of the stack from the backups of the stack"; else ko "restore by name: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
reset_log
stack restore --clean latest > "$out" 2>&1
if [ "$?" = 0 ]; then
  has "--entrypoint sh backup -c ls -1t /backups/db-*.age 2>/dev/null | head -n 1" "restore latest looks for the newest dump in the backups"
  has "-e RESTORE_CLEAN=1 -v arggonstores_backups:/restore:ro backup restore-file /restore/db-test.age" "restore latest restores the newest dump"
else ko "restore latest: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
grep -q "restore db-test.age" "$T/stack/state/history.log" && ok "a restore from the backups is written to the history" || ko "the restore of the latest dump is not in the history"
[ "$(grep -c '^.* restore db-1\.' "$T/stack/state/history.log")" = 2 ] && ok "restore is written to the history" || ko "restore was not written to the history"
printf '1; 1259 16564 TABLE public Stores owner\n; 2; 1259 16570 TABLE public Users owner\n3; 0 0 ACL public TABLE Stores owner\n' > "$T/db-1.list"
reset_log
refuses "restore refuses a relative list" "the list must be an absolute path" stack restore --list db-1.list "$T/db-1.dump"
refuses "restore refuses a list that is not there" "$T/missing.list does not exist" stack restore --list "$T/missing.list" "$T/db-1.dump"
printf '; 1; 1259 16564 TABLE public Stores owner\n' > "$T/none.list"
refuses "restore refuses a list that names no entry" "names no entry of the dump" stack restore --list "$T/none.list" "$T/db-1.dump"
refuses "restore refuses a list named like the dump" "must not have the same name" stack restore --list "$T/other/db-1.dump" "$T/db-1.dump"
lacks "restore-file" "a refused list runs nothing"
reset_log
stack restore --clean --list "$T/db-1.list" "$T/db-1.dump" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "restore runs with a list"; else ko "restore with a list: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
has "-v $T/db-1.dump:/restore/db-1.dump:ro -v $T/db-1.list:/restore/db-1.list:ro backup restore-file /restore/db-1.dump /restore/db-1.list" "restore mounts the list read-only and hands it to the restore"
grep -q "restore db-1.dump with a list of 2 entries" "$T/stack/state/history.log" && ok "a restore with a list is written to the history with its size" || ko "the restore with a list is not in the history"
reset_log
stack restore --list "$T/db-1.list" latest > "$out" 2>&1
if [ "$?" = 0 ]; then has "-v arggonstores_backups:/restore:ro -v $T/db-1.list:/restore/db-1.list:ro backup restore-file /restore/db-test.age /restore/db-1.list" "a list goes with the latest dump as well"; else ko "restore latest with a list: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
refuses "a list needs its path" "usage: stack.sh" stack restore --list
refuses "a list comes once" "usage: stack.sh" stack restore --list "$T/db-1.list" --list "$T/db-1.list" "$T/db-1.dump"

echo "== stack.sh stop and start"
all_healthy
reset_log
stack stop > "$out" 2>&1
if [ "$?" = 0 ]; then ok "stop succeeds"; else ko "stop: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
has "stop api-blue web-blue api-green web-green" "stop stops the API and the Web of both colours"
lacks "rm -sf" "stop keeps the containers"
printf 'api-blue exited\nweb-blue exited\napi-green exited\nweb-green exited\npostgres running healthy\n' > "$T/state"
reset_log
stack restore db-1.age > "$out" 2>&1
if [ "$?" = 0 ]; then ok "restore runs once everything is stopped"; else ko "restore after stop: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
reset_log
stack start > "$out" 2>&1
if [ "$?" = 0 ]; then ok "start succeeds"; else ko "start: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
has "up -d --wait --no-deps postgres edge" "start makes sure PostgreSQL and the edge are up"
has "up -d --wait --no-deps api-blue web-blue" "start starts the live colour"
all_healthy


echo "== stack.sh cutover and rollback"
all_healthy
reset_log
refuses "a rollback never promotes the colour that is staged" "staged and waiting for its cutover" stack rollback
refuses "a rollback by name never promotes the colour that is staged" "staged and waiting for its cutover" stack rollback green
refuses "retire refuses while a colour is staged" "discard to abandon it" stack retire
sed -i 's#^STAGED_API_UPSTREAM=.*#STAGED_API_UPSTREAM=api-blue:8080#; s#^STAGED_WEB_UPSTREAM=.*#STAGED_WEB_UPSTREAM=web-blue:8080#' "$T/stack/env/stack.env"
refuses "a rollback is refused while nothing was live before" "nothing to roll back to" stack rollback green
sed -i 's#^STAGED_API_UPSTREAM=.*#STAGED_API_UPSTREAM=api-green:8080#; s#^STAGED_WEB_UPSTREAM=.*#STAGED_WEB_UPSTREAM=web-green:8080#' "$T/stack/env/stack.env"
reset_log
stack cutover > "$out" 2>&1
if [ "$?" = 0 ]; then ok "cutover succeeds"; else ko "cutover failed: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
[ "$(upstreams)" = "$green_upstreams" ] && ok "green is live and the staged hosts follow it" || ko "the upstreams after cutover: $(upstreams)"
has "stop api-blue web-blue" "cutover stops the previous colour"
in_order "cutover starts the staged colour with its jobs back on before the edge moves to it" \
  "1:up -d --wait --no-deps api-green jobs=API_JOBS_BLUE=true,API_JOBS_GREEN=true" "1:caddy reload"
lacks "rm -sf" "cutover keeps the previous colour for a rollback"
grep -q "cutover blue -> green" "$T/stack/state/history.log" && ok "the cutover is written to the history" || ko "the cutover is not in the history"
grep -q "^ROLLBACK_TO=blue$" "$T/stack/env/stack.env" && ok "the cutover records the colour to roll back to" || ko "ROLLBACK_TO after the cutover: $(grep ^ROLLBACK_TO "$T/stack/env/stack.env")"
grep -q "reverse_proxy api-green:8080" "$T/stack/edge/Caddyfile" && ! grep -q "reverse_proxy api-blue:8080" "$T/stack/edge/Caddyfile" && ok "the edge routes every host to green" || ko "the edge after cutover"
refuses "a cutover without a staged colour is refused before docker runs" "nothing is staged" stack cutover
sed -i 's#^API_UPSTREAM=.*#API_UPSTREAM=api-blue:8080#; s#^WEB_UPSTREAM=.*#WEB_UPSTREAM=web-blue:8080#' "$T/stack/env/stack.env"
printf 'api-blue running healthy\nweb-blue running healthy\napi-green absent absent\nweb-green running healthy\nedge running healthy\n' > "$T/state"
reset_log
refuses "cutover refuses an unhealthy staged colour" "api-green is 'absent absent'" stack cutover
lacks "caddy reload" "cutover leaves the edge alone when the staged colour is unhealthy"
lacks "stop api-blue" "cutover leaves the live colour running when the staged colour is unhealthy"
sed -i 's#^API_UPSTREAM=.*#API_UPSTREAM=api-green:8080#; s#^WEB_UPSTREAM=.*#WEB_UPSTREAM=web-green:8080#' "$T/stack/env/stack.env"
all_healthy
reset_log
stack rollback > "$out" 2>&1
if [ "$?" = 0 ]; then ok "rollback returns to the colour that was live before the cutover"; else ko "rollback failed: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
has "up -d --wait --no-deps api-blue web-blue" "rollback starts the colour that was live before"
[ "$(upstreams)" = "$blue_upstreams" ] && ok "blue is live and the staged hosts follow it after the rollback" || ko "the upstreams after rollback: $(upstreams)"
has "stop api-green web-green" "rollback stops the colour it left"
lacks "migrate migrate" "rollback never touches the migrations"
grep -q "rollback green -> blue" "$T/stack/state/history.log" && ok "the rollback is written to the history" || ko "the rollback is not in the history"
grep -q "^ROLLBACK_TO=green$" "$T/stack/env/stack.env" && ok "the rollback records the colour it left" || ko "ROLLBACK_TO after the rollback: $(grep ^ROLLBACK_TO "$T/stack/env/stack.env")"
refuses "rolling back to the live colour is refused" "already live" stack rollback blue
stack rollback purple > "$out" 2>&1
[ "$?" = 2 ] && ok "rollback to an unknown colour is a usage error" || ko "rollback to an unknown colour"
sed -i 's#^ROLLBACK_TO=.*#ROLLBACK_TO=blue#' "$T/stack/env/stack.env"
refuses "a rollback to a colour that was not live before is refused" "is not the colour that was live before" stack rollback green
sed -i 's#^ROLLBACK_TO=.*#ROLLBACK_TO=green#' "$T/stack/env/stack.env"
reset_log
stack rollback green > "$out" 2>&1
if [ "$?" = 0 ]; then ok "a rollback can return to the colour it just left"; else ko "rollback back to green: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
[ "$(upstreams)" = "$green_upstreams" ] && ok "green is live again" || ko "the upstreams after the second rollback: $(upstreams)"
grep -q "^ROLLBACK_TO=blue$" "$T/stack/env/stack.env" && ok "the colour just left is the new rollback target" || ko "ROLLBACK_TO after the second rollback: $(grep ^ROLLBACK_TO "$T/stack/env/stack.env")"
printf 'api-blue running healthy\nweb-blue running healthy\napi-green absent absent\nweb-green absent absent\nedge running healthy\n' > "$T/state"
sed -i 's#^STAGED_API_UPSTREAM=.*#STAGED_API_UPSTREAM=api-blue:8080#; s#^STAGED_WEB_UPSTREAM=.*#STAGED_WEB_UPSTREAM=web-blue:8080#' "$T/stack/env/stack.env"
reset_log
stack cutover > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "^ROLLBACK_TO=$" "$T/stack/env/stack.env" && grep -q "nothing was live before" "$out"; then ok "a cutover over a colour that never ran records no rollback target"; else ko "a cutover with nothing live: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
lacks "stop api-green" "a cutover does not stop a colour that was not running"
grep -q "cutover none -> blue" "$T/stack/state/history.log" && ok "the history says that nothing was live before" || ko "the history does not say that nothing was live"
sed -i 's#^API_UPSTREAM=.*#API_UPSTREAM=api-green:8080#; s#^WEB_UPSTREAM=.*#WEB_UPSTREAM=web-green:8080#; s#^ROLLBACK_TO=.*#ROLLBACK_TO=blue#' "$T/stack/env/stack.env"
all_healthy
reset_log
stack discard > "$out" 2>&1
if [ "$?" = 0 ]; then ok "discard abandons a staged colour"; else ko "discard: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
has "stop api-blue web-blue" "discard stops the staged colour"
[ "$(upstreams)" = "$green_upstreams" ] && ok "the staged hosts point at the live colour again after a discard" || ko "the upstreams after discard: $(upstreams)"
lacks "stop api-green" "discard leaves the live colour running"
lacks "migrate migrate" "discard never touches the migrations"
grep -q "discard blue" "$T/stack/state/history.log" && ok "the discard is written to the history" || ko "the discard is not in the history"
reset_log
stack discard > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "nothing is staged" "$out"; then ok "discard without a staged colour succeeds and says so"; else ko "discard without a stage: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
lacks "stop api-" "discard without a staged colour stops nothing"
lacks "caddy reload" "discard without a staged colour leaves the edge alone"


echo "== the edge and the env file change together or not at all"
before="$(edge_hash)"
reset_log
FAKE_VALIDATE_RC=1 stack rollback blue > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "Caddy rejected" "$out"; then ok "a rejected configuration stops the change"; else ko "a rejected configuration"; fi
lacks "caddy reload" "no reload happens when Caddy rejects"
[ "$(edge_hash)" = "$before" ] && ok "the edge file keeps the running configuration" || ko "the edge file was replaced"
[ "$(upstreams)" = "$green_upstreams" ] && ok "the env file keeps the running colours" || ko "the env file changed although the edge refused: $(upstreams)"
: > "$T/reloads"
reset_log
FAKE_RELOAD_RC=1 stack rollback blue > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "could not reload" "$out"; then ok "a failed reload is reported"; else ko "a failed reload"; fi
[ "$(wc -l < "$T/reloads")" = 2 ] && ok "the previous configuration is put back and reloaded" || ko "the reload sequence after a failure ($(wc -l < "$T/reloads") reloads)"
[ "$(edge_hash)" = "$before" ] && ok "the edge file holds the running configuration again" || ko "the edge file was not restored"
[ "$(upstreams)" = "$green_upstreams" ] && ok "the env file holds the running colours again" || ko "the env file was not restored: $(upstreams)"

echo "== plan, doctor, retire and sql on the live green"
printf 'api-green running healthy\nweb-green running healthy\napi-blue exited\nweb-blue exited\nedge running healthy\n' > "$T/state"
reset_log
stack plan > "$out" 2>&1
if [ "$?" = 0 ] && grep -q '^stack: live=green (running healthy / running healthy); staged=green$' "$out" && grep -q '^stack: the next stage targets blue$' "$out" && grep -q '^stack: schema: head: H last-applied: A pending-count: 0$' "$out"; then ok "plan summarises colours, images and schema"; else ko "plan output: $(tr '\n' '|' < "$out" | cut -c1-260)"; fi
lacks "caddy reload" "plan changes nothing"
grep -q '^stack: rollback target=blue$' "$out" && ok "plan shows the colour to roll back to" || ko "plan does not show the rollback target"
reset_log
stack doctor > "$out" 2>&1
if [ "$?" = 0 ] && ! grep -q '^FAIL' "$out"; then ok "doctor passes on a healthy stack"; else ko "doctor: $(grep '^FAIL' "$out" | tr '\n' ' ' | cut -c1-240)"; fi
grep -q '^ok    the API role can read every table$' "$out" && grep -q '^ok    the tables the owner creates come with grants for the API role$' "$out" && ok "doctor checks the grants of the API role" || ko "doctor did not report the grants: $(grep -i 'API role' "$out" | tr '\n' '|' | cut -c1-200)"
reset_log
FAKE_GRANTS="2|1" FAKE_UNREADABLE="Categories, Products" stack doctor > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^FAIL  2 table(s) cannot be read by the API role: Categories, Products$' "$out" && ! grep -q '^FAIL  arggonstores_owner grants' "$out"; then ok "doctor names the tables the API role cannot read"; else ko "doctor with unreadable tables: $(grep '^FAIL' "$out" | tr '\n' ' ' | cut -c1-240)"; fi
reset_log
FAKE_GRANTS="1|0" stack doctor > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^FAIL  1 table(s) cannot be read by the API role: unknown$' "$out" && grep -q '^FAIL  arggonstores_owner grants nothing by default in public' "$out"; then ok "doctor fails on both grants problems at once"; else ko "doctor with no default privileges: $(grep '^FAIL' "$out" | tr '\n' ' ' | cut -c1-240)"; fi
reset_log
FAKE_GRANTS="x" stack doctor > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^FAIL  the grants of the API role could not be read$' "$out"; then ok "doctor fails when the grants cannot be read"; else ko "doctor with an unreadable grant state: $(grep '^FAIL' "$out" | tr '\n' ' ' | cut -c1-240)"; fi
printf 'api-green running healthy\nweb-green running healthy\n' > "$T/state"
reset_log
stack doctor > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^FAIL  the edge is '"'"'absent absent'"'"'$' "$out"; then ok "doctor fails when the edge is down"; else ko "doctor should fail when the edge is down: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
printf 'api-green running healthy\nweb-green running healthy\nedge running healthy\n' > "$T/state"
sed -i 's#^STAGED_API_UPSTREAM=.*#STAGED_API_UPSTREAM=api-blue:8080#' "$T/stack/env/stack.env"
refuses "retire refuses to remove a staged colour" "is staged and waiting" stack retire
sed -i 's#^STAGED_API_UPSTREAM=.*#STAGED_API_UPSTREAM=api-green:8080#' "$T/stack/env/stack.env"
reset_log
stack retire > "$out" 2>&1
if [ "$?" = 0 ]; then ok "retire succeeds"; else ko "retire failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has "rm -sf api-blue web-blue" "retire removes the idle colour"
has "docker image rm localhost:5000/arggonstores-web@sha256:$(printf '5%.0s' $(seq 1 64))" "retire prunes an old Web image"
has "docker image rm localhost:5000/arggonstores-db-scripts@sha256:$(printf '6%.0s' $(seq 1 64))" "retire prunes an old db-scripts image"
lacks "image rm localhost:5000/arggonstores-api@" "retire keeps the recorded images and the ones a container uses"
lacks "image rm docker.io/library/nginx" "retire never touches images that are not ours"
grep -q "retire blue" "$T/stack/state/history.log" && ok "the retire is written to the history" || ko "the retire is not in the history"
reset_log
stack stage --api "$API" --web "$WEB" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q '^ROLLBACK_TO=$' "$T/stack/env/stack.env"; then ok "a stage forgets the rollback target whose release it replaces"; else ko "ROLLBACK_TO after a stage: $(grep ^ROLLBACK_TO "$T/stack/env/stack.env")"; fi
printf 'SELECT 1;\r\n' > "$T/kit.sql"
reset_log
stack sql "$T/kit.sql" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "sql runs a kit"; else ko "sql (rc=$?): $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has "psql -X -v ON_ERROR_STOP=1 -U arggonstores_owner -d stores" "sql runs the kit as the migrator"
[ "$(cat "$T/sql-stdin" 2>/dev/null)" = "SELECT 1;" ] && ok "sql strips the carriage returns before psql sees the kit" || ko "what psql received: $(od -c "$T/sql-stdin" 2>/dev/null | head -n 2 | tr '\n' ' ')"
refuses "sql refuses a missing file" "does not exist" stack sql "$T/missing.sql"
stack > "$out" 2>&1
[ "$?" = 2 ] && ok "stack.sh without a command prints the usage" || ko "stack.sh without a command"
stack frobnicate > "$out" 2>&1
[ "$?" = 2 ] && ok "stack.sh with an unknown command prints the usage" || ko "stack.sh with an unknown command"

echo "== stack.sh rotate-keys"
usage_of_stack="$(stack 2>&1)"
[ "$(printf '%s\n' "$usage_of_stack" | grep -c '^ *| rotate-keys \[--keep-clear-key\]$')" = 1 ] && ok "the usage lists rotate-keys with --keep-clear-key" || ko "the usage does not list rotate-keys"
if printf '%s\n' "$usage_of_stack" | grep -q 'antiforgery token before the clear key' && printf '%s\n' "$usage_of_stack" | grep -q 'stack.sh cutover, or stack.sh discard' && printf '%s\n' "$usage_of_stack" | grep -q 'keys-<stamp>.age'; then ok "the usage says what a token fetched before the key file is deleted can cost, what to do after each stop, and where a deleted key file comes back from"; else ko "the usage does not say what to do after a stop"; fi
stack rotate-keys --keep-clear-key --keep-clear-key > "$out" 2>&1
[ "$?" = 2 ] && ok "rotate-keys takes --keep-clear-key once" || ko "rotate-keys with --keep-clear-key twice"
stack rotate-keys --retire > "$out" 2>&1
[ "$?" = 2 ] && ok "rotate-keys prints the usage for an unknown option" || ko "rotate-keys with an unknown option"
reset_log
refuses "rotate-keys refuses while a colour is staged" "staged and waiting for its cutover" stack rotate-keys
lacks "--rotate-data-protection-keys" "a rotation refused for a staged colour asks the API nothing"
stack discard > "$out" 2>&1
env_with_password="$(cat "$T/stack/env/stack.env")"
grep -v '^DATA_PROTECTION_CERT_PASSWORD=' "$T/stack/env/stack.env" > "$T/stack/env/stack.stripped" && mv "$T/stack/env/stack.stripped" "$T/stack/env/stack.env"
chmod 600 "$T/stack/env/stack.env"
reset_log
refuses "rotate-keys names init without the certificate password" "run init first" stack rotate-keys
[ ! -s "$LOG" ] && ok "nothing reached docker without the certificate password" || ko "docker ran without the certificate password"
printf '%s\n' "$env_with_password" > "$T/stack/env/stack.env"
chmod 600 "$T/stack/env/stack.env"
mv "$T/stack/secrets/dataprotection" "$T/certificate-away"
reset_log
refuses "rotate-keys is refused without the certificate" "run init first" stack rotate-keys
lacks "--rotate-data-protection-keys" "a rotation without the certificate asks the API nothing"
mv "$T/certificate-away" "$T/stack/secrets/dataprotection"
sed -i 's#^BACKUP_IMAGE=.*#BACKUP_IMAGE=#' "$T/stack/env/stack.env"
reset_log
refuses "rotate-keys is refused before a backup image is recorded" "there is no backup image on this host yet" stack rotate-keys
lacks "--rotate-data-protection-keys" "a rotation without a backup image asks the API nothing"
sed -i "s#^BACKUP_IMAGE=.*#BACKUP_IMAGE=$(digest backup 4)#" "$T/stack/env/stack.env"
printf 'api-green absent absent\nweb-green running healthy\napi-blue absent absent\nweb-blue absent absent\nedge running healthy\n' > "$T/state"
reset_log
refuses "rotate-keys refuses an unhealthy live colour" "api-green is 'absent absent'" stack rotate-keys
lacks "--rotate-data-protection-keys" "a rotation on an unhealthy live colour asks the API nothing"
all_healthy
reset_log
FAKE_VERIFY_RC=3 stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q 'has a migration to apply' "$out"; then ok "rotate-keys refuses while a migration is pending"; else ko "rotate-keys with a pending migration: $(tr '\n' '|' < "$out" | cut -c1-200)"; fi
lacks "--rotate-data-protection-keys" "a rotation with a pending migration asks the API nothing"

old_key=11111111-1111-1111-1111-111111111111
new_key=22222222-2222-2222-2222-222222222222
store=33333333-3333-3333-3333-333333333333
other_store=44444444-4444-4444-4444-444444444444
rotation_counts() {
  if [ -z "$1" ]; then echo '{"nonEmpty":0,"decrypt":0,"notDecrypting":0,"onProtectingKey":0,"onCertificateKeys":0,"keyIds":{}}'
  else printf '{"nonEmpty":%s,"decrypt":%s,"notDecrypting":0,"onProtectingKey":%s,"onCertificateKeys":%s,"keyIds":{"%s":%s}}' "$2" "$2" "$2" "$2" "$1" "$2"; fi
}
rotation_values() {
  printf '{"mercadoPagoAccessTokenEncrypted":%s,"mercadoPagoWebhookSecretEncrypted":%s,"mercadoPagoRefreshTokenEncrypted":%s,"federationApiKeyEncrypted":%s,"total":%s}' \
    "$(rotation_counts "$1" 2)" "$(rotation_counts "$1" 1)" "$(rotation_counts "" 0)" "$(rotation_counts "" 0)" "$(rotation_counts "$1" 3)"
}
rotation_key() { printf '{"id":"%s","file":"key-%s.xml","createdAtUtc":"2026-01-01T00:00:00Z","activatedAtUtc":"2026-01-01T00:00:00Z","expiresAtUtc":"2026-04-01T00:00:00Z","revoked":false,"atRest":"%s"}' "$1" "$1" "$2"; }
rotation_head() {
  printf '{"phase":"%s","outcome":"%s","exitCode":%s,"verified":%s,"generatedAtUtc":"2026-12-11T00:00:00Z","error":null,"keyDirectory":"/var/lib/arggonstores/dataprotection-keys","certificateConfigured":true,"keys":[%s],"unloadedKeyFiles":[],"protectingKeyId":"%s","protectingKeyAtRest":"%s","clearKeyIds":[%s],"createdKeyId":null,"reusedKeyId":null,"newKeyLifetimeDays":null,"values":%s,"reprotected":null,"compareAndSwapRetries":null,"failures":{"count":0,"storeIds":[],"items":[]},"clearKeysStillNamed":[],"retire":null,"removedFiles":[],"clearKeysLeft":[],"mercadoPago":{"checked":false,"skipped":true,"stores":[]},"antiforgery":{"checked":false,"roundTrip":null,"keyId":null}}' "$@"
}
rotation_head inspect inspected 0 false "$(rotation_key "$old_key" clear)" "$old_key" clear "\"$old_key\"" "$(rotation_values "$old_key")" > "$T/rotate-base-inspect.json"
rotation_head verify notVerified 1 false "$(rotation_key "$old_key" clear)" "$old_key" clear "\"$old_key\"" "$(rotation_values "$old_key")" \
  | jq -c --arg store "$store" --arg other "$other_store" --arg old "$old_key" '.failures = {"count":3,"storeIds":[$other,$store],"items":[{"storeId":$other,"column":"MercadoPagoAccessTokenEncrypted","reason":"namesClearKey"},{"storeId":$other,"column":"MercadoPagoWebhookSecretEncrypted","reason":"namesClearKey"},{"storeId":$store,"column":"MercadoPagoAccessTokenEncrypted","reason":"namesClearKey"}]} | .mercadoPago = {"checked":true,"skipped":false,"stores":[{"storeId":$store,"httpStatus":200,"idMatches":true,"error":null},{"storeId":$other,"httpStatus":null,"idMatches":null,"error":"requestFailed"}]} | .antiforgery = {"checked":true,"roundTrip":true,"keyId":$old}' \
  > "$T/rotate-base-verify.json"
rotation_head create created 0 false "$(rotation_key "$old_key" clear),$(rotation_key "$new_key" certificate)" "$old_key" clear "\"$old_key\"" "$(rotation_values "$old_key")" \
  | jq -c --arg new "$new_key" '.createdKeyId = $new | .newKeyLifetimeDays = 90' > "$T/rotate-base-create.json"
rotation_head reprotect reprotected 0 true "$(rotation_key "$old_key" clear),$(rotation_key "$new_key" certificate)" "$new_key" certificate "\"$old_key\"" "$(rotation_values "$new_key")" \
  | jq -c --arg old "$old_key" '.reprotected = 3 | .compareAndSwapRetries = 1 | .retire = true | .removedFiles = ["key-" + $old + ".xml"]' > "$T/rotate-base-reprotect.json"
rotation_head verify verified 0 true "$(rotation_key "$new_key" certificate)" "$new_key" certificate '' "$(rotation_values "$new_key")" \
  | jq -c --arg store "$store" --arg other "$other_store" --arg new "$new_key" '.mercadoPago = {"checked":true,"skipped":false,"stores":[{"storeId":$store,"httpStatus":200,"idMatches":true,"error":null},{"storeId":$other,"httpStatus":null,"idMatches":null,"error":"requestFailed"}]} | .antiforgery = {"checked":true,"roundTrip":true,"keyId":$new}' > "$T/rotate-base-after.json"
for phase in inspect verify create reprotect after; do jq -e '.clearKeyIds | type == "array" and all(type == "string")' "$T/rotate-base-$phase.json" > /dev/null 2>&1 || ko "the report of $phase that the harness wrote names its clear keys wrongly"; done
rotation_use() {
  local phase
  for phase in inspect verify create reprotect after; do cp "$T/rotate-base-$phase.json" "$T/rotate-$phase.json"; done
  rm -f "$T/rotate-verified"
}
printed_report() { sed -n "s/^stack: $1: //p" "$out" | head -n 1; }
rotations_done="$(grep -c 'rotate-keys done' "$T/stack/state/history.log")"
asked() { printf '%s' "$(grep -c -- '--rotate-data-protection-keys' "$LOG")"; }

rotation_use
reset_log
FAKE_ROTATE_SILENT=1 stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: the inspect of the key rotation printed 0 report line(s) and exited with 1; the logs of the API above say why$' "$out" && grep -q 'the container died before its report' "$out"; then ok "a phase that prints no report line stops the rotation and keeps the logs of the API"; else ko "a phase without a report line: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "backup dump" "nothing is backed up or changed when a phase prints no report"
rotation_use
reset_log
FAKE_ROTATE_TWICE=1 stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: the inspect of the key rotation printed 2 report line(s) and exited with 0; the logs of the API above say why$' "$out"; then ok "two report lines from one phase stop the rotation"; else ko "a phase with two report lines: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "backup dump" "nothing is backed up or changed when a phase prints two report lines"
rotation_use
reset_log
FAKE_ROTATE_JUNK=1 stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: the inspect of the key rotation printed a line after ROTATION-REPORT: that is not the JSON report of that phase: not the report$' "$out"; then ok "a line after ROTATION-REPORT: that is not the JSON report of its phase stops the rotation"; else ko "a report line that is not the report: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "backup dump" "nothing is backed up or changed when a report line is not the report"
rotation_use
jq -c '.outcome = "failed" | .exitCode = 1 | .error = {"type":"CryptographicException","message":"The key ring could not be read"}' "$T/rotate-base-inspect.json" > "$T/rotate-inspect.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: inspect exited with 1 and reported failed: nothing was changed$' "$out"; then ok "a failed inspect stops the rotation before anything changes"; else ko "a failed inspect: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "backup dump" "no backup is taken when inspect fails"
lacks "--rotate-data-protection-keys create" "no key is created when inspect fails"
rotation_use
jq -c --arg store "$store" '.failures = {"count":1,"storeIds":[$store],"items":[{"storeId":$store,"column":"MercadoPagoWebhookSecretEncrypted","reason":"doesNotDecrypt"}]} | .values.mercadoPagoWebhookSecretEncrypted.decrypt = 0 | .values.mercadoPagoWebhookSecretEncrypted.notDecrypting = 1 | .values.total.decrypt = 2 | .values.total.notDecrypting = 1' "$T/rotate-base-verify.json" > "$T/rotate-verify.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "^stack: 1 stored value(s) of store(s) $store do not decrypt before the rotation: the rotation cannot bring them back, so nothing was changed; have those stores save their credentials again$" "$out"; then ok "rotate-keys refuses when a stored value does not decrypt before the rotation"; else ko "a value that does not decrypt before the rotation: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "backup dump" "no backup is taken when a value does not decrypt before the rotation"
lacks "--rotate-data-protection-keys create" "no key is created when a value does not decrypt before the rotation"
rotation_use
jq -c '.outcome = "failed" | .exitCode = 1 | .createdKeyId = null | .newKeyLifetimeDays = null | .error = {"type":"IOException","message":"Permission denied"}' "$T/rotate-base-create.json" > "$T/rotate-create.json"
env_before="$(sha256sum < "$T/stack/env/stack.env")"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: create exited with 1 and reported failed: no colour was touched$' "$out"; then ok "a failed create stops the rotation before a colour is touched"; else ko "a failed create: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
has "run --rm --no-deps backup dump" "the backup is taken before create"
lacks "pull --quiet" "no image is pulled when create fails"
lacks "caddy reload" "the edge is left alone when create fails"
[ "$(sha256sum < "$T/stack/env/stack.env")" = "$env_before" ] && ok "a failed create leaves the env file alone" || ko "a failed create changed the env file"

rotation_use
all_healthy
dumps="$(cat "$T/dumps" 2>/dev/null || echo 0)"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" = 0 ]; then ok "rotate-keys rotates the keys of a stack whose protecting key is in the clear"; else ko "rotate-keys: $(tail -n 3 "$out" | tr '\n' ' ' | cut -c1-300)"; fi
in_order "rotate-keys inspects, verifies, backs up, creates, stages, cuts over, re-protects, verifies and runs doctor, in that order" \
  "1:migrate list" "1:--rotate-data-protection-keys inspect" "1:--rotate-data-protection-keys verify" "1:--entrypoint sh backup -c ls -1 /backups" \
  "1:run --rm --no-deps backup dump" "1:run --rm --no-deps backup prune" "1:--rotate-data-protection-keys create" "1:pull --quiet api-blue web-blue migrate backup" \
  "1:up -d --wait --no-deps api-blue web-blue" "1:stop api-green web-green" "1:--rotate-data-protection-keys reprotect" "2:--rotate-data-protection-keys verify" "1:pg_default_acl"
[ "$(asked)" = 5 ] && ok "the API is asked five times: inspect, verify, create, reprotect, verify" || ko "the API was asked $(asked) times"
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile green run --rm --no-deps -T api-green --rotate-data-protection-keys inspect" "inspect runs as a one-off container of the live colour, without a TTY"
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile green run --rm --no-deps -T api-green --rotate-data-protection-keys verify" "the verify before the rotation runs on the live colour"
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile green run --rm --no-deps -T api-green --rotate-data-protection-keys create" "the key is created on the live colour"
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile blue run --rm --no-deps -T api-blue --rotate-data-protection-keys reprotect" "reprotect runs as a one-off container of the colour that is live after the cutover"
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile blue run --rm --no-deps -T api-blue --rotate-data-protection-keys verify" "the verify after the rotation runs on the colour that is live"
lacks "--use-aliases" "the one-off container never receives the aliases of the service: the edge keeps routing to the long-lived API"
lacks "--service-ports" "the one-off container publishes no port"
lacks "--no-retire" "the clear key is retired unless --keep-clear-key is given"
in_order_at "$out" "what rotate-keys prints comes in the order of its steps, with the summary after doctor" \
  "1:stack: rotating the Data Protection keys: live=green" "1:stack: inspect: " "1:stack: verify before the rotation: " "1:stack: backups taken: " "1:stack: create: " \
  "1:stack: reprotect: " "1:stack: verify after the rotation: " "1:stack: the keys are rotated and the rotation is verified" "1:ok    the API role can read every table" \
  "1:stack: rotate-keys summary" "1:stack:   key files removed: key-$old_key.xml"
for step in inspect create reprotect; do
  [ "$(printed_report "$step")" = "$(cat "$T/rotate-$step.json")" ] && ok "rotate-keys prints the report of $step, and only that" || ko "rotate-keys does not print the report of $step alone: $(head -n 4 "$out" | cut -c1-120 | tr '\n' '|')"
done
[ "$(printed_report "verify before the rotation")" = "$(cat "$T/rotate-verify.json")" ] && ok "rotate-keys prints the report of the verify before the rotation, and only that" || ko "rotate-keys does not print the verify before the rotation alone"
[ "$(printed_report "verify after the rotation")" = "$(cat "$T/rotate-after.json")" ] && ok "rotate-keys prints the report of the verify after the rotation, and only that" || ko "rotate-keys does not print the verify after the rotation alone"
if grep -q 'glued\|indented\|not the report' "$out"; then ko "a line of stdout that is not the report reached the output"; else ok "of what the API prints, only the JSON after ROTATION-REPORT: reaches the output"; fi
reports="$(ls -d "$T"/stack/state/rotate-keys/*/ | tail -n 1)"
[ "$(ls "$reports" | paste -sd' ' -)" = "1-inspect.json 2-verify.json 3-create.json 4-reprotect.json 5-verify.json" ] && ok "the five reports of the run are kept under state/rotate-keys" || ko "the reports kept: $(ls "$reports" | paste -sd' ' -) in $(ls -d "$T"/stack/state/rotate-keys/*/ | wc -l) directories"
[ "$(cat "$reports/1-inspect.json")" = "$(cat "$T/rotate-inspect.json")" ] && ok "the report kept on disk is the JSON of the ROTATION-REPORT line, alone" || ko "the report kept on disk differs from the ROTATION-REPORT line: $(cut -c1-100 "$reports/1-inspect.json")"
[ "$(cat "$reports/5-verify.json")" = "$(cat "$T/rotate-after.json")" ] && ok "the report kept for the second verify is the one of after the cutover" || ko "the second verify kept another report"
grep -q "^stack:   protecting key: $old_key (clear) before, $new_key (certificate) after$" "$out" && ok "the summary names the protecting key before and after" || ko "the summary does not name the protecting keys"
grep -q '^stack:   values re-protected: 3, with 1 compare-and-swap retries$' "$out" && ok "the summary counts the values re-protected and the retries" || ko "the summary does not count the values re-protected"
grep -q '^stack:   values that decrypt: 3 of 3 before, 3 of 3 after$' "$out" && ok "the summary counts the values that decrypt before and after" || ko "the summary does not count the values that decrypt"
grep -q "^stack:   key files removed: key-$old_key.xml$" "$out" && ok "the summary names the key file that was removed" || ko "the summary does not name the removed key file"
grep -q "^stack:   backups taken: db-$((dumps + 1)).age keys-$((dumps + 1)).age$" "$out" && ok "the summary names the backups the rotation took" || ko "the summary does not name the backups: $(grep 'backups taken' "$out")"
if grep -q "^stack:   Mercado Pago before, store $store: HTTP 200, the id matches$" "$out" && grep -q "^stack:   Mercado Pago before, store $other_store: HTTP no answer, requestFailed$" "$out"; then ok "the summary reports what Mercado Pago answered before the rotation"; else ko "the summary does not report Mercado Pago before: $(grep 'Mercado Pago' "$out" | tr '\n' '|' | cut -c1-200)"; fi
if grep -q "^stack:   Mercado Pago after, store $store: HTTP 200, the id matches$" "$out" && grep -q "^stack:   Mercado Pago after, store $other_store: HTTP no answer, requestFailed$" "$out"; then ok "the summary reports what Mercado Pago answered after the rotation"; else ko "the summary does not report Mercado Pago after: $(grep 'Mercado Pago after' "$out" | tr '\n' '|' | cut -c1-200)"; fi
[ "$(upstreams)" = "$blue_upstreams" ] && ok "the colour that was idle before the rotation is live after it" || ko "the upstreams after rotate-keys: $(upstreams)"
grep -q '^ROLLBACK_TO=green$' "$T/stack/env/stack.env" && ok "the cutover of the rotation records the colour to roll back to" || ko "ROLLBACK_TO after rotate-keys"
grep -Eq "^$(date -u +%Y-%m-%d)T[0-9:]+Z rotate-keys begin live=green$" "$T/stack/state/history.log" && ok "the history says that a rotation began and from which colour" || ko "the history has no rotate-keys begin"
grep -q "rotate-keys backup db-$((dumps + 1)).age keys-$((dumps + 1)).age" "$T/stack/state/history.log" && ok "the history names the backups taken for the rotation" || ko "the history does not name the backups of the rotation"
grep -q "rotate-keys cutover green -> blue" "$T/stack/state/history.log" && ok "the history names the cutover of the rotation" || ko "the history does not name the cutover of the rotation"
grep -Eq "^$(date -u +%Y-%m-%d)T[0-9:]+Z rotate-keys done live=blue protecting=$new_key reprotected=3 removed=key-$old_key.xml$" "$T/stack/state/history.log" && ok "the history closes the rotation with its protecting key, its count and its removed file" || ko "the history has no rotate-keys done: $(tail -n 1 "$T/stack/state/history.log")"
[ "$(grep -c 'rotate-keys done' "$T/stack/state/history.log")" = "$((rotations_done + 1))" ] && ok "one rotation was closed in the history" || ko "the history closed $(grep -c 'rotate-keys done' "$T/stack/state/history.log") rotations, expected $((rotations_done + 1))"

rotation_use
all_healthy
jq -c --arg old "$old_key" '.retire = false | .removedFiles = [] | .clearKeysLeft = ["key-" + $old + ".xml"]' "$T/rotate-base-reprotect.json" > "$T/rotate-reprotect.json"
jq -c --arg old "$old_key" --argjson old_key "$(rotation_key "$old_key" clear)" '.keys = [$old_key] + .keys | .clearKeyIds = [$old]' "$T/rotate-base-after.json" > "$T/rotate-after.json"
reset_log
stack rotate-keys --keep-clear-key > "$out" 2>&1
if [ "$?" = 0 ]; then ok "rotate-keys --keep-clear-key succeeds"; else ko "rotate-keys --keep-clear-key: $(tail -n 3 "$out" | tr '\n' ' ' | cut -c1-300)"; fi
has "compose -p arggonstores -f $root/compose/production/docker-compose.yml --env-file $T/stack/env/stack.env --profile green run --rm --no-deps -T api-green --rotate-data-protection-keys reprotect --no-retire" "--keep-clear-key reaches reprotect as --no-retire"
[ "$(upstreams)" = "$green_upstreams" ] && ok "--keep-clear-key cuts over like the rotation that retires" || ko "the upstreams after --keep-clear-key: $(upstreams)"
if grep -q '^stack:   key files removed: none, as asked with --keep-clear-key$' "$out" && grep -q "^stack:   the clear key file is still on disk: key-$old_key.xml; another run of stack.sh rotate-keys without --keep-clear-key is needed to remove it$" "$out"; then ok "the summary of --keep-clear-key says that the clear key file is still on disk and which run removes it"; else ko "the summary of --keep-clear-key: $(grep 'key file\|clear key' "$out" | tr '\n' '|' | cut -c1-220)"; fi
lacks "the clear key file is still on disk" "the rotation that retires does not say that a key file is still on disk"

rotation_use
all_healthy
jq -c --arg other "$other_store" '.outcome = "notVerified" | .exitCode = 1 | .verified = false | .reprotected = 2 | .retire = false | .removedFiles = [] | .failures = {"count":1,"storeIds":[$other],"items":[{"storeId":$other,"column":"MercadoPagoAccessTokenEncrypted","reason":"updateFailed"}]}' "$T/rotate-base-reprotect.json" > "$T/rotate-reprotect.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: reprotect exited with 1 and reported notVerified: blue is live with the new key, every value it could re-protect is on it and nothing was deleted; the report above names what is missing: fix it and run rotate-keys again, which reuses the key$' "$out"; then ok "a reprotect that is not verified stops the rotation and deletes nothing"; else ko "a reprotect that is not verified: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
[ "$(asked)" = 4 ] && ok "no verify runs after a reprotect that is not verified" || ko "the API was asked $(asked) times after a reprotect that was not verified"
lacks "pg_default_acl" "doctor does not run after a reprotect that is not verified"
[ "$(grep -c 'rotate-keys done' "$T/stack/state/history.log")" = "$((rotations_done + 2))" ] && ok "the history does not close a rotation that stopped at reprotect" || ko "the history closed a rotation that stopped at reprotect"
[ "$(upstreams)" = "$blue_upstreams" ] && ok "the cutover that came before a reprotect that is not verified stands" || ko "the upstreams after a reprotect that is not verified: $(upstreams)"

rotation_use
all_healthy
jq -c '.outcome = "notVerified" | .exitCode = 1 | .verified = false' "$T/rotate-base-after.json" > "$T/rotate-after.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: verify exited with 1 and reported notVerified: green is live and the clear key file was deleted if reprotect retired it, but the rotation is not verified; the report above names what is missing: fix it and run rotate-keys again, which reuses the key, or bring the key file back from the backup the command took as the runbook describes$' "$out"; then ok "a verify that is not verified stops the rotation"; else ko "a verify that is not verified: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "pg_default_acl" "doctor does not run after a verify that is not verified"
[ "$(grep -c 'rotate-keys done' "$T/stack/state/history.log")" = "$((rotations_done + 2))" ] && ok "the history does not close a rotation that stopped at verify" || ko "the history closed a rotation that stopped at verify"
[ "$(upstreams)" = "$green_upstreams" ] && ok "the colour that protects the keys is live after a verify that is not verified" || ko "the upstreams after a verify that is not verified: $(upstreams)"

rotation_use
all_healthy
FAKE_GRANTS="x" stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: doctor found 1 blocking problem(s)$' "$out" && grep -q '^stack: the rotation is done; what doctor found above is something else of the stack$' "$out" && grep -q '^stack: rotate-keys summary$' "$out" && grep -q '^stack:   key files removed: key-'"$old_key"'.xml$' "$out"; then ok "a failing doctor still prints the summary of the finished rotation, and ends it with a failure"; else ko "a failing doctor after a rotation: $(tail -n 3 "$out" | tr '\n' '|' | cut -c1-240)"; fi
[ "$(upstreams)" = "$blue_upstreams" ] && ok "a failing doctor does not undo the rotation" || ko "the upstreams after a failing doctor: $(upstreams)"
[ "$(grep -c 'rotate-keys done' "$T/stack/state/history.log")" = "$((rotations_done + 3))" ] && ok "the history closes the rotation before doctor runs" || ko "the history closed $(grep -c 'rotate-keys done' "$T/stack/state/history.log") rotations, expected $((rotations_done + 3))"

rotation_use
all_healthy
rm -f "$T/stop-ignored-once"
reset_log
FAKE_STOP_IGNORES="web-blue" stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: blue is still alive after the cutover; stopping it before any value is re-protected$' "$out" && grep -q '^stack: blue is still alive: its API keeps the old key in memory' "$out"; then ok "a Web of the colour it just left that is still alive stops the rotation too"; else ko "a Web of the previous colour still alive: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "--rotate-data-protection-keys reprotect" "no value is re-protected while a Web of the previous colour is alive"

rotation_use
all_healthy
rm -f "$T/stop-ignored-once"
reset_log
FAKE_STOP_IGNORES="api-green web-green" stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q '^stack: green is still alive after the cutover; stopping it before any value is re-protected$' "$out" && grep -q '^stack: green is still alive: its API keeps the old key in memory and would go on protecting with it once the clear key file is deleted' "$out"; then ok "rotate-keys gives up before reprotect while the colour it just left is still alive"; else ko "a previous colour that is still alive: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
[ "$(grep -c 'stop api-green web-green' "$LOG")" = 2 ] && ok "that colour is stopped a second time before the command gives up" || ko "the previous colour was asked to stop $(grep -c 'stop api-green web-green' "$LOG") time(s), want 2"
lacks "--rotate-data-protection-keys reprotect" "no value is re-protected while the previous colour is alive"
lacks "pg_default_acl" "doctor does not run while the previous colour is alive"
[ "$(grep -c 'rotate-keys done' "$T/stack/state/history.log")" = "$((rotations_done + 3))" ] && ok "the history does not close a rotation that stopped before reprotect" || ko "the history closed a rotation that stopped before reprotect"
[ "$(upstreams)" = "$blue_upstreams" ] && ok "the cutover before it stands: blue is live" || ko "the upstreams after the guard: $(upstreams)"

rotation_use
all_healthy
rm -f "$T/stop-ignored-once"
reset_log
FAKE_STOP_IGNORES_ONCE="api-blue web-blue" stack rotate-keys > "$out" 2>&1
if [ "$?" = 0 ] && [ "$(grep -c 'stop api-blue web-blue' "$LOG")" = 2 ] && grep -q '^stack: blue is still alive after the cutover; stopping it before any value is re-protected$' "$out"; then ok "a stop of the previous colour that silently failed is done again, and the rotation goes on"; else ko "a stop that silently failed: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
[ "$(upstreams)" = "$green_upstreams" ] && ok "that rotation ends with the other colour live" || ko "the upstreams after the repeated stop: $(upstreams)"

rotation_use
all_healthy
jq -c '.protectingKeyAtRest = "clear"' "$T/rotate-base-after.json" > "$T/rotate-after.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "^stack: the rotation is not finished: in the verify the key that protects new values is 'clear' at rest, so a credential saved now would not be protected with the certificate; blue is live and nothing was deleted after the reprotect: read the report above, then run rotate-keys again$" "$out"; then ok "rotate-keys fails when the verify shows a protecting key that is not protected with the certificate"; else ko "a protecting key in the clear after the rotation: $(tr '\n' '|' < "$out" | cut -c1-240)"; fi
lacks "pg_default_acl" "doctor does not run when the protecting key is not protected with the certificate"
[ "$(grep -c 'rotate-keys done' "$T/stack/state/history.log")" = "$((rotations_done + 4))" ] && ok "the history does not close a rotation whose protecting key is in the clear" || ko "the history closed a rotation whose protecting key is in the clear"

rotation_use
all_healthy
jq -c --arg old "$old_key" '.clearKeyIds = [$old] | .unloadedKeyFiles = [{"file":"key-99999999-9999-9999-9999-999999999999.xml","id":"99999999-9999-9999-9999-999999999999","atRest":"clear"}]' "$T/rotate-base-after.json" > "$T/rotate-after.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "^stack: the rotation is not finished: after the verify these key files are still in the clear on the volume: key-$old_key.xml, key-99999999-9999-9999-9999-999999999999.xml. green is live and every stored value is on a key protected with the certificate, so the reprotect did not delete them: read the reports above (clearKeysStillNamed, unloadedKeyFiles), then run rotate-keys again$" "$out"; then ok "rotate-keys fails when the verify still finds key files in the clear, loaded or not"; else ko "key files in the clear after the rotation: $(tr '\n' '|' < "$out" | cut -c1-260)"; fi
lacks "pg_default_acl" "doctor does not run while key files are in the clear"

rotation_use
all_healthy
jq -c '.phase = "inspect" | .outcome = "inspected" | .verified = false' "$T/rotate-base-after.json" > "$T/rotate-inspect.json"
jq -c '.phase = "create" | .outcome = "nothingToDo" | .verified = false | .reprotected = null | .compareAndSwapRetries = null' "$T/rotate-base-after.json" > "$T/rotate-create.json"
reset_log
stack rotate-keys > "$out" 2>&1
if [ "$?" = 0 ] && grep -q '^stack: nothing to rotate: the key that protects the stored credentials is already protected with the certificate, and the ring holds no key in the clear$' "$out"; then ok "a second rotate-keys says that there is nothing to rotate"; else ko "a second rotate-keys: $(tail -n 3 "$out" | tr '\n' '|' | cut -c1-240)"; fi
[ "$(asked)" = 3 ] && ok "when there is nothing to rotate the API is asked inspect, verify and create only" || ko "with nothing to rotate the API was asked $(asked) times"
lacks "pull --quiet" "nothing is staged when there is nothing to rotate"
lacks "caddy reload" "the edge is left alone when there is nothing to rotate"
lacks "--rotate-data-protection-keys reprotect" "no value is re-protected when there is nothing to rotate"
[ "$(upstreams)" = "$blue_upstreams" ] && live_now=blue || live_now=green
grep -Eq "^$(date -u +%Y-%m-%d)T[0-9:]+Z rotate-keys nothing-to-do live=$live_now protecting=$new_key$" "$T/stack/state/history.log" && ok "the history says that there was nothing to rotate" || ko "the history has no nothing-to-do"

echo "== release.sh over ssh"
reset_log
release remote stage --api "$API" --web "$WEB" --expect-pending a,b --expect-last-applied none > "$out" 2>&1
if [ "$?" = 0 ]; then ok "remote runs stack.sh on the host"; else ko "remote failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has "ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o ConnectTimeout=20 -p 22 deploy@stack.example.com" "remote connects in batch mode with strict host key checking"
has "STACK_DIR='/opt/arggonstores' STACK_TLS='acme' bash '/opt/arggonstores/current/stack.sh' stage --api $API --web $WEB --expect-pending a\,b --expect-last-applied none" "remote passes the arguments to stack.sh on the host"
lacks " -i " "no key file is passed when none is configured"
reset_log
release remote rotate-keys --keep-clear-key > "$out" 2>&1
if [ "$?" = 0 ]; then has "STACK_DIR='/opt/arggonstores' STACK_TLS='acme' bash '/opt/arggonstores/current/stack.sh' rotate-keys --keep-clear-key" "remote passes rotate-keys and its option to stack.sh on the host"; else ko "remote rotate-keys: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
: > "$T/deploy_key"
: > "$T/known_hosts"
reset_log
DEPLOY_SSH_KEY_FILE="$T/deploy_key" DEPLOY_KNOWN_HOSTS_FILE="$T/known_hosts" DEPLOY_SSH_PORT=2222 STACK_TLS=internal AGE_KEYGEN=/opt/age-keygen release remote plan > "$out" 2>&1
if [ "$?" = 0 ]; then ok "remote honours the key, the port and the certificate mode"; else ko "remote with a key failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has "-o ConnectTimeout=20 -p 2222 -i $T/deploy_key -o UserKnownHostsFile=$T/known_hosts deploy@stack.example.com" "remote uses the key, the known hosts file and the port when configured"
has "STACK_TLS='internal' AGE_KEYGEN='/opt/age-keygen'" "remote forwards the certificate mode and the key generator"
reset_log
STACK_PROJECT=rehearsal release remote plan > "$out" 2>&1
has "STACK_DIR='/opt/arggonstores' STACK_TLS='acme' STACK_PROJECT='rehearsal' bash" "remote forwards the compose project name when one is given"
refuses "a compose project name is checked before connecting" "compose project name" env STACK_PROJECT='Bad Name' release remote plan
refuses "an unreadable key file stops before connecting" "not readable" env DEPLOY_SSH_KEY_FILE=/missing release remote plan
refuses "a relative stack directory is refused" "absolute path" env DEPLOY_STACK_DIR=relative/path release remote plan
refuses "a missing host is refused" "DEPLOY_HOST" env DEPLOY_HOST= release remote plan
refuses "a host name with shell characters is refused" "not a host name" env 'DEPLOY_HOST=h;rm -rf /' release remote plan
refuses "an unknown certificate mode is refused" "STACK_TLS is" env STACK_TLS=maybe release remote plan
release remote > "$out" 2>&1
[ "$?" = 2 ] && ok "remote without arguments prints the usage" || ko "remote without arguments"

reset_log
release ship abc123 > "$out" 2>&1
if [ "$?" != 0 ] && [ ! -s "$LOG" ]; then ok "ship refuses a commit that is not a full sha before connecting"; else ko "ship with a bad commit"; fi
sha="$(printf '%040d' 9)"
release ship "$sha" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "ship succeeds"; else ko "ship failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has 'mkdir -p "$d"; tar -C "$d" -xf -; ln -sfn "$d" '"'"'/opt/arggonstores/current'"'" "ship extracts the release and switches current"
has "releases/$sha" "ship installs under the commit"
if [ -s "$T/ship.tar" ]; then
  members="$(tar -tf "$T/ship.tar" | sort | tr '\n' ' ')"
  for member in stack.sh compose/docker-compose.yml compose/Caddyfile.template compose/.env.example compose/app.env.example compose/postgres-init/10-roles.sh compose/systemd/arggonstores-backup.service compose/systemd/arggonstores-backup.timer; do
    case " $members " in *" $member "*) ok "ship carries $member" ;; *) ko "ship is missing $member" ;; esac
  done
  case "$members" in *scripts/*|*compose/production*) ko "ship carries files outside stack.sh and compose/" ;; *) ok "ship carries only stack.sh and compose/" ;; esac
else
  ko "ship sent nothing through ssh"
fi
printf 'Jwt__Secret=s3cret\n' | release app-env > "$out" 2>&1
if [ "$?" = 0 ] && [ "$(cat "$T/app.env" 2>/dev/null)" = "Jwt__Secret=s3cret" ]; then ok "app-env sends the settings through stdin"; else ko "app-env"; fi
has "umask 077; mkdir -p '/opt/arggonstores/env' && cat > '/opt/arggonstores/env/app.env'" "app-env writes the file with a private umask"
lacks "s3cret" "the settings never appear on the ssh command line"

echo "== release.sh verify-images"
sha="$(printf '%040d' 9)"
statement() { jq -cn --arg commit "$1" --arg workflow "${2:-.github/workflows/release.yml}" '[{verificationResult:{statement:{predicateType:"https://slsa.dev/provenance/v1",predicate:{buildDefinition:{externalParameters:{workflow:{path:$workflow}},resolvedDependencies:[{digest:{gitCommit:$commit}}]}}}}}]'; }
reset_log
statement "$sha" > "$T/attestations.json"
rm -f "$T/images.env"
release verify-images "$sha" "$T/images.env" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "verify-images succeeds with a provenance of this commit"; else ko "verify-images failed: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
aaaa="$(printf 'a%.0s' $(seq 1 64))"
expected="API=ghcr.io/arggon/arggonstores-api@sha256:$aaaa
WEB=ghcr.io/arggon/arggonstores-web@sha256:$aaaa
DB_SCRIPTS=ghcr.io/arggon/arggonstores-db-scripts@sha256:$aaaa
BACKUP=ghcr.io/arggon/arggonstores-backup@sha256:$aaaa"
[ "$(cat "$T/images.env")" = "$expected" ] && ok "verify-images writes the four references by digest" || ko "images.env: $(cut -c1-80 "$T/images.env" | tr '\n' '|')"
if grep -q "ghcr.io/Arggon/" "$LOG"; then ko "verify-images kept the owner in capitals and no registry would accept that name"; else ok "verify-images names the images with the owner in lower case"; fi
[ "$(stat -c %a "$T/images.env")" = 600 ] && ok "images.env is 0600" || ko "images.env mode $(stat -c %a "$T/images.env")"
for image in arggonstores-api arggonstores-web arggonstores-db-scripts arggonstores-backup; do
  has "docker buildx imagetools inspect ghcr.io/arggon/$image:sha-$sha --format {{json .Manifest}}" "verify-images resolves $image at the commit tag"
  has "gh attestation verify oci://ghcr.io/arggon/$image@sha256:$aaaa --repo Arggon/ArggonStores --format json" "verify-images checks the attestation of $image"
done
for foreign in commit workflow; do
  case "$foreign" in commit) statement "$(printf '%040d' 8)" ;; workflow) statement "$sha" .github/workflows/other.yml ;; esac > "$T/attestations.json"
  rm -f "$T/images.env"
  release verify-images "$sha" "$T/images.env" > "$out" 2>&1
  if [ "$?" != 0 ] && [ ! -s "$T/images.env" ]; then ok "a provenance of another $foreign stops verify-images before writing"; else ko "verify-images accepted a foreign $foreign"; fi
done
release verify-images abc "$T/images.env" > "$out" 2>&1
[ "$?" != 0 ] && ok "verify-images refuses a short commit" || ko "verify-images with a short commit"

echo "== release.sh smoke"
reset_log
release smoke live > "$out" 2>&1
if [ "$?" = 0 ]; then ok "smoke live succeeds"; else ko "smoke live failed: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
has "curl -sS --max-time 20 -o /dev/null -w %{http_code} https://arggonstores.com/" "smoke fetches the site"
has "curl -s -o /dev/null --max-time 10 -w %{http_code} https://api.arggonstores.com/health/ready" "smoke waits for the readiness of the API"
if [ "$(grep -nF -- "/health/ready" "$LOG" | head -n 1 | cut -d: -f1)" -lt "$(grep -nF -- "/api/auth/login" "$LOG" | head -n 1 | cut -d: -f1)" ]; then ok "smoke waits for the readiness before it logs in"; else ko "smoke logs in before the API is ready"; fi
has "-X POST -H Content-Type: application/json --data-binary @- https://api.arggonstores.com/api/auth/login" "smoke logs in on the API host with the credentials on stdin"
[ "$(jq -c . "$T/login-body" 2>/dev/null)" = '{"username":"admin","password":"p w d$1"}' ] && ok "the admin credentials reach the login body" || ko "the login body: $(head -c 120 "$T/login-body" 2>/dev/null)"
lacks "p w d" "the admin password never appears on a command line"
lacks "token-1" "the access token never appears on a command line"
has "smoke hsts api.arggonstores.com /health site=arggonstores.com" "smoke checks HSTS on the API and the site together"
has "smoke auth-read api.arggonstores.com site=" "smoke reads as the admin"
[ "$(cat "$T/auth-token")" = "token-1" ] && ok "the access token reaches auth-read through stdin" || ko "the token did not reach auth-read"
has "smoke anon-api api.arggonstores.com site=" "smoke checks the anonymous rejection"
has "smoke ready-mp api.arggonstores.com site=" "smoke checks the payment readiness"
has "smoke oauth-callback api.arggonstores.com site=" "smoke checks the OAuth callback"
has "smoke webhook-reject api.arggonstores.com site=" "smoke checks the unsigned webhook"
reset_log
release smoke staged > "$out" 2>&1
if [ "$?" = 0 ]; then has "smoke anon-api rel.api.arggonstores.com site=" "smoke staged targets the staged hosts"; else ko "smoke staged failed"; fi
release smoke elsewhere > "$out" 2>&1
[ "$?" = 2 ] && ok "smoke with an unknown target prints the usage" || ko "smoke with an unknown target"
if ADMIN_PASSWORD='' release smoke live > "$out" 2>&1; then ko "smoke ran without the admin password"; else ok "smoke refuses to run without the admin password"; fi

echo "== release.sh poll and dry-run"
rm -f "$T/curl-calls"
reset_log
release poll-start "$T/poll.log" > "$out" 2>&1 &
wait $!
[ "$?" = 0 ] && ok "poll-start returns without waiting for the poller" || ko "poll-start did not return"
grep -q "were not answering before the change" "$out" && ko "poll-start reports a failure where there was none: $(tail -n 1 "$out")" || ok "poll-start says nothing about failures when the live hosts answer"
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "no request to the live hosts failed" "$out"; then ok "poll-stop passes when every request succeeded"; else ko "poll-stop on success: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has "curl -s -o /dev/null --max-time 5 -w %{http_code} %{exitcode} %{errormsg} https://arggonstores.com/" "the poller probes the site"
has "curl -s -o /dev/null --max-time 5 -w %{http_code} %{exitcode} %{errormsg} https://api.arggonstores.com/health/live" "the poller probes the API liveness, and asks curl for its exit code"
rm -f "$T/curl-calls"
reset_log
FAKE_POLL_FAIL_AT=3 release poll-start "$T/poll.log" > "$out" 2>&1 &
wait $!
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q " 502 https://arggonstores.com/" "$out"; then ok "poll-stop fails listing the failed requests"; else ko "poll-stop on failure: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
[ ! -e "$T/poll.log.failing" ] && ok "poll-stop removes its note of the hosts that failed before the change" || ko "poll-stop left the note of the failing hosts behind"
[ "$(sed -n 's/^curl .*\(https[^ ]*\)$/\1/p' "$LOG" | sed -n '3p;4p' | sort -u | wc -l)" = 2 ] && ok "an HTTP error is not sent again" || ko "an HTTP error was sent again"
rm -f "$T/curl-calls"
reset_log
FAKE_POLL_REFUSE_AT=5 release poll-start "$T/poll.log" > "$out" 2>&1 &
wait $!
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "warning: 1 request(s) to the live hosts got no answer and answered at once when sent again" "$out" && grep -q "retried 000 (curl exit 7 Failed to connect to arggonstores.com port 443: Connection refused), then 200 https://" "$out"; then ok "a request that gets no answer and answers on the retry passes with a warning"; else ko "poll on a request that answers on the retry: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
grep -q "caddyserver/caddy/issues/8461" "$out" && ok "the warning names the issue of Caddy" || ko "the warning does not name the issue of Caddy"
[ "$(sed -n 's/^curl .*\(https[^ ]*\)$/\1/p' "$LOG" | sed -n '5p;6p' | sort -u | wc -l)" = 1 ] && ok "the retry sends the same request at once" || ko "the retry is not the same request at once"
rm -f "$T/curl-calls"
reset_log
FAKE_POLL_REFUSE_AT="5 6" release poll-start "$T/poll.log" > "$out" 2>&1 &
wait $!
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "000 (curl exit 7 Failed to connect to arggonstores.com port 443: Connection refused), again 000 (curl exit 7 Failed to connect to arggonstores.com port 443: Connection refused) https://arggonstores.com/" "$out"; then ok "a request that gets no answer twice fails, and the line says both attempts"; else ko "poll-stop on two requests with no answer: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
rm -f "$T/curl-calls"
reset_log
FAKE_POLL_REFUSE_AT=5 FAKE_POLL_FAIL_AT=6 release poll-start "$T/poll.log" > "$out" 2>&1 &
wait $!
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q " 000 (curl exit 7 Failed to connect to arggonstores.com port 443: Connection refused), again 502 https://" "$out"; then ok "a retry that answers with an error fails the job"; else ko "poll-stop on a retry that answers with an error: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
rm -f "$T/curl-calls"
reset_log
FAKE_POLL_REFUSE_AT="2 3" release poll-start "$T/poll.log" > "$T/poll-start.out" 2>&1 &
wait $!
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "000 (curl exit 7 Failed to connect" "$T/poll-start.out"; then ok "a host that refuses connections before the change is named with the reason, and does not fail the run"; else ko "poll with a host refusing connections before the change: $(tail -n 2 "$T/poll-start.out" | tr '\n' ' ')"; fi
rm -f "$T/curl-calls"
reset_log
FAKE_POLL_FAIL_AT="1 4" release poll-start "$T/poll.log" > "$out" 2>&1 &
wait $!
if grep -q "were not answering before the change" "$out" && grep -q "502 https://arggonstores.com/" "$out"; then ok "poll-start names the live hosts that do not answer before the change"; else ko "poll-start with a host that fails: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
sleep 2
release poll-stop "$T/poll.log" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "were failing before it" "$out" && grep -q " 502 https://api.arggonstores.com/health/live" "$out"; then ok "poll-stop passes when the live hosts were already failing, and lists what failed"; else ko "poll-stop with hosts that were failing: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
release poll-stop "$T/nowhere.log" > "$out" 2>&1
[ "$?" = 2 ] && ok "poll-stop without a started poller prints the usage" || ko "poll-stop without a poller"
release dry-run abc "$T/images.env" > "$out" 2>&1
[ "$?" != 0 ] && ok "dry-run refuses a short commit" || ko "dry-run with a short commit"

echo "== release.sh fetch-backups"
now="$(date -u +%Y%m%dT%H%M%SZ)"
old="$(date -u -d '2 days ago' +%Y%m%dT%H%M%SZ)"
rm -rf "$T/host-backups" "$T/my-backups" "$T/their-backups"
mkdir -p "$T/host-backups"
printf 'dump now' > "$T/host-backups/db-$now.age"
printf 'keys now' > "$T/host-backups/keys-$now.age"
printf 'dump old' > "$T/host-backups/db-$old.age"
printf 'keys old' > "$T/host-backups/keys-$old.age"
manifest="$(cd "$T/host-backups" && for f in *.age; do printf '%s\t%s\t%s\n' "$f" "$(stat -c %s "$f")" "$(sha256sum < "$f" | cut -d' ' -f1)"; done)"
export FAKE_SSH_MANIFEST="$manifest" FAKE_SSH_BACKUP_DIR="$T/host-backups"
release fetch-backups > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "needs the directory" "$out"; then ok "fetch-backups without a directory is refused"; else ko "fetch-backups without a directory: $(tail -n 1 "$out")"; fi
release fetch-backups --max-age 0 "$T/my-backups" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "above zero" "$out"; then ok "fetch-backups refuses an age of zero hours"; else ko "fetch-backups with --max-age 0: $(tail -n 1 "$out")"; fi
refuses "fetch-backups refuses a missing host" "DEPLOY_HOST" env DEPLOY_HOST= release fetch-backups "$T/my-backups"
[ ! -e "$T/my-backups" ] && ok "a refused fetch-backups creates nothing" || ko "a refused fetch-backups created the directory"
reset_log
release fetch-backups "$T/my-backups" > "$out" 2>&1
if [ "$?" = 0 ] && [ "$(ls "$T/my-backups" | wc -l)" = 4 ] && cmp -s "$T/host-backups/db-$now.age" "$T/my-backups/db-$now.age" && grep -q "copied 4 file(s)" "$out"; then ok "fetch-backups copies every backup of the host"; else ko "fetch-backups: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
[ "$(stat -c %a "$T/my-backups")" = 700 ] && [ "$(stat -c %a "$T/my-backups/db-$now.age")" = 600 ] && ok "the copies and their directory are private" || ko "the copies or their directory are not private"
has "stack.sh' backup-list" "fetch-backups asks the host for the list of the backups"
has "stack.sh' backup-tar db-$old.age db-$now.age keys-$old.age keys-$now.age" "fetch-backups brings every missing file in one stream"
reset_log
release fetch-backups "$T/my-backups" > "$out" 2>&1
if [ "$?" = 0 ] && grep -qF "copied 0 file(s) to $T/my-backups, 4 were already there" "$out"; then ok "a second fetch-backups brings nothing"; else ko "a second fetch-backups (exit $?): $(tail -n 2 "$out" | tr '\n' ' ')"; fi
lacks "backup-tar" "a second fetch-backups asks for no file"
rm -f "$T/my-backups/db-$now.age"
printf 'broken' > "$T/my-backups/keys-$old.age"
reset_log
release fetch-backups "$T/my-backups" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "copied 2 file(s)" "$out" && cmp -s "$T/host-backups/keys-$old.age" "$T/my-backups/keys-$old.age"; then ok "a missing file and a changed file are brought again"; has "stack.sh' backup-tar db-$now.age keys-$old.age" "only the missing file and the changed file are asked for"; else ko "fetch-backups with a missing and a changed file: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
FAKE_SSH_TAR_SKIP="keys-$now.age" release fetch-backups "$T/their-backups" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "keys-$now.age did not arrive" "$out" && [ ! -e "$T/their-backups/keys-$now.age" ] && [ ! -e "$T/their-backups/.incoming."* ]; then ok "a file that did not arrive fails the run and leaves nothing behind"; else ko "fetch-backups with a file that did not arrive: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
rm -rf "$T/their-backups"
tampered="$(printf '%s\n' "$manifest" | awk -F'\t' -v n="keys-$now.age" '$1 == n { print $1 "\t" $2 "\t" substr($3, 1, 62) "00"; next } { print }')"
FAKE_SSH_MANIFEST="$tampered" release fetch-backups "$T/their-backups" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "keys-$now.age arrived damaged" "$out" && [ ! -e "$T/their-backups/keys-$now.age" ] && [ -e "$T/their-backups/db-$old.age" ]; then ok "a file that does not match its checksum is not kept, and the whole ones stay"; else ko "fetch-backups with a damaged file: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
rm -rf "$T/their-backups"
FAKE_SSH_MANIFEST="$(printf '%s\n' "$manifest" | grep -v -- "-$now.age")" release fetch-backups --max-age 30 "$T/their-backups" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "the newest dump on the host is 4[0-9]h old (db-$old.age)" "$out" && [ ! -e "$T/their-backups/db-$old.age" ]; then ok "fetch-backups fails when the newest dump is older than the given age, and copies nothing"; else ko "fetch-backups with an old dump: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
rm -rf "$T/their-backups"
release fetch-backups --max-age 30 "$T/their-backups" > "$out" 2>&1
if [ "$?" = 0 ]; then ok "fetch-backups passes the age with a fresh dump"; else ko "fetch-backups with a fresh dump and --max-age: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
rm -rf "$T/their-backups"
FAKE_SSH_MANIFEST="$(printf '%s\n' "$manifest"; printf 'evil.sh\t12\t%s\n' "$(h a)")" release fetch-backups "$T/their-backups" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "evil.sh is not a backup" "$out"; then ok "a name of the manifest that is not a backup is refused"; else ko "fetch-backups with a name that is not a backup: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
lacks "backup-tar" "nothing is asked for a manifest with a name that is not a backup"
unset FAKE_SSH_MANIFEST FAKE_SSH_BACKUP_DIR FAKE_SSH_TAR_SKIP
reset_log
printf 'API=%s\n' "$API" > "$T/images.env"
release dry-run "$sha" "$T/images.env" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "has no DB_SCRIPTS" "$out" && [ ! -s "$LOG" ]; then ok "dry-run refuses an images file without the db-scripts image before connecting"; else ko "dry-run without DB_SCRIPTS: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
DB="$(digest db-scripts 3)"
printf 'API=%s\nDB_SCRIPTS=%s\n' "$API" "$DB" > "$T/images.env"
release dry-run "$sha" "$T/images.env" > "$out" 2>&1
if [ "$?" != 0 ] && grep -q "has no BACKUP" "$out" && [ ! -s "$LOG" ]; then ok "dry-run refuses an images file without the backup image before connecting"; else ko "dry-run without BACKUP: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
reset_log
BACKUP="$(digest backup 4)"
printf 'API=%s\nDB_SCRIPTS=%s\nBACKUP=%s\n' "$API" "$DB" "$BACKUP" > "$T/images.env"
release dry-run "$sha" "$T/images.env" > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "^release: commit $sha$" "$out" && grep -q "^API=$API$" "$out"; then ok "dry-run reports the commit and the images"; else ko "dry-run: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
has "bash '/opt/arggonstores/current/stack.sh' backup-image $BACKUP" "dry-run records the backup image of the commit on the host"
has "bash '/opt/arggonstores/current/stack.sh' plan" "dry-run ends with stack.sh plan on the host"
has "bash '/opt/arggonstores/releases/$sha/stack.sh' pending --dbscripts $DB" "dry-run lists the migrations the commit would apply with its own db-scripts image"
has "xf -; [ -e '/opt/arggonstores/current' ] || ln -sfn" "dry-run ships the tooling and only names current when the host has none"
if grep -q "without replacing current" "$out"; then ok "dry-run says that current was not replaced"; else ko "dry-run does not say that current was left alone"; fi
release ship "$sha" keep > "$out" 2>&1
if [ "$?" = 0 ] && grep -q "without replacing current" "$out"; then ok "ship keep leaves the release that is live alone"; else ko "ship keep: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
lacks "xf -; ln -sfn" "ship keep never replaces current"
release ship "$sha" later > "$out" 2>&1
[ "$?" = 2 ] && ok "ship with an unknown mode prints the usage" || ko "ship with an unknown mode"

echo "== provision-host.sh"
printf 'NAME="Ubuntu"\nID=ubuntu\nVERSION_CODENAME=noble\n' > "$T/os-release"
printf 'ID=almalinux\n' > "$T/os-release-other"
refuses "provision without SSH_USER is refused" "SSH_USER" env -u SSH_USER -u RELEASE bash "$root/scripts/deploy/provision-host.sh" --plan
if [ "$(id -u)" = 0 ]; then
  echo "skip provisioning without root is not checked: this harness runs as root"
else
  refuses "provision refuses to run without root" "run as root" env -u RELEASE SSH_USER=deploy bash "$root/scripts/deploy/provision-host.sh"
fi
SSH_PORT=2222 provision --plan > "$out" 2>&1
if [ "$?" = 0 ]; then ok "provision --plan succeeds from a checkout"; else ko "provision --plan: $(tail -n 3 "$out" | tr '\n' ' ')"; fi
plan_has() { grep -qF -- "$1" "$out" && ok "$2" || ko "$2 (missing: $1)"; }
plan_lacks() { grep -qF -- "$1" "$out" && ko "$2 (found: $1)" || ok "$2"; }
plan_has "apt-get update -qq" "provision refreshes the package lists"
plan_has "apt-get install -y -qq ca-certificates curl gnupg gettext-base age openssl jq ufw unattended-upgrades" "provision installs the tools the stack needs"
plan_has "curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc" "provision trusts Docker's ubuntu repository"
plan_has "write /etc/apt/sources.list.d/docker.list (0644) <<EOF" "provision writes the Docker repository"
plan_has "deb [arch=$arch signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu noble stable" "provision pins the repository to the codename and the architecture"
plan_has "apt-get install -y -qq docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin" "provision installs Docker with the compose plugin"
plan_has "systemctl enable --now docker" "provision starts Docker at boot"
plan_has "usermod -aG docker deploy" "provision lets the deploy user run docker"
plan_has '"max-size": "10m", "max-file": "5"' "provision bounds the docker logs when the daemon has no settings"
plan_has "systemctl restart docker" "provision restarts the daemon when it wrote its settings"
plan_has "install -d -o deploy -g deploy -m 0750 /opt/arggonstores" "provision creates the stack directory for the deploy user"
plan_has "sudo -u deploy env STACK_DIR=/opt/arggonstores STACK_TLS=acme PATH=" "provision initialises the stack directory as the deploy user"
plan_has "bash $root/scripts/deploy/stack.sh init" "provision runs stack.sh init from the release"
plan_has "chmod 0400 /opt/arggonstores/secrets/backup-age-identity" "provision keeps the backup identity private"
plan_has "write /etc/systemd/system/arggonstores-backup.service (0644) <<EOF" "provision installs the backup unit"
plan_has "ExecStart=/usr/bin/env bash /opt/arggonstores/current/stack.sh backup" "the backup unit points at the installed stack"
plan_has "Environment=STACK_DIR=/opt/arggonstores" "the backup unit tells stack.sh where the stack lives"
plan_has "OnCalendar=*-*-* 03:30:00 UTC" "the backup runs daily"
plan_has "systemctl enable --now arggonstores-backup.timer" "provision enables the backup timer"
plan_has "ufw default deny incoming" "provision closes everything else"
plan_has "ufw limit 2222/tcp" "provision keeps ssh open on its real port"
plan_has "ufw allow 80/tcp" "provision opens HTTP"
plan_has "ufw allow 443/tcp" "provision opens HTTPS"
plan_has "ufw allow 443/udp" "provision opens HTTP/3"
plan_has "ufw --force enable" "provision enables the firewall"
plan_has "write /etc/ssh/sshd_config.d/00-arggonstores.conf (0644) <<EOF" "provision closes ssh to passwords"
plan_has "PasswordAuthentication no" "ssh no longer takes a password"
plan_has "KbdInteractiveAuthentication no" "ssh no longer asks for one through PAM"
plan_has "PermitRootLogin prohibit-password" "root keeps its key and loses the password"
plan_has "sshd -t" "provision validates the ssh configuration before applying it"
plan_has "systemctl reload-or-restart ssh.service" "provision applies the ssh configuration without dropping its own session"
grep -qF -- 'prohibit-password | without-password | no) ;;' "$root/scripts/deploy/provision-host.sh" && ok "the check of sshd reads the name sshd -T gives to prohibit-password" || ko "the check of sshd would stop on a host that is closed to passwords: sshd -T prints without-password"
plan_lacks "@STACK_DIR@" "the unit placeholder is replaced"
SSH_PASSWORD_AUTH=yes provision --plan > "$out" 2>&1
if [ "$?" = 0 ]; then ok "provision --plan succeeds keeping the password logins"; else ko "provision --plan with SSH_PASSWORD_AUTH: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
plan_lacks "sshd_config.d" "provision leaves ssh alone when the password logins are kept"
plan_lacks "reload-or-restart ssh.service" "provision does not reload ssh when the password logins are kept"
refuses "provision refuses a value of SSH_PASSWORD_AUTH it cannot read" "SSH_PASSWORD_AUTH" env SSH_PASSWORD_AUTH=maybe provision --plan
STACK_TLS=internal ACME_EMAIL=ops@arggonstores.com provision --plan > "$out" 2>&1
if [ "$?" = 0 ]; then ok "provision forwards the certificate mode and the ACME email to stack.sh init"; else ko "provision --plan with STACK_TLS: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
plan_has "STACK_TLS=internal ACME_EMAIL=ops@arggonstores.com PATH=" "provision forwards the certificate mode and the ACME email to stack.sh init"
plan_lacks "authorized_keys" "provision writes no key for the deploy user unless one is given"
key='ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIExampleKeyValue0123456789 deploy@runner'
SSH_USER=arggon DEPLOY_SSH_PUBLIC_KEY="$key" provision --plan > "$out" 2>&1
if [ "$?" = 0 ]; then ok "provision --plan succeeds with the key of the deploy user"; else ko "provision --plan with a key: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
plan_has "useradd --create-home --shell /bin/bash arggon" "provision creates the deploy user when the host does not have it"
plan_has "install -d -o arggon -g arggon -m 0700 /home/arggon/.ssh" "provision creates the ssh directory of the deploy user"
plan_has "write /home/arggon/.ssh/authorized_keys (0600) <<EOF" "provision installs the key of the deploy user"
plan_has "$key" "the plan shows the key of the deploy user"
plan_has "chown arggon:arggon /home/arggon/.ssh/authorized_keys" "the key of the deploy user belongs to the deploy user"
plan_has "sudo -u arggon env STACK_DIR=/opt/arggonstores STACK_TLS=acme PATH=" "provision initialises the stack directory as the given user"
SSH_USER=arggon DEPLOY_SSH_PUBLIC_KEY="restrict $key" provision --plan > "$out" 2>&1
if [ "$?" = 0 ] && grep -qF "write /home/arggon/.ssh/authorized_keys (0600) <<EOF" "$out"; then ok "provision accepts a key that carries options"; else ko "provision with an optioned key: $(tail -n 2 "$out" | tr '\n' ' ')"; fi
refuses "provision refuses a public key with a second line" "not an ssh public key" env SSH_USER=arggon DEPLOY_SSH_PUBLIC_KEY="$key
ssh-rsa $key" "$T/bin/provision" --plan
refuses "provision refuses text that is not a public key" "not an ssh public key" env SSH_USER=arggon DEPLOY_SSH_PUBLIC_KEY="the administrator of this host" "$T/bin/provision" --plan
refuses "provision refuses other distributions" "only Ubuntu and Debian" env PROVISION_OS_RELEASE="$T/os-release-other" "$T/bin/provision" --plan
refuses "provision refuses a user name with shell characters" "not a user name" env 'SSH_USER=deploy;rm' "$T/bin/provision" --plan
refuses "provision prints the usage for an unknown option" "usage:" "$T/bin/provision" --plan --now

echo
echo "stack-scripts: $pass passed, $fail failed"
[ "$fail" = 0 ]
