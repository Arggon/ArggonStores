---
type: task
status: todo
id: task-unified-login-and-marketplace-header
title: "Unified login (single page for all roles) + marketplace header shows 'entrar al POS' when signed in (reqs 3+4)"
parent: commerce-capabilities-per-store-unified-auth-ux
labels: [blazor, ux, auth]
created: "2026-09-19"
updated: "2026-09-19"
---


<!--
  Placement (v0): tasks/arggon-adoption/epic-arggon-adoption/commerce-capabilities-per-store-unified-auth-ux/task-unified-login-and-marketplace-header.md
  Leaves live only under a story. id is the filename stem: task-unified-login-and-marketplace-header.
  CLI `arggon create task unified-login-and-marketplace-header` adds the task- prefix (do not pass it twice).
  parent MUST be the story id. Omit assignee when unassigned. Omit blocked_reason unless status is blocked.
-->

# Unified login (single page for all roles) + marketplace header shows 'entrar al POS' when signed in (reqs 3+4)

## Context

<!-- Why this task exists. -->

## Acceptance

- [ ] 

## Notes

### 2026-09-19 @Arggon
Requisitos originales del producto (2026-09-19): (R3) 'cuando se esta logeado en una tienda y luego moverme dentro de /marketplace no deberia aparecer la opcion de iniciar sesion sino la de entrar al pos.' (R4) 'el inicio de sesion debe estar unificado para clientes, administrador, vendedor o cualquier rol. Actualmente hay dos login separados uno en /login y otro en /account/login.'

### 2026-09-19 @Arggon
Review verdict (coordinator): APPROVED tras rework. PR #479 — decision de backends separados con analisis de colision y presupuesto de rate-limit ejemplares; heuristica @ con fallback correcto (la correccion no depende de la heuristica); 301 dual + redirect cliente; open-redirect guard. GAP del primer review corregido: PublicLayout ahora bootstrapea AMBOS contenedores (restore one-shot idempotente), cubriendo hard-reload de paginas publicas sin gate — re-verificado por mi con el repro exacto (registro → FULL nav a /marketplace → menu de cuenta, sin link de login; anonimo intacto). Hallazgo del refresh en particion Login documentado como follow-up API-side en la spec. Suite 1430/1430 + 2 tests nuevos del flip. Requisitos R3+R4 del producto cumplidos. Mergeado en dev.
