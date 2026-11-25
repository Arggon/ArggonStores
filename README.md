# ArggonStores

Grocery POS + e-commerce monorepo: .NET 10 API (Clean Architecture + Aspire), Blazor WASM POS + e-commerce.

## Prerequisites

| Herramienta            | Versión | Instalación                                                                                |
| ---------------------- | ------- | ------------------------------------------------------------------------------------------ |
| **.NET SDK**           | 10.0+   | [dotnet.microsoft.com](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)            |
| **Docker Desktop**     | Última  | [docker.com](https://www.docker.com/products/docker-desktop/) — habilitar integración WSL2 |
| **Aspire CLI**         | 17.0.0  | `curl -sSL https://aspire.dev/install.sh \| bash -s -- --version 17.0.0 --skip-path -i "$HOME/.aspire/bin"` |
| **Node.js** (opcional) | 22+     | Solo si modificás Tailwind CSS                                                             |

> **Importante:** Docker Desktop debe estar **abierto y funcionando** antes de ejecutar cualquier comando Aspire. Si ves contenedores como `unhealthy`, probablemente Docker no está corriendo.

> Aspire 17.0.0 (2026-11-25): AppHost usa `Microsoft.NET.Sdk` con `Aspire.Hosting.AppHost`/`Aspire.Hosting.Dotnet` 17.0.0 y `AspireUseCliBundle=true`; la CLI debe coincidir con el SDK e instalarse con el script oficial (el paquete `dotnet tool` no incluye el bundle DCP que el AppHost necesita). Agregá `$HOME/.aspire/bin` al PATH. La integración cliente `Aspire.Azure.Npgsql.EntityFrameworkCore.PostgreSQL` se queda en 13.6.5 (última estable; NuGet no publica 17.0.0 estable para ese paquete) y se revisará en el próximo bump.

---

[codebase-memory-mcp](https://deusdata.github.io/codebase-memory-mcp/)

One-line install (macOS / Linux):

```bash
curl -fsSL https://raw.githubusercontent.com/DeusData/codebase-memory-mcp/main/install.sh | bash -s -- --ui
```

Windows (PowerShell):

```powershell
# 1. Download the installer
Invoke-WebRequest -Uri https://raw.githubusercontent.com/DeusData/codebase-memory-mcp/main/install.ps1 -OutFile install.ps1

# 2. (Optional but recommended) Inspect the script
notepad install.ps1

# 3. Unblock the downloaded file (removes Mark-of-the-Web restriction added by browsers/Invoke-WebRequest)
Unblock-File .\install.ps1

# 4. Run it
.\install.ps1
```

---

[sentrux](https://github.com/sentrux/sentrux)

Architectural quality sensor for AI agents (MCP). Wire it in your local agent
config (MCP client settings) — only the binary needs to be installed:

macOS:

```bash
brew install sentrux/tap/sentrux
```

Linux:

```bash
curl -fsSL https://raw.githubusercontent.com/sentrux/sentrux/main/install.sh | sh
```

Windows (PowerShell):

```powershell
# 1. Download the binary
Invoke-WebRequest -Uri https://github.com/sentrux/sentrux/releases/latest/download/sentrux-windows-x86_64.exe -OutFile sentrux.exe

# 2. Move it to a folder that is in your PATH
Move-Item .\sentrux.exe "$env:USERPROFILE\bin\sentrux.exe"
```

Verify:

```bash
sentrux --version
```

---

## Quick Start (Windows)

Ejecutar **siempre desde PowerShell o CMD** (NO desde WSL/bash).

### 1. Abrir PowerShell y navegar al proyecto

```powershell
cd C:\Users\<user>\Desktop\ArggonStores
```

### 2. Limpiar builds previos (solo primera vez o si antes usaste WSL)

```powershell
Remove-Item -Recurse -Force aspire\ArggonStores.AppHost\bin,aspire\ArggonStores.AppHost\obj -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force src\blazor\ArggonStores.Web\bin,src\blazor\ArggonStores.Web\obj -ErrorAction SilentlyContinue
```

### 3. Restaurar paquetes NuGet

```powershell
dotnet restore ArggonStores.slnx
```

### 4. Configurar secretos

```powershell
cd aspire\ArggonStores.AppHost
dotnet user-secrets init
dotnet user-secrets set "JWT_SECRET" "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"

REM (Opcional) Configurar MercadoPago para pagos:
dotnet user-secrets set "MERCADOPAGO_ACCESS_TOKEN" "TEST-..."
dotnet user-secrets set "MERCADOPAGO_PUBLIC_KEY" "TEST-..."
cd ..\..\..
```

### 5. Ejecutar

```powershell
aspire start
```

La URL del **Aspire Dashboard** (ej. `http://localhost:16000`) se muestra en la consola al iniciar. Abrila en el navegador.

En la primera ejecución, la API corre migraciones de EF Core y siembra datos demo:

- **Usuario admin:** `admin`
- **Password:** `admin123`

---

## Lo que se inicia

| Recurso          | Descripción                       | Puerto (aprox.)          |
| ---------------- | --------------------------------- | ------------------------ |
| Aspire Dashboard | UI de orquestación, logs, trazas  | `http://localhost:16000` |
| PostgreSQL 17    | Base de datos (contenedor Docker) | `5432`                   |
| .NET API         | Backend Clean Architecture        | dinámico (vía Aspire)    |
| Blazor WASM      | POS + e-commerce frontend         | dinámico (vía Aspire)    |
| pgAdmin          | Gestor visual de PostgreSQL       | dinámico (vía Aspire)    |

---

## Configurar MercadoPago (Pagos con tarjeta)

Para usar pagos con tarjeta en el POS se necesita un par de credenciales de MercadoPago.

### Obtener credenciales de prueba (sandbox)

1. Ir a [MercadoPago Developers → Panel de prueba](https://www.mercadopago.com.uy/developers/panel/test-users)
2. Crear un **vendedor** (seller) — ahí se genera el `AccessToken` y `PublicKey` de prueba
3. Crear un **comprador** (buyer) — para simular pagos

### Configurar en el proyecto

```powershell
cd aspire\ArggonStores.AppHost
dotnet user-secrets set "MERCADOPAGO_ACCESS_TOKEN" "TEST-2955591400089282-042114-..."
dotnet user-secrets set "MERCADOPAGO_PUBLIC_KEY" "TEST-60667c8c-059f-4df4-bb5e-..."
cd ..\..\..
```

> **Importante:** En desarrollo, usar siempre credenciales con prefijo `TEST-`. No usar las de producción (`APP_USR-`) a menos que estés en producción real.

### Tarjetas de prueba (sandbox)

| Marca             | Número                | CVV    | Vencimiento |
| ----------------- | --------------------- | ------ | ----------- |
| Mastercard        | `5031 7557 3453 0604` | `123`  | `11/30`     |
| Visa              | `4509 9535 6623 3704` | `123`  | `11/30`     |
| American Express  | `3711 803032 57522`   | `1234` | `11/30`     |
| Mastercard Débito | `5287 3383 1025 3304` | `123`  | `11/30`     |
| Visa Débito       | `4002 7686 9439 5619` | `123`  | `11/30`     |

### Cómo probar resultados de pago

En el campo **"Nombre del titular"** de la tarjeta, ingresar el código según el resultado deseado:

| Titular | Resultado                             | Documento (DNI) |
| ------- | ------------------------------------- | --------------- |
| `APRO`  | Pago aprobado                         | `12345678`      |
| `OTHE`  | Rechazado por error general           | `12345678`      |
| `CONT`  | Pendiente de pago                     | —               |
| `CALL`  | Rechazado (requiere autorización)     | —               |
| `FUND`  | Rechazado (importe insuficiente)      | —               |
| `SECU`  | Rechazado (código seguridad inválido) | —               |
| `EXPI`  | Rechazado (vencimiento inválido)      | —               |
| `FORM`  | Rechazado (error de formulario)       | —               |

---

## Rate limiting y proxies de confianza (producción)

La API aplica rate limiting por IP de cliente en los endpoints de storefront y login
(sección `RateLimiting` de `appsettings.json`). La IP del cliente se resuelve con
**Forwarded Headers Middleware** (`X-Forwarded-For` / `X-Forwarded-Proto`): los
headers solo se honran si la conexión llega directamente de un proxy de confianza;
de lo contrario se ignoran y se usa la IP de conexión directa. Esto impide que un
cliente evite el límite enviando un `X-Forwarded-For` falso.

### Requisito de producción: `ForwardedHeaders:KnownProxies`

Si la API se despliega detrás de un reverse proxy o ingress (nginx, Azure Container
Apps, Azure Front Door, ...), **es obligatorio** registrar la IP del proxy en
`ForwardedHeaders:KnownProxies` (IPs individuales o CIDR) o
`ForwardedHeaders:KnownNetworks` (solo CIDR). Sin esta configuración los headers
reenviados se ignoran y **todos los clientes comparten una única partición de rate
limiting** (la IP del proxy), bloqueando tráfico legítimo. La API registra un
warning en el log al iniciar cuando no hay proxies de confianza configurados fuera
de Development.

```json
"ForwardedHeaders": {
  "ForwardLimit": 1,
  "KnownProxies": ["10.0.0.5", "10.0.0.0/8"],
  "KnownNetworks": ["172.16.0.0/12"]
}
```

- `ForwardLimit`: cantidad de saltos de proxy de confianza (1 en el caso típico de
  un único ingress; alinéalo con cuántos proxies agregan `X-Forwarded-For`).
- `KnownProxies` acepta IPs y CIDR; `KnownNetworks` solo CIDR.

En desarrollo (`aspire start`) no hace falta configurar nada: `appsettings.Development.json`
registra loopback (`127.0.0.1`, `::1`) como proxy de confianza, así que el `X-Forwarded-For`
del proxy de Aspire se honra. Ten en cuenta que los limiters son **in-memory por instancia**:
si escalaras a N réplicas, el límite efectivo por cliente sería N× el configurado (mitígalo
en el edge, p. ej. proxy/CDN, o con un limiter distribuido).

---

## Estructura del proyecto

```
ArggonStores-am/
├── ArggonStores.slnx           # Fuente de verdad: lo que compila y se testea
├── aspire/                     # AppHost (orquestador Aspire) + ServiceDefaults
├── src/
│   ├── api/                    # .NET 10 — Clean Architecture
│   │   ├── ArggonStores.Api/            # Controllers, middleware, Program.cs
│   │   ├── ArggonStores.Application/    # Use cases, servicios
│   │   ├── ArggonStores.Domain/         # Entities, enums
│   │   └── ArggonStores.Infrastructure/ # DbContext, migrations, repositorios
│   ├── blazor/
│   │   └── ArggonStores.Web/   # Blazor WASM (POS + e-commerce)
│   │       ├── Components/     # Componentes reutilizables
│   │       ├── Pages/          # Páginas (Checkout, Storefront, etc.)
│   │       ├── Services/       # ApiClient, servicios del frontend
│   │       └── wwwroot/        # Static assets, JS, CSS
│   └── shared/
│       └── ArggonStores.Shared/  # DTOs canónicos compartidos API ↔ Blazor
├── tests/                      # Api.Tests (xUnit + Testcontainers), Web.Tests (bUnit)
└── ArggonManager/              # tracking de trabajo (arggon) + docs (specs, estándares, deploy, runbooks)
```

---

## Comandos útiles

```powershell
# Levantar proyecto completo
aspire start
# Ejecutar tests (desde la raíz; la suite de integración usa Testcontainers → Docker abierto)
dotnet test

# Agregar migration de EF Core (ejecutar desde src\api\ArggonStores.Infrastructure)
dotnet ef migrations add NombreMigration

# Reconstruir Tailwind CSS (desde src\blazor\ArggonStores.Web)
npm run build:css

# Ver secretos configurados (desde aspire\ArggonStores.AppHost; secrets id: aspire-arggonstores)
dotnet user-secrets list

# Limpiar completamente y rebuildear
Remove-Item -Recurse -Force aspire\ArggonStores.AppHost\bin,aspire\ArggonStores.AppHost\obj -ErrorAction SilentlyContinue
```

---

---

## Notas para WSL2

Si querés ejecutar desde WSL (no recomendado para este proyecto):

- Usar `sudo dotnet build` para evitar problemas de permisos
- Esperar errores `MSB3021` si antes compilaste desde Windows — limpiar con PowerShell primero
- Docker funciona, pero la AppHost corre como proceso Linux y no puede ver el named pipe de Docker Desktop para ciertas operaciones

---

# Workflow

El trabajo se gestiona **en el repo** con [ArggonManager](https://github.com/Arggon/ArggonManager):
los work items viven en `ArggonManager/` y GitHub es solo para PRs.

1. elegí trabajo con `arggon next --json` (o `arggon list --status todo --json`)
2. reclamalo: `arggon update <id> --status in_progress --assignee <tu-usuario>` y `arggon branch <id>`
3. los issues de GitHub están importados en el tracker (`task-issue-<N>` / `bug-issue-<N>`);
   marcar un item importado como `done` cierra su issue automáticamente
4. specs del producto: `ArggonManager/docs/specs/` (lenguaje de comportamiento, Given/When/Then, en inglés);
   una nueva capacidad empieza con `arggon spec new <slug>`
5. commits atómicos siguiendo conventional commits, y un PR por work item (hacia `dev`)
6. `arggon validate` en verde antes de cada commit

Guías: [`CONTRIBUTING.md`](CONTRIBUTING.md) · [`ArggonManager/docs/tracking.md`](ArggonManager/docs/tracking.md) ·
[`ArggonManager/docs/engineering.md`](ArggonManager/docs/engineering.md) · [`ArggonManager/docs/convention.md`](ArggonManager/docs/convention.md) ·
[`ARCHITECTURE.md`](ARCHITECTURE.md)
