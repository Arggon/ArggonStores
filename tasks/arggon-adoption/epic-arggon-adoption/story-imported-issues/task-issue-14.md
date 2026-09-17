---
type: task
status: in_progress
id: task-issue-14
title: "issue #14: Web: tipar el parámetro Type de Toast.razor como ToastType (la semántica ARIA degrada en silencio con strings)"
assignee: Arggon
branch: feat/task-issue-14
parent: story-imported-issues
labels: [enhancement, blazor]
created: "2026-09-16"
updated: "2026-09-17"
claimed_at: "2026-09-17T04:58:05.053Z"
issue: 14
worktree_path: /home/arggon/Projects/ArggonStores-am-task-issue-14
---
### Contexto

Follow-up del code review del change archivado `2026-09-14-update-toast-a11y-and-cleanup` (issue #300). El review de buenas prácticas lo clasificó should-fix diferido: hacerla ahora inflaría un change de accesibilidad.

### Problema

`Toast.razor` recibe `Type` como `string` y tres switches dependen del literal `"error"` (comparación ordinal y case-sensitive): clases del contenedor, clases del botón y —desde #300— el **rol ARIA** (`AriaRole => Type == "error" ? "alert" : "status"`).

El host puentea el enum vía `currentToast.Type.ToString().ToLowerInvariant()`. Cuando `ToastType` vuelva a crecer (p. ej. re-agregar `Error` al migrar los toasts de error del POS al servicio centralizado), cualquier valor nuevo, misspelled o con case incorrecto compila y degrada **silenciosamente a `status` (polite)**: fallo de semántica asertiva sin ayuda del compilador.

### Propuesta

- Tipar `[Parameter] Type` como `ToastType` (enum) y mapear rol/clases por miembro con una única fuente de verdad (todos los ~16 call sites están en-repo y son mecánicos: `CheckoutPaymentModal`, `AdjustShiftModal`, `OpenShiftModal`, `CloseShiftScreen`, `CashMovementModal`, `ProductSearch` ×2, `Inventory`, `Checkout`, `StoreSettings`, `CashReconciliation`, host del storefront).
- De paso (mismo change natural): re-agregar `ToastType.Error` cuando exista el consumidor, y limpiar la maquinaria interna de timer del componente (`Duration`/`dismissTimer`/`removeTimer`) si todos los POS migran al servicio (hoy es reachable-but-redundant; ver design.md del change archivado, non-goal explícito).

### Verificación

- `dotnet build` + `dotnet test tests/ArggonStores.Web.Tests` verdes.
- bUnit: `ToastTest` (error→`alert`, success/info→`status`) sigue pasando con el enum.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #14

### Acceptance

- [x] `[Parameter] Type` de `Toast.razor` tipado como `ToastType` (enum), rol/clases mapeados por miembro con única fuente de verdad.
- [x] `ToastType.Error` y `ToastType.Warning` re-agregados: error/warning → `role="alert"`, info/success → `role="status"`; colores según tokens DESIGN.md (error-container / secondary-container).
- [x] Todos los call sites migrados de strings al enum (13 archivos; lista en el PR). Valores desconocidos/misspelled ya no compilan — desaparece la degradación silenciosa de ARIA.
- [x] `dotnet build` (slnx raíz) verde.
- [x] `dotnet test tests/ArggonStores.Web.Tests` verde: 1009/1009, incl. ToastTest con error→alert, warning→alert, success/info→status.


### 2026-09-17 @Arggon
Review verdict (coordinator): APPROVED. PR #160: Type tipado a ToastType + variantes Error/Warning (cubre la sustancia de task-unify-toasttype-enum-with-error-rendering - cierre referenciado aparte); ARIA single-source: Error/Warning - role=alert asertivo, Info/Success - status; colores por tokens de DESIGN.md; 13 archivos de call sites migrados - la degradacion silenciosa de ARIA ahora es error de compilacion. 1009/1009. Timer interno del componente sin tocar (fuera de scope).
