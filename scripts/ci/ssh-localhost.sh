#!/usr/bin/env bash
set -euo pipefail

dir="${1:?directory for the keys}"
port="${2:-2222}"
user="$(id -un)"
sshd="$(command -v sshd || true)"
[ -x "$sshd" ] || [ -x /usr/sbin/sshd ] || { echo "ssh-localhost: openssh-server is not installed" >&2; exit 1; }
[ -x "$sshd" ] || sshd=/usr/sbin/sshd
mkdir -p "$dir"
chmod 700 "$dir"
[ -f "$dir/host_ed25519" ] || ssh-keygen -q -t ed25519 -N '' -f "$dir/host_ed25519"
[ -f "$dir/deploy_key" ] || ssh-keygen -q -t ed25519 -N '' -f "$dir/deploy_key"
cp "$dir/deploy_key.pub" "$dir/authorized_keys"
chmod 600 "$dir/authorized_keys"
cat > "$dir/sshd_config" <<CONF
Port $port
ListenAddress 127.0.0.1
HostKey $dir/host_ed25519
AuthorizedKeysFile $dir/authorized_keys
PidFile $dir/sshd.pid
StrictModes no
PubkeyAuthentication yes
PasswordAuthentication no
KbdInteractiveAuthentication no
PermitRootLogin no
AllowTcpForwarding no
AllowAgentForwarding no
X11Forwarding no
UsePAM no
CONF
if [ ! -d /run/sshd ] && [ "$(id -u)" != 0 ] && command -v sudo > /dev/null; then sudo mkdir -p /run/sshd; fi
"$sshd" -D -f "$dir/sshd_config" > "$dir/sshd.log" 2>&1 < /dev/null &
for _ in $(seq 1 40); do
  ssh-keyscan -p "$port" -t ed25519 127.0.0.1 2>/dev/null > "$dir/known_hosts" || true
  [ -s "$dir/known_hosts" ] && break
  sleep 0.5
done
[ -s "$dir/known_hosts" ] || { echo "ssh-localhost: sshd did not listen on $port" >&2; cat "$dir/sshd.log" >&2; exit 1; }
ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o "UserKnownHostsFile=$dir/known_hosts" -i "$dir/deploy_key" -p "$port" "$user@127.0.0.1" true
printf 'DEPLOY_HOST=127.0.0.1\nDEPLOY_SSH_USER=%s\nDEPLOY_SSH_PORT=%s\nDEPLOY_SSH_KEY_FILE=%s/deploy_key\nDEPLOY_KNOWN_HOSTS_FILE=%s/known_hosts\n' "$user" "$port" "$dir" "$dir"
