---
type: task
status: in_progress
id: task-repoint-rate-limit-tests-xml-doc-to-rate-limiting-087
title: Repoint rate-limit tests XML-doc to rate-limiting-087
assignee: Arggon
branch: feat/task-repoint-rate-limit-tests-xml-doc-to-rate-limiting-087
parent: story-arggon-adoption
labels: []
created: "2026-09-16"
updated: "2026-09-19"
claimed_at: "2026-09-19T16:25:26.118Z"
worktree_path: /home/arggon/Projects/ArggonStores-task-repoint-rate-limit-tests-xml-doc-to-rate-limiting-087
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/task-repoint-rate-limit-tests-xml-doc-to-rate-limiting-087.md
  Leaves live only under a story. id is the filename stem: task-repoint-rate-limit-tests-xml-doc-to-rate-limiting-087.
  CLI `arggon create task repoint-rate-limit-tests-xml-doc-to-rate-limiting-087` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Repoint rate-limit tests XML-doc to rate-limiting-087

## Context

Grep audit of `tests/ArggonStores.Api.Tests` rate-limit XML doc comments found two suites still naming specs/changes that no longer exist since the 2026-09-16 consolidation into `spec-rate-limiting-087` (which absorbed `storefront-order-rate-limiting-122` and the archived `storefront-public-read-hardening` openspec change).

## Acceptance

- [x] `StorefrontPaymentPreferenceRateLimitTests.cs` doc comment repointed from `spec storefront-order-rate-limiting` to `spec-rate-limiting-087`
- [x] `PublicReadRateLimitTests.cs` doc comment repointed from `spec storefront-public-read-hardening` to `spec-rate-limiting-087`
- [x] No behavior change (doc comments only); `dotnet build` green (0 errors). API test suite not run — nothing behavioral changed.
- [x] `task-issue-*` / `task-decide-*` doc references audited and left as-is: they point to in-tree tracker items that still exist (`story-imported-issues/`), not stale specs.

## Notes

### 2026-09-19 @Arggon
Grep audit + fix done. Two stale spec references repointed to spec-rate-limiting-087 (docs-only): (1) StorefrontPaymentPreferenceRateLimitTests.cs 'spec storefront-order-rate-limiting' -> spec-rate-limiting-087 (spec 087 header confirms it absorbed storefront-order-rate-limiting-122); (2) PublicReadRateLimitTests.cs 'spec storefront-public-read-hardening' -> spec-rate-limiting-087 (archived openspec change; anonymous public-read requirement now lives in 087). Other rate-limit doc refs (task-issue-9/38/39, task-decide-rate-limiting-for-mercadopago-webhook-endpoint) point to in-tree tracker items that still exist — left untouched. Zero behavior change; dotnet build green (0 errors); Api test suite not run (doc-comment-only). Acceptance ticked in body.

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED. PR #462 — auditoria completa del grep (2 referencias stale a specs absorbidas por spec-rate-limiting-087; referencias a items del tracker y matches fuera de Api.Tests rate-limit correctamente dejados); docs-only 2 lineas, build verde, Api.Tests justificadamente omitidos. Mergeado en dev.
