# ArggonStores

Grocery POS + e-commerce monorepo: .NET 10 API (Clean Architecture + Aspire), Blazor WASM POS + e-commerce.

## Prerequisites

| Herramienta | Versión | Instalación |
|---|---|---|
| **.NET SDK** | 10.0+ | [dotnet.microsoft.com](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) |
| **Docker Desktop** | Última | [docker.com](https://www.docker.com/products/docker-desktop/) — habilitar integración WSL2 |
| **Aspire CLI** | 13.4.6 | `dotnet tool install -g aspire.cli --version 13.4.6` |
| **Node.js** (opcional) | 22+ | Solo si modificás Tailwind CSS |

> **Importante:** Docker Desktop debe estar **abierto y funcionando** antes de ejecutar cualquier comando Aspire. Si ves contenedores como `unhealthy`, probablemente Docker no está corriendo.

---

## Quick Start (Windows)

Ejecutar **siempre desde PowerShell o CMD** (NO desde WSL/bash).

### 1. Abrir PowerShell y navegar al proyecto

```powershell
cd C:\Users\<user>\Desktop\ArggonStores
```

### 2. Limpiar builds previos (solo primera vez o si antes usaste WSL)

```powershell
Remove-Item -Recurse -Force src\api\AppHost\bin,src\api\AppHost\obj -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force src\blazor\ArggonStores.Web\bin,src\blazor\ArggonStores.Web\obj -ErrorAction SilentlyContinue
```

### 3. Restaurar paquetes NuGet

```powershell
dotnet restore src\api\ArggonStores.sln
```

### 4. Configurar secretos

```powershell
cd src\api\AppHost
dotnet user-secrets init
dotnet user-secrets set "JWT_SECRET" "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"

REM (Opcional) Configurar MercadoPago para pagos:
dotnet user-secrets set "MERCADOPAGO_ACCESS_TOKEN" "TEST-..."
dotnet user-secrets set "MERCADOPAGO_PUBLIC_KEY" "TEST-..."
cd ..\..\..
```

### 5. Ejecutar

```powershell
aspire run
```

La URL del **Aspire Dashboard** (ej. `http://localhost:16000`) se muestra en la consola al iniciar. Abrila en el navegador.

En la primera ejecución, la API corre migraciones de EF Core y siembra datos demo:
- **Usuario admin:** `admin`
- **Password:** `admin123`

---

## Lo que se inicia

| Recurso | Descripción | Puerto (aprox.) |
|---|---|---|
| Aspire Dashboard | UI de orquestación, logs, trazas | `http://localhost:16000` |
| PostgreSQL 17 | Base de datos (contenedor Docker) | `5432` |
| .NET API | Backend Clean Architecture | dinámico (vía Aspire) |
| Blazor WASM | POS + e-commerce frontend | dinámico (vía Aspire) |
| pgAdmin | Gestor visual de PostgreSQL | dinámico (vía Aspire) |

---

## Configurar MercadoPago (Pagos con tarjeta)

Para usar pagos con tarjeta en el POS se necesita un par de credenciales de MercadoPago.

### Obtener credenciales de prueba (sandbox)

1. Ir a [MercadoPago Developers → Panel de prueba](https://www.mercadopago.com.uy/developers/panel/test-users)
2. Crear un **vendedor** (seller) — ahí se genera el `AccessToken` y `PublicKey` de prueba
3. Crear un **comprador** (buyer) — para simular pagos

### Configurar en el proyecto

```powershell
cd src\api\AppHost
dotnet user-secrets set "MERCADOPAGO_ACCESS_TOKEN" "TEST-2955591400089282-042114-..."
dotnet user-secrets set "MERCADOPAGO_PUBLIC_KEY" "TEST-60667c8c-059f-4df4-bb5e-..."
cd ..\..\..
```

> **Importante:** En desarrollo, usar siempre credenciales con prefijo `TEST-`. No usar las de producción (`APP_USR-`) a menos que estés en producción real.

### Tarjetas de prueba (sandbox)

| Marca | Número | CVV | Vencimiento |
|---|---|---|---|
| Mastercard | `5031 7557 3453 0604` | `123` | `11/30` |
| Visa | `4509 9535 6623 3704` | `123` | `11/30` |
| American Express | `3711 803032 57522` | `1234` | `11/30` |
| Mastercard Débito | `5287 3383 1025 3304` | `123` | `11/30` |
| Visa Débito | `4002 7686 9439 5619` | `123` | `11/30` |

### Cómo probar resultados de pago

En el campo **"Nombre del titular"** de la tarjeta, ingresar el código según el resultado deseado:

| Titular | Resultado | Documento (DNI) |
|---|---|---|
| `APRO` | Pago aprobado | `12345678` |
| `OTHE` | Rechazado por error general | `12345678` |
| `CONT` | Pendiente de pago | — |
| `CALL` | Rechazado (requiere autorización) | — |
| `FUND` | Rechazado (importe insuficiente) | — |
| `SECU` | Rechazado (código seguridad inválido) | — |
| `EXPI` | Rechazado (vencimiento inválido) | — |
| `FORM` | Rechazado (error de formulario) | — |

---

## Estructura del proyecto

```
src/
├── api/                        # .NET 10 solution (Clean Architecture)
│   ├── AppHost/                # Aspire orchestrator
│   ├── ArggonStores.Api/       # Controllers, middleware, Program.cs
│   ├── ArggonStores.Application/  # Use cases, DTOs, servicios
│   ├── ArggonStores.Domain/    # Entities, enums, configuration POCOs
│   ├── ArggonStores.Infrastructure/ # DbContext, migrations, repositorios
│   └── ArggonStores.Tests/     # Tests unitarios (xUnit)
└── blazor/
    └── ArggonStores.Web/       # Blazor WASM (POS + e-commerce)
        ├── Components/         # Componentes reutilizables
        ├── Pages/              # Páginas (Checkout, Storefront, etc.)
        ├── Services/           # ApiClient, servicios del frontend
        └── wwwroot/            # Static assets, JS, CSS
```

---

## Comandos útiles

```powershell
# Ejecutar tests
dotnet test src\api

# Agregar migration de EF Core (ejecutar desde src\api\ArggonStores.Infrastructure)
dotnet ef migrations add NombreMigration

# Reconstruir Tailwind CSS (desde src\blazor\ArggonStores.Web)
npm run build:css

# Ver secretos configurados (desde src\api\AppHost)
dotnet user-secrets list

# Limpiar completamente y rebuildear
Remove-Item -Recurse -Force src\api\AppHost\bin,src\api\AppHost\obj -ErrorAction SilentlyContinue
```

---

## Solución de problemas

### Error: `No se pudo analizar la versión del paquete Aspire.Hosting`

**Causa:** La versión de `Aspire.Hosting.AppHost` usa comodín (`13.4.*`) en lugar de una versión exacta.

**Solución:** En `src/api/AppHost/AppHost.csproj`, usar versión fija:
```xml
<PackageReference Include="Aspire.Hosting.AppHost" Version="13.4.6" />
<PackageReference Include="Aspire.Hosting.PostgreSQL" Version="13.4.6" />
```

### Error: `MSB3021: Unable to copy file "obj/Debug/net10.0/AppHost.dll" to "bin/Debug/net10.0/AppHost.dll". Access denied`

**Causa:** Se compiló desde WSL (Linux) y los archivos en `bin/` quedaron con permisos de Windows. El SDK de Linux no puede sobrescribirlos.

**Solución:** Limpiar los builds desde Windows (PowerShell):
```powershell
Remove-Item -Recurse -Force src\api\AppHost\bin,src\api\AppHost\obj -ErrorAction SilentlyContinue
Remove-Item -Recurse -Force src\blazor\ArggonStores.Web\bin,src\blazor\ArggonStores.Web\obj -ErrorAction SilentlyContinue
```
Luego ejecutar `aspire run` desde **PowerShell/CMD**, no desde WSL.

### Error: `Failed to connect to the docker API at npipe:////./pipe/dockerDesktopLinuxEngine`

**Causa:** Docker Desktop no está abierto o no terminó de iniciar.

**Solución:**
1. Abrir Docker Desktop
2. Esperar a que termine de cargar (el icono en la bandeja del sistema deja de animarse)
3. Ejecutar `aspire run` nuevamente

### Error: Recurso Postgres/pgAdmin muestra `Unhealthy` en el dashboard

**Causa:** Docker no está disponible, puerto `5432` ocupado, o el contenedor no pudo crearse.

**Solución:**
1. Verificar que Docker Desktop esté corriendo
2. Verificar que el puerto 5432 no esté ocupado: `netstat -ano | findstr :5432`
3. Si tenés PostgreSQL instalado nativamente, detenerlo: `net stop postgresql-x64-...`

### Error: Recurso de la API muestra `Finished` en el dashboard

**Causa:** La API crasheó al iniciar (generalmente porque la base de datos no está disponible).

**Solución:** Hacer clic en el resource en el dashboard de Aspire para ver los logs del error. Lo más común es:
- La base de datos aún no está lista (esperar y recargar)
- Falta configurar `JWT_SECRET` (ver sección Quick Start paso 4)
- Error de conexión a PostgreSQL (verificar que el contenedor esté healthy)

### Error en pagos: `Error al cargar pago — Error al conectar con el servidor de pagos`

**Causa:** `MERCADOPAGO_ACCESS_TOKEN` no está configurado o es inválido.

**Solución:**
1. Configurar el token vía user-secrets (ver sección MercadoPago arriba)
2. Verificar que las credenciales sean de prueba (prefijo `TEST-`)
3. Asegurarse que la `PublicKey` en `wwwroot/appsettings.Development.json` coincida con el token (ambas TEST o ambas producción)

### Error: `The project could not be built` después de compilar sin errores

**Causa:** El CLI de Aspire no pudo analizar la versión de `Aspire.Hosting` desde el build output.

**Solución:** Verificar que `AppHost.csproj` use una versión exacta (ej. `13.4.6`) y no un comodín (`13.4.*`).

---

## Notas para WSL2

Si querés ejecutar desde WSL (no recomendado para este proyecto):

- Usar `sudo dotnet build` para evitar problemas de permisos
- Esperar errores `MSB3021` si antes compilaste desde Windows — limpiar con PowerShell primero
- Docker funciona, pero la AppHost corre como proceso Linux y no puede ver el named pipe de Docker Desktop para ciertas operaciones

---

OpenSpec

---

codebase-memory-mcp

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


