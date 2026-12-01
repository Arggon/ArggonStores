# Changelog

All notable changes to ArggonStores are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0] - 2026-12-01

### Added

- **Initial Open Source release (GNU AGPL-3.0 + Commercial dual licensing):** complete grocery POS, Backoffice, E-Commerce Storefront, and neighborhood Marketplace built on .NET 10, Aspire, and Blazor WebAssembly.
- **Federated Self-Hosting (`Deployment:Mode=SelfHosted`):** Docker Compose distribution (`docker-compose.yml`, `SELF_HOSTING.md`) with local filesystem Data Protection keys, decoupled Storefront/Marketplace feature flags, and automatic catalog/store registration against the official `arggonstores.com` cloud marketplace (ADR-0018).
- **Free-for-merchants production model:** 0 ARS/month and 0% per-sale platform commission on the official cloud (`Billing:SubscriptionsEnabled=false`, ADR-0017).
- **Multi-arch container publishing:** automated `linux/amd64` and `linux/arm64` images on GHCR (`ghcr.io/arggon/arggonstores-api` and `ghcr.io/arggon/arggonstores-web`) with SBOM and Build Provenance Attestations.
- **Product images:** sellers can attach 1–8 ordered images (PNG/JPEG/WebP, up to 2 MiB each) stored in PostgreSQL and served via immutable `/api/product-images/{id}` URLs across Storefront and POS.
- **Full GitHub Open Source governance:** CI workflow with coverage gates, CodeQL SAST, OpenSSF Scorecard, Dependabot, Contributor License Agreement (`CLA.md`), Devcontainer/Codespaces, and Security/Support/Trademarks policies.

### Fixed

- Allowed API origins in Static Web Apps `img-src` CSP so product images load cleanly in deployed environments.
