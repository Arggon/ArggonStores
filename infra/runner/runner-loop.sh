#!/usr/bin/env bash
# Ephemeral GitHub Actions runner loop for ArggonStores (task-ci-trim-free-tier).
# Runs as user `runner` under systemd unit gh-runner. Each iteration:
#   1. mints a fresh registration token with the fine-grained PAT in /etc/gh-runner/pat
#      (repo Arggon/ArggonStores only, permission "Administration: Read and write");
#   2. registers an --ephemeral runner (labels self-hosted,linux,arm64,oracle-a1);
#   3. runs exactly one job; GitHub auto-removes the registration afterwards;
#   4. wipes the job workspace and leftover containers, then loops.
# Install: sudo install -o root -m 0755 runner-loop.sh /opt/gh-runner/runner-loop.sh
set -euo pipefail

REPO="${GH_RUNNER_REPO:-Arggon/ArggonStores}"
LABELS="${GH_RUNNER_LABELS:-self-hosted,linux,arm64,oracle-a1}"
RUNNER_DIR="$HOME/actions-runner"
PAT_FILE=/etc/gh-runner/pat

[ -r "$PAT_FILE" ] || { echo "missing $PAT_FILE (see the runbook)"; sleep 300; exit 1; }

# Toolchain the workflows expect on PATH (setup-dotnet installs into DOTNET_INSTALL_DIR
# without sudo; pwsh is a dotnet global tool).
cat > "$RUNNER_DIR/.env" <<ENV
DOTNET_INSTALL_DIR=$HOME/.dotnet
DOTNET_ROOT=$HOME/.dotnet
PATH=$HOME/.dotnet:$HOME/.dotnet/tools:/usr/local/bin:/usr/bin:/bin
ENV

cleanup() {
  rm -rf "$RUNNER_DIR/_work"
  docker ps -aq | xargs -r docker rm -f >/dev/null 2>&1 || true
  docker volume prune -f >/dev/null 2>&1 || true
  # Keep pulled images (postgres) and ~/.nuget, ~/.cache/ms-playwright as warm caches.
}

token="$(curl -fsS -X POST \
  -H "Authorization: Bearer $(cat "$PAT_FILE")" \
  -H "Accept: application/vnd.github+json" \
  -H "X-GitHub-Api-Version: 2022-11-28" \
  "https://api.github.com/repos/$REPO/actions/runners/registration-token" | jq -r .token)"
[ -n "$token" ] && [ "$token" != "null" ] || { echo "could not mint a registration token"; sleep 120; exit 1; }

cd "$RUNNER_DIR"
rm -f .runner .credentials .credentials_rsaparams
./config.sh --unattended --ephemeral \
  --url "https://github.com/$REPO" --token "$token" \
  --name "oracle-a1-$(hostname)-$(date +%s)" --labels "$LABELS" --work _work --replace

trap cleanup EXIT
./run.sh
