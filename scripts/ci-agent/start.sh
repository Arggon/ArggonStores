#!/bin/bash
set -e
: "${AZP_URL:?}" "${AZP_TOKEN:?}"
AZP_POOL="${AZP_POOL:-Default}"; AZP_AGENT_NAME="${AZP_AGENT_NAME:-$(hostname)}"
cleanup() { [ -e config.sh ] && ./config.sh remove --unattended --auth PAT --token "$AZP_TOKEN" || true; }
if [ ! -x ./run.sh ]; then
  PKG=$(curl -fsS -u ":$AZP_TOKEN" "$AZP_URL/_apis/distributedtask/packages/agent?platform=linux-x64&top=1" | jq -r '.value[0].downloadUrl')
  curl -fsSL "$PKG" | tar zx
fi
if [ ! -f .agent ]; then
  ./config.sh --unattended --agent "$AZP_AGENT_NAME" --url "$AZP_URL" --auth PAT --token "$AZP_TOKEN" --pool "$AZP_POOL" --work /azp/_work --replace --acceptTeeEula
fi
exec ./run.sh
