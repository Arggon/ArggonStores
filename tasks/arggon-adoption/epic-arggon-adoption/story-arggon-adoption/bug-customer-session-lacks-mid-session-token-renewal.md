---
type: bug
status: in_progress
id: bug-customer-session-lacks-mid-session-token-renewal
title: Customer session lacks mid-session token renewal
assignee: Arggon
branch: fix/bug-customer-session-lacks-mid-session-token-renewal
parent: story-arggon-adoption
labels: [reliability]
created: "2026-09-16"
updated: "2026-09-16"
claimed_at: "2026-09-16T21:17:21.190Z"
worktree_path: /home/arggon/Projects/ArggonStores-am-bug-customer-session-lacks-mid-session-token-renewal
---
<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/story-arggon-adoption/bug-customer-session-lacks-mid-session-token-renewal.md
  Leaves live only under a story. id is the filename stem: bug-customer-session-lacks-mid-session-token-renewal.
  CLI `arggon create bug customer-session-lacks-mid-session-token-renewal` adds the bug- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Customer session lacks mid-session token renewal

## Context

<!-- What went wrong / how to reproduce. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-16 @Arggon
Origen: ola W01 (PR #90). `spec-customer-session-044`: `CustomerHttpService` no tiene interceptor de 401 ni renewal proactivo — solo se renueva al cargar la página (`CustomerSessionState.InitializeAsync`). Un JWT de acceso expirado a mitad de sesión deja al cliente trabado hasta recargar. Especifica el gap vs el contrato de silent-refresh que sí tiene el staff (spec-session-persistence-100).
