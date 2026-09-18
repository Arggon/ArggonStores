---
type: task
status: in_progress
id: task-issue-61
title: "issue #61: CSS muerto: utilidad .font-label referenciada 16+ veces pero sin regla en app.css"
assignee: Arggon
branch: feat/task-issue-61
parent: story-imported-issues
labels: [enhancement, blazor, priority-low]
created: "2026-09-16"
updated: "2026-09-18"
claimed_at: "2026-09-18T03:48:42.098Z"
issue: 61
worktree_path: /home/arggon/Projects/ArggonStores-task-issue-61
---
### Problema
La clase `font-label` se usa en `Storefront.razor`, `CheckoutPanel.razor`, `PosAddItemModalLayout.razor`, etc. (16+ usos), pero Tailwind v4 no tiene esa utilidad y `app.css` solo define `.font-headline` manualmente — `font-label` no genera ninguna regla (verificado en PR #336). Pariente de #325 (token shadow-hero muerto).

### Solución propuesta
Definir `--font-label` + utilidad `font-label` en el `@theme` de Tailwind (ver DESIGN.md) o reemplazar los usos por la utilidad correcta.

### Verificación
`npm run build:css` genera la regla y el render visual no cambia (o cambia al tipografía intended de DESIGN.md).

### Aceptación
- [x] Regla `.font-label { font-family: var(--font-family-label); }` definida en `Styles/app.css` siguiendo el patrón existente de `.font-headline` (regla CSS plana junto a ella, sin inventar un mecanismo nuevo).
- [x] `npm run build:css` regeneró `wwwroot/css/app.css` y ahora contiene `.font-label{font-family:var(--font-family-label)}` y emite el token `--font-family-label` (antes tree-shakeado por no tener usos).
- [x] Los 8 componentes que usan `font-label` (.razor) quedan intactos — la clase ahora resuelve a la tipografía label de DESIGN.md (§3: Inter + tracking expandido).
- [x] `dotnet build` verde y `dotnet test tests/ArggonStores.Web.Tests` verde (1322/1322).

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #61

### 2026-09-18 @Arggon
Implementado: regla .font-label { font-family: var(--font-family-label); } agregada en Styles/app.css junto a .font-headline (mismo patrón CSS plano); el token @theme ya existia (DESIGN.md secion 3) pero estaba tree-shakeado por falta de usos. CSS regenerado con npm run build:css: wwwroot/css/app.css ahora contiene .font-label{font-family:var(--font-family-label)} y emite --font-family-label. Los 8 componentes que usan font-label quedaron intactos. dotnet build verde; dotnet test tests/ArggonStores.Web.Tests 1322/1322. Nota: la regeneracion tambien emite .lowercase (catch-up del scan implicito de Tailwind sobre comentarios .cs posteriores al ultimo rebuild; ningun markup la usa). Aceptacion completada en el task md. Commit 91f6726f.

### 2026-09-18 @Arggon
Review verdict (coordinator): APPROVED. PR #435 — regla plana junto a .font-headline (patrón existente, sin mecanismo nuevo); verificado en el generado (.font-label{font-family:var(--font-family-label)} + token emitido); catch-up .lowercase benigno y documentado; 8 usos intactos; build + suite 1322/1322. Mergeado en dev. Issue GH #339 cerrado.
