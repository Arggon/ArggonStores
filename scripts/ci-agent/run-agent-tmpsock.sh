#!/bin/bash
# Usage: put AZP_TOKEN=<PAT> in /workspace/ci-agent/.env (mode 600), then run this.
set -e
SOCK="${SOCK:-/tmp/docker.sock}"   # host daemon socket; recover-after-reboot.sh may pass /var/run/docker.sock

docker rm -f ado-agent-arggon 2>/dev/null || true
docker run -d --name ado-agent-arggon -e TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE="$SOCK" --restart unless-stopped --network host \
  -v "$SOCK":/var/run/docker.sock -v ado-agent-arggon-data:/azp/_work -v ado-agent-arggon-usersecrets:/root/.microsoft/usersecrets \
  --env-file /workspace/ci-agent/.env -e AZP_URL=https://dev.azure.com/ArggonStores \
  -e AZP_POOL=Default -e CI=true -e NUGET_CERT_REVOCATION_MODE=offline -e AZURE_BICEP_USE_BINARY_FROM_PATH=true -e AZURE_BICEP_CHECK_VERSION=false -e AZP_AGENT_NAME=arggon-box ado-agent-arggon:1
