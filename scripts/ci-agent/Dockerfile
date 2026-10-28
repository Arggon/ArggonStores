FROM ubuntu:24.04
ENV DEBIAN_FRONTEND=noninteractive TARGETARCH=linux-x64 AGENT_ALLOW_RUNASROOT=1
RUN apt-get update && apt-get install -y --no-install-recommends \
    curl git jq tzdata tzdata-legacy libicu74 ca-certificates python3 sudo wget unzip zip gnupg lsb-release iputils-ping \
 && wget -q https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb && dpkg -i packages-microsoft-prod.deb && rm packages-microsoft-prod.deb \
 && install -m 0755 -d /etc/apt/keyrings && curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc \
 && echo "deb [arch=amd64 signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu noble stable" > /etc/apt/sources.list.d/docker.list \
 && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - \
 && apt-get update && apt-get install -y --no-install-recommends powershell docker-ce-cli docker-buildx-plugin nodejs \
 && curl -sL https://aka.ms/InstallAzureCLIDeb | bash \
 && curl -fsSLo /usr/local/bin/bicep https://github.com/Azure/bicep/releases/latest/download/bicep-linux-x64 && chmod +x /usr/local/bin/bicep \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /azp
COPY start.sh .
RUN chmod +x start.sh
ENTRYPOINT ["./start.sh"]
# Chromium/Playwright runtime deps (cached browsers in _work skip `playwright install --with-deps`)
USER root
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends libglib2.0-0t64 libnss3 libnspr4 libdbus-1-3 libatk1.0-0t64 libatk-bridge2.0-0t64 libcups2t64 libxkbcommon0 libatspi2.0-0t64 libxcomposite1 libxdamage1 libxfixes3 libxrandr2 libgbm1 libpango-1.0-0 libcairo2 libasound2t64 libdrm2 libx11-6 libxcb1 libxext6 fonts-liberation && rm -rf /var/lib/apt/lists/*
