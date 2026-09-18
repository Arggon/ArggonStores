---
type: task
status: done
id: task-issue-57
title: "issue #57: Storefront: no existe página UI de registro de clientes (/account/register da 404)"
assignee: Arggon
branch: feat/task-issue-57
parent: story-imported-issues
labels: [enhancement, blazor, ux]
created: "2026-09-16"
updated: "2026-09-16"
issue: 57
---
### Problema
Detectado en el smoke manual de #278. La API expone `POST /api/account/register` (se registró un cliente shopper@test.com vía API), pero no existe página UI de registro: `/account/register` devuelve 404. Los compradores no pueden crear cuenta de cliente desde la tienda.

### Solución propuesta
- Crear página de registro de cliente en Blazor (nombre, email, password) consumiendo el endpoint existente, con estilo Cart Arc (DESIGN.md) y redirección post-registro.

### Verificación
- bUnit de la página + smoke manual de registro end-to-end.

---
_Migrado desde Arggon/ArggonStores#undefined (fork de migración a ArggonManager; el número original permanece en el repo original)._
> imported from issue #57

---

## Acceptance

- [x] `/account/register` existe (`Pages/Account/AccountRegister.razor`, `PublicLayout`, sin `CustomerAuthGate` — accesible a invitados); visitante autenticado que se registra es llevado a su perfil.
- [x] Formulario: nombre completo, email, teléfono (opcional), contraseña + confirmación, con etiquetas visibles (patrón label-wrapper PR #336 / task-issue-63).
- [x] Validación cliente espejo de la API (`CustomerAccountService`): nombre requerido, formato email, contraseña ≥8 con letra y dígito, confirmación coincide.
- [x] `ICustomerAccountClient.RegisterAsync` / `CustomerAccountClient` añadidos, reutilizando el pipeline antiforgery existente (`CustomerHttpService`); errores del servidor (email duplicado, contraseña débil) se muestran con el mensaje del API.
- [x] Registro exitoso hace auto sign-in (`CustomerSession.ApplySignIn`) y navega a `account/profile` (contrato: API ya fija la cookie de refresh y devuelve `CustomerAuthResponse{AccessToken, Customer}`).
- [x] Enlace "¿No tienes cuenta? Regístrate" en el panel de `CustomerAuthGate`.
- [x] 7 tests bUnit nuevos (`AccountRegisterPageTest`): etiquetas visibles, validaciones cliente, error de servidor renderizado, submit deshabilitado mientras carga, éxito llama RegisterAsync + ApplySignIn + navega a perfil. Suite completa `dotnet test tests/ArggonStores.Web.Tests`: 912 passed, 0 failed.
- [x] `dotnet build` raíz verde; `arggon validate --json` ok.

### 2026-09-16 @Arggon
Review verdict (coordinator): APPROVED. PR #127: página /account/register fuera del CustomerAuthGate (guests la alcanzan), label-wrapper visible en todos los campos, validación client espejo de la API, errores tipados del server renderizados, auto sign-in con CustomerAuthResponse + navegación a profile (contrato verificado: refresh cookie HttpOnly + token). Links desde login/gate. 7 tests bUnit; 912/912. Smoke E2E del flujo antiforgery en navegador real delegado al coordinator.

### 2026-09-17 @Arggon
Smoke E2E (delegado, PASS): registro completo en navegador real — link del panel de login → /account/register sin gate para invitados; registro nuevo → POST 200 → auto sign-in → /account/profile con identidad renderizada; email duplicado → 409 con mensaje verbatim; password débil → validación client sin llamadas de red; regresiones sanas (hard load /account/orders resuelve a empty-state; guest checkout 201 sin toast de error). Evidencia: /tmp/smoke-reg-*.png. Hallazgo archivado: botón Iniciar Sesión del header hard-codeado, no ligado a CustomerSession.
