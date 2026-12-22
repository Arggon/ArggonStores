# ArggonStores

[![CI](https://github.com/Arggon/ArggonStores/actions/workflows/ci.yml/badge.svg)](https://github.com/Arggon/ArggonStores/actions/workflows/ci.yml)
[![License: AGPL v3](https://img.shields.io/badge/License-AGPL_v3-blue.svg)](LICENSE)
[![Commercial License](https://img.shields.io/badge/License-Commercial-green.svg)](COMMERCIAL-LICENSE.md)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/Arggon/ArggonStores/badge)](https://scorecard.dev/viewer/?uri=github.com/Arggon/ArggonStores)

**ArggonStores** es una plataforma Open Source de **Punto de Venta (POS) + Tienda Online (E-Commerce) + Marketplace vecinal** diseñada para almacenes, autoservicios, verdulerías y comercios de cercanía. Construida con **.NET 11** (Clean Architecture + Aspire) y **Blazor WebAssembly**.

- **100% gratis para comercios adheridos** en la nube oficial ([arggonstores.com](https://arggonstores.com)): sin mensualidades ni comisión por venta.
- **Self-Hosting Open Source (AGPL-3.0) federado:** desplegá tu propio POS + Storefront (e-commerce) con Docker Compose y registrá tu comercio automáticamente en el Marketplace oficial de `arggonstores.com` para recibir tráfico y catálogo maestro compartido.
- **Doble Licencia (AGPL-3.0 + Licencia Comercial):** gratis bajo AGPL-3.0; empresas que requieran marca blanca, despliegues cerrados o soporte SLA pueden adquirir una [Licencia Comercial](COMMERCIAL-LICENSE.md).

---

## Modalidades de despliegue

| Capacidad | Nube oficial (`arggonstores.com`) | Self-Hosted (Docker Compose / AGPL-3.0) |
| --- | :---: | :---: |
| POS (caja, código de barras, balanza, turnos, tickets ESC/POS) | ✅ Gratis | ✅ Gratis |
| Backoffice (inventario, precios, clientes, reportes, pedidos) | ✅ Gratis | ✅ Gratis |
| Storefront (e-commerce propio con Mercado Pago) | ✅ Gratis | ✅ Gratis |
| Marketplace vecinal centralizado | ✅ Incluido | 🔗 Federado hacia `arggonstores.com` |
| Infraestructura | Administrada por ArggonStores | Tu propio servidor (`docker compose up`) |

---

## Inicio rápido — Self-Hosting (Docker Compose)

Para levantar tu propio POS + Storefront registrado en `arggonstores.com` en minutos, seguí la guía completa en [`SELF_HOSTING.md`](SELF_HOSTING.md):

```bash
cp .env.example .env
# Editá JWT_SECRET y PUBLIC_STOREFRONT_URL en .env
docker compose up -d
```

- **Storefront / POS:** `http://localhost:8080`
- **API:** `http://localhost:5000`

---

## Desarrollo local (Aspire + .NET 11)

### Prerrequisitos

| Herramienta | Versión | Instalación |
| --- | --- | --- |
| **.NET SDK** | 11.0+ | [dotnet.microsoft.com](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) (pinneado en `global.json`) |
| **Docker** | Última | [docker.com](https://www.docker.com/products/docker-desktop/) |
| **Aspire CLI** | 17.0.0 | `curl -sSL https://aspire.dev/install.sh \| bash -s -- --version 17.0.0 --skip-path -i "$HOME/.aspire/bin"` |
| **Node.js** | 26 (pinneado en `src/blazor/ArggonStores.Web/.nvmrc`) | Para compilar Tailwind CSS v4 (`src/blazor/ArggonStores.Web`) |

También podés abrir el proyecto en 1 clic con **GitHub Codespaces** usando `.devcontainer/devcontainer.json`.

### Clonar, configurar y ejecutar

```bash
git clone https://github.com/Arggon/ArggonStores.git
cd ArggonStores
dotnet tool restore
dotnet restore ArggonStores.slnx

# Parámetros requeridos por aspire/ArggonStores.AppHost (ver AppHost/Program.cs)
dotnet user-secrets --project aspire/ArggonStores.AppHost set "Parameters:jwt-secret" "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"
dotnet user-secrets --project aspire/ArggonStores.AppHost set "Parameters:db-automigrate" "true"
dotnet user-secrets --project aspire/ArggonStores.AppHost set "Parameters:db-seeddata" "true"
dotnet user-secrets --project aspire/ArggonStores.AppHost set "Parameters:seed-default-username" "admin"
dotnet user-secrets --project aspire/ArggonStores.AppHost set "Parameters:seed-default-password" "admin123"
aspire start
```

En la primera ejecución de desarrollo (con `db-automigrate=true` y `db-seeddata=true`), la API aplica migraciones de EF Core y siembra datos de demostración:

- **Usuario demo POS/Manager:** el configurado en `Parameters:seed-default-username` / `Parameters:seed-default-password` (no hay credenciales de Manager hardcodeadas en `DataSeeder.cs`).
- **Cliente demo Storefront:** `cliente@test.com` / `Cliente123`

### Comandos principales

```bash
dotnet build                                         # compila toda la solución (ArggonStores.slnx)
dotnet test --filter "Category!=E2E"                 # pruebas unitarias e integración (requiere Docker)
dotnet test tests/ArggonStores.E2E.Tests             # suite Playwright E2E sobre el stack Aspire
dotnet format --verify-no-changes                    # verificación de estilo (.editorconfig)
npm --prefix src/blazor/ArggonStores.Web run build:css
```

---

## Configurar Mercado Pago (Pagos del comercio)

Cada tienda conecta su propia cuenta de Mercado Pago (vía OAuth o credenciales en Ajustes de Tienda). Los pagos de los compradores se acreditan directamente en la cuenta del comercio sin custodia de fondos por parte de la plataforma.

Para pruebas en sandbox:

1. Creá usuarios de prueba (vendedor y comprador) en [Mercado Pago Developers](https://www.mercadopago.com.ar/developers/panel/app).
2. En desarrollo local, configurá credenciales `TEST-` en la configuración de la API (`src/api/ArggonStores.Api`) o variables de entorno (`MERCADOPAGO_ACCESS_TOKEN` / `MERCADOPAGO_PUBLIC_KEY`), y para OAuth de plataforma los parámetros `Parameters:mercadopago-*` en `aspire/ArggonStores.AppHost`:

```bash
dotnet user-secrets --project src/api/ArggonStores.Api set "PosSettings:MercadoPago:AccessToken" "TEST-..."
dotnet user-secrets --project src/api/ArggonStores.Api set "PosSettings:MercadoPago:PublicKey" "TEST-..."
```

---

## Contribuir, Soporte y Licencias

- **Guía de contribución y CLA:** [`CONTRIBUTING.md`](CONTRIBUTING.md) y [`CLA.md`](CLA.md)
- **Self-Hosting y Federación:** [`SELF_HOSTING.md`](SELF_HOSTING.md)
- **Deploy de la nube oficial (stack de Compose):** [`docs/runbooks/deploy-stack.md`](docs/runbooks/deploy-stack.md)
- **Seguridad:** [`SECURITY.md`](SECURITY.md) (reporte privado vía GitHub Security Advisories)
- **Soporte y Comunidad:** [`SUPPORT.md`](SUPPORT.md) y [GitHub Discussions](https://github.com/Arggon/ArggonStores/discussions)
- **Licencia Open Source:** [GNU AGPL-3.0](LICENSE)
- **Licencia Comercial / Marca Blanca / Distribuidores:** [`COMMERCIAL-LICENSE.md`](COMMERCIAL-LICENSE.md)
- **Política de Marca:** [`TRADEMARKS.md`](TRADEMARKS.md)
- **Copyright:** © 2026 Gonzalo Matias Argañaraz. All rights reserved. — [`NOTICE`](NOTICE)

**Componentes de terceros:** las imágenes publicadas incluyen paquetes y recursos de terceros, listados por licencia en [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). La generación de PDF usa [QuestPDF](https://www.questpdf.com/), que **no es open source**: se distribuye bajo su propia [QuestPDF Community License](https://www.questpdf.com/license/) (source-available), gratuita para personas, proyectos open source con licencia aprobada por la OSI y organizaciones con ingresos brutos anuales menores a USD 1.000.000. Las organizaciones que no califiquen para esa licencia comunitaria necesitan su propia licencia de QuestPDF antes del uso en producción; obtener la Licencia Comercial de ArggonStores no cubre QuestPDF.
