#!/bin/bash




set -e
: "${AZP_URL:?}" "${AZP_TOKEN:?}"
AZP_POOL="${AZP_POOL:-Default}"; AZP_AGENT_NAME="${AZP_AGENT_NAME:-$(hostname)}"
cfg() { VSTS_AGENT_INPUT_TOKEN="$AZP_TOKEN" ./config.sh "$@"; }
cleanup() { [ -e config.sh ] && cfg remove --unattended --auth PAT || true; }
if [ ! -x ./run.sh ]; then
  PKG=$(curl -fsS -K - "$AZP_URL/_apis/distributedtask/packages/agent?platform=linux-x64&top=1" <<<"user = \":$AZP_TOKEN\"" | jq -r '.value[0].downloadUrl')
  curl -fsSL "$PKG" | tar zx
fi
if [ ! -f .agent ]; then
  cfg --unattended --agent "$AZP_AGENT_NAME" --url "$AZP_URL" --auth PAT --pool "$AZP_POOL" --work /azp/_work --replace --acceptTeeEula
fi
unset AZP_TOKEN VSTS_AGENT_INPUT_TOKEN
exec ./run.sh
