# Host-network sibling image for the E2E step (task-ci-e2e-sibling-image-with-chromium-deps).
#
# The E2E step runs `dotnet test` inside a `--network host` sibling created from the agent
# image. That image does not carry the Chromium/Playwright shared libraries, so every run
# paid `playwright install-deps chromium` (apt-get update + packages, ~35 s measured in build
# 1749) inside a throwaway container. This file bakes the same package set into a derived
# image, which the runner keeps between builds and reuses.
#
# Keep the tag in scripts/ci/run-host-network.sh (SIBLING_IMAGE_REV) in sync: bump it whenever
# this file changes so the cached image is rebuilt.
ARG BASE_IMAGE
FROM ${BASE_IMAGE}

# Package names mirror `playwright install-deps chromium` on Ubuntu 24.04 (noble).
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        libasound2t64 \
        libatk1.0-0t64 \
        libatk-bridge2.0-0t64 \
        libatspi2.0-0t64 \
        libcairo2 \
        libcups2t64 \
        libdbus-1-3 \
        libdrm2 \
        libexpat1 \
        libgbm1 \
        libglib2.0-0t64 \
        libnspr4 \
        libnss3 \
        libpango-1.0-0 \
        libx11-6 \
        libxcb1 \
        libxcomposite1 \
        libxdamage1 \
        libxext6 \
        libxfixes3 \
        libxkbcommon0 \
        libxrandr2 \
        libxrender1 \
    && rm -rf /var/lib/apt/lists/*

LABEL org.opencontainers.image.description="ArggonStores E2E host-network sibling (Chromium deps preinstalled)"
