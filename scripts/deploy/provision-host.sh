#!/usr/bin/env bash
set -euo pipefail
set +x

STACK_DIR="${STACK_DIR:-/opt/arggonstores}"
SSH_USER="${SSH_USER:-}"
DEPLOY_SSH_PUBLIC_KEY="${DEPLOY_SSH_PUBLIC_KEY:-}"
RELEASE="${RELEASE:-}"
self="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
plan=0

usage() {
  cat >&2 <<'USAGE'
usage: sudo -E SSH_USER=<deploy user> DEPLOY_SSH_PUBLIC_KEY=<ssh public key of the deploy user> \
            [STACK_DIR=/opt/arggonstores] [STACK_TLS=acme|internal] [ACME_EMAIL=<address>] [RELEASE=<dir with stack.sh>] \
            [SSH_PASSWORD_AUTH=yes keeps the password logins of the host]
            bash provision-host.sh [--plan]
USAGE
  exit 2
}

die() { echo "provision: $*" >&2; exit 1; }
say() { echo "provision: $*"; }

run() {
  if [ "$plan" = 1 ]; then printf '%q ' "$@"; echo; else "$@"; fi
}

write() {
  local path="$1" body="$2" mode="${3:-0644}"
  if [ "$plan" = 1 ]; then printf 'write %s (%s) <<EOF\n%sEOF\n' "$path" "$mode" "$body"; return 0; fi
  printf '%s' "$body" > "$path"
  chmod "$mode" "$path"
}

while [ "$#" -gt 0 ]; do
  case "$1" in
    --plan) plan=1; shift ;;
    *) usage ;;
  esac
done

[ -n "$SSH_USER" ] || die "SSH_USER must name the user that deploys"
printf '%s' "$SSH_USER" | grep -Eq '^[a-z_][a-z0-9_-]*$' || die "SSH_USER is not a user name"
printf '%s' "$STACK_DIR" | grep -Eq '^/[A-Za-z0-9._/-]+$' || die "STACK_DIR must be an absolute path"
if [ -n "$DEPLOY_SSH_PUBLIC_KEY" ]; then
  key_pattern='^(([a-z0-9-]+(="[^"[:cntrl:]]*")?,)*[a-z0-9-]+(="[^"[:cntrl:]]*")? )?(ssh-ed25519|ssh-rsa|ecdsa-sha2-nistp(256|384|521)|sk-ssh-ed25519@openssh.com|sk-ecdsa-sha2-nistp256@openssh.com) [A-Za-z0-9+/]+={0,3}( [A-Za-z0-9._@+ -]+)?$'
  [[ "$DEPLOY_SSH_PUBLIC_KEY" =~ $key_pattern ]] || die "DEPLOY_SSH_PUBLIC_KEY is not an ssh public key"
fi
case "${SSH_PASSWORD_AUTH:-no}" in
  no | yes) ;;
  *) die "SSH_PASSWORD_AUTH is 'no' or 'yes'" ;;
esac
if [ -z "$RELEASE" ]; then
  if [ -d "$self/compose" ]; then RELEASE="$self"; else RELEASE="$(cd "$self/../.." && pwd)"; fi
fi
[ -f "$RELEASE/scripts/deploy/stack.sh" ] || die "stack.sh was not found under $RELEASE"
[ -f "$RELEASE/compose/production/systemd/arggonstores-backup.service" ] || die "the systemd units were not found under $RELEASE"

if [ "$plan" = 0 ]; then
  [ "$(id -u)" = 0 ] || die "run as root: sudo -E bash provision-host.sh"
  [ ! -f /.dockerenv ] || die "refusing to run inside a container"
fi
[ -r "${PROVISION_OS_RELEASE:-/etc/os-release}" ] || die "the os-release file was not found"
. "${PROVISION_OS_RELEASE:-/etc/os-release}"
case "${ID:-}" in
  ubuntu | debian) ;;
  *) die "only Ubuntu and Debian are supported (this host is '${ID:-unknown}')" ;;
esac
[ -n "${VERSION_CODENAME:-}" ] || die "the os-release file has no VERSION_CODENAME"

arch="$(dpkg --print-architecture)"
case "$arch" in
  amd64) ;;
  arm64) ;;
  *) die "unsupported architecture '$arch'" ;;
esac
ssh_port="${SSH_PORT:-}"
if [ -z "$ssh_port" ]; then
  if [ "$plan" = 1 ]; then ssh_port=22; else ssh_port="$(sshd -T 2>/dev/null | awk '$1 == "port" {print $2; exit}')"; fi
fi
: "${ssh_port:=22}"

export DEBIAN_FRONTEND=noninteractive
run apt-get update -qq
run apt-get install -y -qq ca-certificates curl gnupg gettext-base age openssl jq ufw unattended-upgrades
if [ "$plan" = 1 ] || ! apt-cache policy docker-ce 2>/dev/null | grep -q cat /etc/apt/keyrings/docker.asc; then
  run install -m 0755 -d /etc/apt/keyrings
  run curl -fsSL "https://download.docker.com/linux/$ID/gpg" -o /etc/apt/keyrings/docker.asc
  run chmod a+r /etc/apt/keyrings/docker.asc
  write /etc/apt/sources.list.d/docker.list "deb [arch=$arch signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/$ID $VERSION_CODENAME stable
"
  run apt-get update -qq
fi
run apt-get install -y -qq docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
run systemctl enable --now docker
if id -u "$SSH_USER" > /dev/null 2>&1; then
  home="$(getent passwd "$SSH_USER" | cut -d: -f6)"
else
  run useradd --create-home --shell /bin/bash "$SSH_USER"
  if [ "$plan" = 1 ]; then home="/home/$SSH_USER"; else home="$(getent passwd "$SSH_USER" | cut -d: -f6)"; fi
fi
run usermod -aG docker "$SSH_USER"
if [ -n "$DEPLOY_SSH_PUBLIC_KEY" ]; then
  run install -d -o "$SSH_USER" -g "$SSH_USER" -m 0700 "$home/.ssh"
  write "$home/.ssh/authorized_keys" "$DEPLOY_SSH_PUBLIC_KEY
" 0600
  run chown "$SSH_USER:$SSH_USER" "$home/.ssh/authorized_keys"
fi

if [ "$plan" = 1 ] || [ ! -f /etc/docker/daemon.json ]; then
  wrote_daemon=1
  write /etc/docker/daemon.json '{
  "log-driver": "json-file",
  "log-opts": { "max-size": "10m", "max-file": "5" }
}
' 0644
else
  wrote_daemon=0
fi
if [ "$wrote_daemon" = 1 ]; then run systemctl restart docker; fi

write /etc/apt/apt.conf.d/20auto-upgrades 'APT::Periodic::Update-Package-Lists "1";
APT::Periodic::Unattended-Upgrade "1";
'

run install -d -o "$SSH_USER" -g "$SSH_USER" -m 0750 "$STACK_DIR"
init_env=(STACK_DIR="$STACK_DIR" STACK_TLS="${STACK_TLS:-acme}")
for key in SITE_ADDRESS API_ADDRESS REL_SITE_ADDRESS REL_API_ADDRESS PUBLIC_API_URL ACME_EMAIL; do
  if [ -n "${!key:-}" ]; then init_env+=("$key=${!key}"); fi
done
run sudo -u "$SSH_USER" env "${init_env[@]}" PATH="$PATH" bash "$RELEASE/scripts/deploy/stack.sh" init
run chmod 0400 "$STACK_DIR/secrets/backup-age-identity"

for unit in arggonstores-backup.service arggonstores-backup.timer; do
  body="$(tr -d '\r' < "$RELEASE/compose/production/systemd/$unit" | sed "s#@STACK_DIR@#$STACK_DIR#g")"
  write "/etc/systemd/system/$unit" "$body" 0644
done
run systemctl daemon-reload
run systemctl enable --now arggonstores-backup.timer

run ufw default deny incoming
run ufw default allow outgoing
run ufw limit "$ssh_port/tcp"
run ufw allow 80/tcp
run ufw allow 443/tcp
run ufw allow 443/udp
run ufw --force enable

if [ "${SSH_PASSWORD_AUTH:-no}" = no ]; then
  run install -d -m 0755 /etc/ssh/sshd_config.d
  write /etc/ssh/sshd_config.d/00-arggonstores.conf 'PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin prohibit-password
'
  run sshd -t
  if [ "$plan" = 0 ]; then
    sshd_value() { sshd -T | awk -v name="$1" '$1 == name { print $2; exit }'; }
    [ "$(sshd_value passwordauthentication)" = no ] || die "sshd would still accept passwords: a setting of this host comes before sshd_config.d"
    case "$(sshd_value permitrootlogin)" in
      prohibit-password | without-password | no) ;;
      *) die "sshd would still let root in with a password: a setting of this host comes before sshd_config.d" ;;
    esac
  fi
  run systemctl reload-or-restart ssh.service
fi

say "ready: docker, the stack directory $STACK_DIR, the backup timer and the firewall (ssh $ssh_port, 80 and 443)"
if [ "${SSH_PASSWORD_AUTH:-no}" = no ]; then say "ssh accepts keys only; root keeps its key until the one used to provision is removed"; fi
if [ -n "$DEPLOY_SSH_PUBLIC_KEY" ]; then say "next: the deploy user $SSH_USER accepts the given key over ssh; drop the key used to provision from root once a release works"; fi
say "next: point the DNS at this host, ship a release and run stack.sh doctor as $SSH_USER"
