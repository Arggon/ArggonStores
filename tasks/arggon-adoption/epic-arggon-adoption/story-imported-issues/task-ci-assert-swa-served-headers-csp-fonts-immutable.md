---
type: task
status: in_progress
id: task-ci-assert-swa-served-headers-csp-fonts-immutable
title: "CI: assert SWA served headers (CSP, fonts immutable)"
assignee: Arggon
branch: feat/task-ci-assert-swa-served-headers-csp-fonts-immutable
parent: story-imported-issues
labels: [infrastructure, security]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T07:47:03.464Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-task-ci-assert-swa-served-headers-csp-fonts-immutable
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-imported-issues/task-ci-assert-swa-served-headers-csp-fonts-immutable.md
  Leaves live only under a story. id is the filename stem: task-ci-assert-swa-served-headers-csp-fonts-immutable.
  CLI `arggon create task ci-assert-swa-served-headers-csp-fonts-immutable` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# CI: assert SWA served headers (CSP, fonts immutable)

## Context

La CSP y el cacheo de fuentes viven en `src/blazor/ArggonStores.Web/wwwroot/staticwebapp.config.json` (introducido en PR #125) y solo se verificaban manualmente con el emulador SWA. Este item agrega aserciones automatizadas.

## Acceptance

- [x] Test determinista en `tests/ArggonStores.Web.Tests/StaticWebAppConfigTests.cs`: parsea `staticwebapp.config.json` y afirma CSP en globalHeaders (default-src 'self', wasm-unsafe-eval, sdk.mercadopago.com, connect-src sin scheme https: desnudo) y ruta /fonts/* con `public, max-age=31536000, immutable`.
- [x] Paso "Assert SWA served headers (CSP, fonts immutable)" en `.github/workflows/ci.yml` (job ci): levanta el emulador SWA CLI (npx @azure/static-web-apps-cli@2.0.10) sobre wwwroot y afirma con curl el header CSP en `/` y `Cache-Control ... immutable` en `/fonts/inter-latin.woff2`.
- [x] Verificado localmente: emulador SWA sirve CSP en `/` y immutable en `/fonts/*`; test pasa (`dotnet test --filter StaticWebAppConfigTests`, 2/2); YAML validado; `dotnet build` y `dotnet format --verify-no-changes` verdes; `arggon validate` ok.

## Notes

### 2026-09-16 @Arggon
Origen: review de PR #125 (task-issue-23). Hoy la CSP solo se verifica con el emulador SWA manualmente. Agregar aserción en CI sobre la respuesta servida del SWA (/ → header Content-Security-Policy completo; /fonts/* → Cache-Control immutable), espejando los pasos del smoke del PR. Opción relacionada: CI ya escribe appsettings.Production.json en deploy — podría también reescribir la CSP con el FQDN exacto de la API para eliminar el wildcard *.azurecontainerapps.io si se considera muy amplio.

### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #164: hallazgo valioso - el folklore de no-CI era falso: ci.yml existe y corre en PRs/pushes a MASTER (no dev). Implemento ambas opciones: test determinista que parsea staticwebapp.config.json (CSP con default-src self, wasm-unsafe-eval, sdk.mercadopago, connect-src sin esquema https: suelto; fonts immutable) + paso de CI con emulador SWA y curl a / y /fonts. Nota: el paso correra por primera vez en el proximo PR a master; la reescritura deploy-time del FQDN queda documentada como opcion.
