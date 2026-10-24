#!/bin/bash
# Agent container entrypoint. Never prints AZP_TOKEN and never puts it in argv (visible in
# host `ps`): curl reads it from a config on stdin, config.sh from VSTS_AGENT_INPUT_TOKEN
# (the agent reads VSTS_AGENT_INPUT_<ARG>), set only for that one command. Both are unset
# before run.sh, so pipeline jobs don't inherit the PAT.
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
