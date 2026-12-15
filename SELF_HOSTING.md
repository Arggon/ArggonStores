# Guía de Self-Hosting Federado (ArggonStores)

Esta guía explica cómo desplegar tu propia instancia Open Source de **ArggonStores** (POS + Backoffice + Storefront/E-Commerce propio) usando Docker Compose, **sin Marketplace local** y **registrada automáticamente en la nube oficial** (`https://arggonstores.com`).

## Cómo funciona la arquitectura federada

En modo `SelfHosted`:

- **Tu servidor ejecuta:** POS, caja, inventario, clientes, reportes y tu **tienda online (Storefront)** en `/storefront/<tu-subdominio>`.
- **Sin Marketplace local:** las rutas de marketplace (`/marketplace/*`, `/api/marketplace/*`) permanecen desactivadas porque tu instancia atiende a tu comercio.
- **Registro y sincronización con `arggonstores.com`:** tu instancia registra tu comercio y sincroniza periódicamente tu catálogo público (nombre, precio, stock disponible y URL de tu storefront) con `https://api.arggonstores.com`. Así:
  - Los compradores que buscan productos en `arggonstores.com` descubren tu comercio y son redirigidos directo a tu tienda online.
  - Si perdés conectividad temporalmente con internet o con la nube oficial, tu POS y tu storefront local siguen operando con total autonomía y reintentan la sincronización al reconectar.

## 1. Prerrequisitos

- Docker Engine 24+ y Docker Compose v2
- Un dominio o subdominio con HTTPS apuntando a tu servidor (p. ej. con Caddy, Nginx Proxy Manager, Traefik o Cloudflare Tunnel) para que el marketplace oficial pueda enlazar a tu storefront público.

## 2. Configuración inicial

```bash
cp .env.example .env
```

Editá `.env` con tus valores:

- `POSTGRES_PASSWORD`: contraseña segura para PostgreSQL.
- `JWT_SECRET`: secreto aleatorio de al menos 32 caracteres (`openssl rand -base64 48`).
- `PUBLIC_WEB_ORIGIN`: origen HTTPS público de tu frontend (ej. `https://tienda.midominio.com`).
- `PUBLIC_API_URL`: URL HTTPS pública de tu API (ej. `https://api.tienda.midominio.com`).
- `PUBLIC_STOREFRONT_URL`: URL pública base de tu tienda online (ej. `https://tienda.midominio.com`; la API construye automáticamente `https://tienda.midominio.com/storefront/<subdominio>`). También podés sobrescribir la URL completa del storefront desde `/inventory/store-settings` (por ej. `https://tienda.midominio.com/storefront/mi-tienda`).
- `FORWARDED_HEADERS_KNOWN_NETWORKS`: redes cuyas cabeceras `X-Forwarded-For` y `X-Forwarded-Proto` la API acepta como confiables. Por defecto `172.16.0.0/12`, las redes de Docker: tu proxy inverso llega al contenedor desde ahí. Si exponés la API directamente a internet sin proxy, configurá `FORWARDED_HEADERS_KNOWN_NETWORKS` vacío y agregá `ForwardedHeaders__AllowMissingKnownProxies=true` al servicio `api`; la API se niega a arrancar sin una de las dos cosas.
- `CLOUD_FEDERATION_ENDPOINT`: mantener `https://api.arggonstores.com`.

El web envía la misma `Content-Security-Policy` que la nube oficial. Toma el origen de la API de `PUBLIC_API_URL`; si tu storefront carga imágenes o llama a otros orígenes, agregalos al servicio `web` en `CSP_EXTRA_ORIGINS` (separados por espacios, cada uno con su esquema).

El anillo de claves de Data Protection, que protege las credenciales de Mercado Pago de tus tiendas, se guarda en el volumen `dataprotection_keys` y aquí se escribe sin cifrar: protegerlo en reposo es opcional en el modo self-hosted. Para activarlo, generá un certificado PKCS#12 (por ejemplo con `openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj /CN=arggonstores-dataprotection -keyout key.pem -out cert.pem` y `openssl pkcs12 -export -inkey key.pem -in cert.pem -passout pass:<contraseña> -out dataprotection.pfx`), montalo de sólo lectura en el servicio `api` y configurale `DataProtection__CertificatePath` y `DataProtection__CertificatePassword`; la pila de producción de la nube oficial hace exactamente eso, y el procedimiento completo está en el runbook de despliegue.

## 3. Levantar los servicios

Para usar las imágenes oficiales publicadas en GitHub Container Registry (`ghcr.io`):

```bash
docker compose up -d
```

O para compilar localmente desde el código fuente (obligatorio si vas a exponer páginas públicas o legales con tus propios datos, ver [sección 7](#7-páginas-legales-datos-del-servicio-alojado-y-recompilación-obligatoria)):

```bash
docker compose up -d --build
```

Las migraciones de base de datos se aplican automáticamente (`Database__AutoMigrate=true`) y las claves de cifrado de credenciales (Mercado Pago y clave de federación) se persisten en el volumen `dataprotection_keys`.

## 4. Verificar el registro en la nube oficial

1. Ingresá al panel Manager en `/inventory/store-settings`.
2. En la sección **Registro en la nube oficial (arggonstores.com)**, verificá la URL pública de tu Storefront y presioná **Registrar / Sincronizar ahora**.
3. A partir de ese momento, `CloudFederationSyncService` mantendrá actualizado tu catálogo público automáticamente cada `CLOUD_FEDERATION_SYNC_INTERVAL_MINUTES` minutos (por defecto, 15 minutos).

## 5. Configurar Mercado Pago

En `/inventory/store-settings` podés vincular la cuenta de Mercado Pago de tu comercio. Los cobros del POS y del Storefront se acreditan directamente en tu cuenta de Mercado Pago.

## 6. Consentimiento para transferir datos al exterior

La Ley 25.326 (art. 12) exige el consentimiento expreso del titular antes de transferir sus datos personales a un país sin nivel adecuado de protección. El servicio oficial aloja todo en Brasil, así que les pide ese consentimiento a los compradores y a los comercios. Tu instancia puede estar en Argentina, y por eso `docker-compose.yml` la arranca con `Privacy__InternationalTransfer__Enabled: "false"` en el servicio `api`: con ese valor los formularios no muestran la casilla y la API no la exige.

Si tu servidor, su base de datos o sus respaldos quedan fuera de Argentina, encendela con un archivo `docker-compose.override.yml` al lado de `docker-compose.yml` y completá quién aloja los datos y en qué país:

```yaml
services:
  api:
    environment:
      Privacy__InternationalTransfer__Enabled: "true"
      Privacy__InternationalTransfer__Provider: "Nombre de la empresa de hosting"
      Privacy__InternationalTransfer__Country: "País del centro de datos"
      Privacy__InternationalTransfer__TextVersion: "2026-12-11"
```

- `Provider` y `Country` se muestran dentro del texto de la casilla, así que tienen que decir la verdad sobre quién trata los datos y dónde.
- `TextVersion` es la versión del texto que se muestra. Cambiala cada vez que cambies `Provider` o `Country`: la API sólo acepta el consentimiento con la versión vigente, y cada consentimiento queda registrado con la versión, el proveedor y el país que la persona vio.
- Encendido, el registro de compradores, el checkout de tu tienda en línea y el alta de comercios exigen una casilla sin marcar y no avanzan sin ella.

Levantá de nuevo la pila (`docker compose up -d`) para que la API tome los valores.

> **Importante:** estas variables sólo controlan la casilla de consentimiento de transferencia internacional. **No** modifican el texto estático de `/privacy`, que sigue describiendo al servicio alojado hasta que edites `Privacy.razor` y recompiles la imagen `web` (ver [sección 7](#7-páginas-legales-datos-del-servicio-alojado-y-recompilación-obligatoria)).

## 7. Páginas legales, datos del servicio alojado y recompilación obligatoria

### Responsabilidad legal

Quien opera una instancia self-hosted es el **responsable del tratamiento** (Ley 25.326) frente a los compradores, usuarios de tienda y comercios registrados en su propio servidor, **no** el operador del servicio alojado oficial (`arggonstores.com`).

La federación con `https://api.arggonstores.com` (`CloudFederationSyncService`) únicamente registra y sincroniza el catálogo público y la URL de tu storefront; las cuentas de compradores, las ventas del POS y los pedidos online permanecen en tu PostgreSQL bajo tu propia política de privacidad, tus términos y tus canales de contacto.

### Recompilación obligatoria antes de salir a producción

Las páginas legales, sus rutas públicas, los enlaces de contacto del pie de página y los textos del Acuerdo con el Comercio y del DPA **no se configuran por variables de entorno en tiempo de ejecución**: están compilados e incrustados como recursos embebidos dentro de las imágenes Docker **`web`** (`src/blazor/ArggonStores.Web/Dockerfile`) y **`api`** (`src/api/ArggonStores.Api/Dockerfile`).

Si exponés rutas públicas o legales al público, **no uses las imágenes precompiladas de `ghcr.io` tal como vienen**. Antes de pasar a producción, **tenés que editar** los archivos listados abajo con tu propia identidad fiscal/legal, dominio, correos de contacto/seguridad, proveedor de alojamiento y condiciones de tratamiento, y **reconstruir ambas imágenes (`web` y `api`) desde el código fuente**:

```bash
docker compose up -d --build
```

O reconstruyendo explícitamente ambos servicios antes de levantar la pila:

```bash
docker compose build web api && docker compose up -d
```

> **Base de datos ya inicializada:** `MerchantAgreementDocumentSeed` inserta los textos de `src/api/ArggonStores.Infrastructure/Legal/Published/*.md` en la tabla `MerchantAgreementDocuments` durante las migraciones de EF Core. Si ya levantaste la pila con `Database__AutoMigrate=true` contra un volumen `postgres_data` existente, editar los archivos Markdown por sí solo no sobrescribe filas ya migradas: editalos **antes** de la primera migración o incrementá las versiones en `MerchantAgreementOptions` junto con una nueva entrada en `published-manifest.json` y una nueva migración antes de recompilar. Además, los tests `PublishedLegalSnapshotDriftTests` y `PublishedDpaPageDriftTests` exigen paridad byte a byte entre `docs/es-AR/legal/`, `docs/en/legal/`, `src/api/ArggonStores.Infrastructure/Legal/Published/` y `published-manifest.json`.

### Inventario completo de archivos, rutas y ajustes con datos del servicio alojado

#### Páginas Razor, layout, componentes y metadatos (`web`)

Compilados en `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj` (imagen `web`):

| Ruta / Ámbito | Archivo | Datos del servicio alojado que contiene |
|---|---|---|
| `/privacy` | `src/blazor/ArggonStores.Web/Pages/Public/Privacy.razor` | Titular del CUIT (`Gonzalo Matias Argañaraz`, monotributista, CUIT `20-37956533-7`, domicilio en `Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba`), alojamiento en `Hostinger International Ltd.` (`Campinas (Brasil)`), respaldos en servidor y en Argentina, `Cloudflare Email Routing` (`hola@arggonstores.com`, `security@arggonstores.com`), `Resend` (`Plus Five Five, Inc.`, `noreply@mail.arggonstores.com`, dominio `mail.arggonstores.com`, región `sa-east-1`), `Microsoft Entra ID`, cookies (`arggonstores.customer.refresh`, `arggonstores.session`, `arggonstores.antiforgery`) y `PrivacyPolicyVersion`. |
| `/terms` | `src/blazor/ArggonStores.Web/Pages/Public/Terms.razor` | Prestador (`Gonzalo Matias Argañaraz`, CUIT `20-37956533-7`, domicilio en La Calera, Córdoba), soporte (`hola@arggonstores.com`, lunes a viernes 9:00–18:00 ART), referencia a `arggonstores.com`, jurisdicción (Provincia de Córdoba) y `MarketplaceTermsVersion`. |
| `/acuerdo` | `src/blazor/ArggonStores.Web/Pages/Public/MerchantAgreement.razor` | Renderiza el recurso embebido `ArggonStores.Web.Legal.es-AR.acuerdo-con-el-comercio.md` (desde `docs/es-AR/legal/acuerdo-con-el-comercio.md`) y consulta las versiones publicadas a la API. |
| `/dpa` | `src/blazor/ArggonStores.Web/Pages/Public/Dpa.razor` | Renderiza el recurso embebido `ArggonStores.Web.Legal.es-AR.anexo-encargado-tratamiento.md` (desde `docs/es-AR/legal/anexo-encargado-tratamiento.md`) y consulta las versiones publicadas a la API. |
| `/contact` | `src/blazor/ArggonStores.Web/Pages/Public/Contact.razor` | Correos `hola@arggonstores.com` y `security@arggonstores.com`, más horario de atención del servicio alojado (`lunes a viernes de 9:00 a 18:00 (hora de Argentina)`). |
| `/arrepentimiento` | `src/blazor/ArggonStores.Web/Pages/Public/WithdrawalRequestPage.razor` | Enlace `mailto:hola@arggonstores.com` cuando la capacidad `WithdrawalRequests` está desactivada. |
| `/help` | `src/blazor/ArggonStores.Web/Pages/Public/HelpCenter.razor` | Redacción orientada al marketplace de ArggonStores y enlaces a `/contact`. |
| `/inventory/acuerdo-aceptado` | `src/blazor/ArggonStores.Web/Pages/AcceptedMerchantAgreement.razor` | Muestra el texto del Acuerdo aceptado devuelto por la API desde `MerchantAgreementDocuments`. |
| Layout público (incluye storefront) | `src/blazor/ArggonStores.Web/Layouts/PublicLayout.razor` | Pie de página con `mailto:hola@arggonstores.com`, horario `Lun a Vie, 9:00-18:00 (ART)` y enlaces a `/privacy`, `/terms`, `/acuerdo`, `/dpa`, `/contact`, `/help`, `/arrepentimiento` y GitHub. |
| Componente de planes | `src/blazor/ArggonStores.Web/Components/Billing/PlanBandCard.razor` | Enlace `mailto:hola@arggonstores.com?subject=Banda%20B4%20ArggonStores` (visible solo si se habilitan planes pagos). |
| Metadatos estáticos y SEO | `src/blazor/ArggonStores.Web/wwwroot/index.html`, `src/blazor/ArggonStores.Web/wwwroot/sitemap.xml`, `src/blazor/ArggonStores.Web/wwwroot/robots.txt`, `src/blazor/ArggonStores.Web/wwwroot/js/canonical-host.js` | URLs `https://arggonstores.com/...` en etiquetas `canonical`/Open Graph, sitemap (`/privacy`, `/terms`, `/dpa`, `/contact`, `/help`) y `PUBLIC_ORIGIN` en `canonical-host.js` (desactivado por defecto porque `<meta name="arggon-canonical-redirect" content="" />` en `index.html` está vacío). |

#### Documentos legales en Markdown y snapshots embebidos (`docs/` y `api`)

| Ubicación | Archivos | Dónde se embeben / usan |
|---|---|---|
| Documentos `es-AR` (embebidos en `web`) | `docs/es-AR/legal/acuerdo-con-el-comercio.md`, `docs/es-AR/legal/anexo-encargado-tratamiento.md` | Incrustados en `src/blazor/ArggonStores.Web/ArggonStores.Web.csproj` para `/acuerdo` y `/dpa`. Contienen titular del CUIT, domicilio, `hola@arggonstores.com`, `security@arggonstores.com`, `arggonstores.com` y subencargados (`Mercado Pago`, `Hostinger`, `Cloudflare`, `Resend` con `noreply@mail.arggonstores.com`). |
| Documentación legal auxiliar `es-AR` | `docs/es-AR/legal/aviso-consentimiento-y-derechos.md`, `docs/es-AR/legal/inventario-bases-datos-personales.md`, `docs/es-AR/legal/README.md` | Documentación de referencia del proyecto (no embebida en binarios); también registra la identidad del servicio alojado. |
| Traducciones `en` | `docs/en/legal/merchant-agreement.md`, `docs/en/legal/data-processing-annex.md`, `docs/en/legal/consent-and-rights-notice.md`, `docs/en/legal/personal-data-inventory.md`, `docs/en/legal/README.md` | Equivalentes en inglés; `MerchantAgreementAcceptanceService` devuelve `docs/en/legal/merchant-agreement.md` / `data-processing-annex.md` o sus pares `es-AR` en `TermsDocumentPath` y `DpaDocumentPath`. |
| Snapshots publicados de la API (`api`) | `src/api/ArggonStores.Infrastructure/Legal/Published/*.md` (vigentes: `es-AR_terms_2026-12-11.md`, `en_terms_2026-12-11.md`, `es-AR_dpa_2026-12-15.md`, `en_dpa_2026-12-15.md`, más borradores y versiones previas) y `src/api/ArggonStores.Infrastructure/Legal/published-manifest.json` | Embebidos vía `src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj`. `PublishedManifest` y `MerchantAgreementDocumentSeed` validan los SHA-256 y los siembran en `MerchantAgreementDocuments`; `MerchantAgreementOptions` (`src/api/ArggonStores.Domain/Configuration/MerchantAgreementOptions.cs`) y `MerchantAgreementAcceptanceService` (`src/api/ArggonStores.Application/Legal/MerchantAgreementAcceptanceService.cs`) controlan la versión activa servida por la API. |
| Plantillas transaccionales (`api`) | `docs/legal/constancia-art10ter.es-AR.md`, `docs/legal/acuse-pedido.es-AR.md` | Embebidas en `src/api/ArggonStores.Application/ArggonStores.Application.csproj` para `LegalConstanciaTemplateRenderer` y `AcuseEmailTemplates` (`constancia-art10ter.es-AR.md` firma al pie como `Arggon Stores`). |
| Paridad de snapshots (tests) | `tests/ArggonStores.Api.Tests/Legal/PublishedLegalSnapshotDriftTests.cs`, `tests/ArggonStores.Web.Tests/Legal/PublishedDpaPageDriftTests.cs` | Verifican que `docs/es-AR/legal/`, `docs/en/legal/`, `src/api/ArggonStores.Infrastructure/Legal/Published/`, `published-manifest.json` y `Dpa.razor` coincidan sin deriva. |

#### Configuración de transferencia internacional, correo y Compose

- **`InternationalTransferOptions` y `Privacy__InternationalTransfer__*`:**
  - `src/api/ArggonStores.Application/Privacy/InternationalTransferOptions.cs` (`SectionName = "Privacy:InternationalTransfer"`), `src/api/ArggonStores.Application/Privacy/InternationalTransferConsentText.cs`, `src/api/ArggonStores.Api/Options/InternationalTransferOptionsRegistration.cs` y `src/api/ArggonStores.Application/Privacy/InternationalTransferConsentService.cs`.
  - Tanto en código (`DefaultProvider = "Hostinger International Ltd."`, `DefaultCountry = "Brasil"`, `DefaultTextVersion = "2026-12-11"`, `Enabled = true`) como en `src/api/ArggonStores.Api/appsettings.json` (y `src/api/ArggonStores.Api/appsettings.Development.json`), los valores por defecto corresponden al servicio alojado.
  - `docker-compose.yml` fija `Privacy__InternationalTransfer__Enabled: "false"` en el servicio `api`.
  - `FeaturesConfigController` (`src/api/ArggonStores.Api/Controllers/FeaturesConfigController.cs`, `GET /api/config/features`) envía esos datos a `src/blazor/ArggonStores.Web/Components/UI/DataTransferConsentCheckbox.razor` (usado en `src/blazor/ArggonStores.Web/Pages/Account/AccountRegister.razor`, `src/blazor/ArggonStores.Web/Components/Storefront/StorefrontCheckout.razor` y `src/blazor/ArggonStores.Web/Pages/Marketplace/CreateStore.razor`), cuya leyenda enlaza a `/privacy`.
- **Correo saliente (`Email__*`):**
  - `src/api/ArggonStores.Infrastructure/Emailing/EmailOptions.cs` y `src/api/ArggonStores.Api/appsettings.json` inician con `Email__Provider=Off`, `Email__FromAddress` vacío y `Email__FromDisplayName="ArggonStores"`. Si habilitás SMTP (`Email__Provider=Smtp`), configurá tu propio remitente y nombre visible; nunca uses `@mail.arggonstores.com`.
- **Archivos de Compose de producción oficial vs. self-hosted:**
  - Para self-hosting se usan `docker-compose.yml` y `.env.example` en la raíz (`CLOUD_FEDERATION_ENDPOINT=https://api.arggonstores.com` alimenta `CloudFederationOptions` en `src/api/ArggonStores.Application/Federation/CloudFederationOptions.cs`).
  - `compose/production/app.env.example` y `compose/production/docker-compose.yml` corresponden al despliegue oficial (`arggonstores.com`, `Privacy__InternationalTransfer__Enabled=true`).

### Cómo interactúan `Privacy__InternationalTransfer__Enabled` e `InternationalTransferOptions` con `/privacy`

1. **`Privacy__InternationalTransfer__Enabled: "false"` (valor base de `docker-compose.yml`):** la API desactiva la exigencia del consentimiento de transferencia internacional y `DataTransferConsentCheckbox.razor` oculta la casilla en registro, checkout y alta de tienda. **Sin embargo, `/privacy` sigue mostrando la prosa estática de `Privacy.razor`** (incluidas las menciones a Hostinger en Brasil, `Gonzalo Matias Argañaraz`, Resend y Cloudflare) hasta que edites `src/blazor/ArggonStores.Web/Pages/Public/Privacy.razor` y recompiles la imagen `web`.
2. **`Privacy__InternationalTransfer__Enabled: "true"`:** además de configurar `Privacy__InternationalTransfer__Provider`, `Privacy__InternationalTransfer__Country` y `Privacy__InternationalTransfer__TextVersion` (si no los sobrescribís, `InternationalTransferOptions` toma `"Hostinger International Ltd."`, `"Brasil"` y `"2026-12-11"` desde `appsettings.json` / `InternationalTransferConsentText`), **tenés que editar `Privacy.razor`** —porque la casilla de `DataTransferConsentCheckbox.razor` enlaza directo a `/privacy`— y **reconstruir `web` y `api`** para que la política publicada refleje el mismo proveedor, país y responsable que la casilla.

## Backups recomendados

Respaldá periódicamente los dos volúmenes persistentes:

- `postgres_data`: toda tu base de datos (ventas, caja, inventario, clientes, pedidos).
- `dataprotection_keys`: claves necesarias para descifrar tokens guardados en `StoreSettings`.

## Licencia

Este despliegue se distribuye bajo **GNU AGPL-3.0** ([`LICENSE`](LICENSE)). Si tu organización necesita modificar ArggonStores sin liberar el código fuente, ofrecer despliegues marca blanca o desconectados de la red oficial, consultá [`COMMERCIAL-LICENSE.md`](COMMERCIAL-LICENSE.md).

La generación de PDF usa [QuestPDF](https://www.questpdf.com/), que no es open source: se distribuye bajo su propia [QuestPDF Community License](https://www.questpdf.com/license/) (source-available). Es gratuita para personas, para proyectos open source con licencia aprobada por la OSI y para organizaciones con ingresos brutos anuales menores a USD 1.000.000; si tu organización no califica, necesitá tu propia licencia de QuestPDF antes del uso en producción (obtener la Licencia Comercial de ArggonStores no la reemplaza). El inventario completo de terceros está en [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

La imagen `web` lleva dentro del contenedor una copia exacta de las notificaciones de terceros del runtime de WebAssembly, en `/usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt`; ese archivo no se sirve por HTTP. Para leerla: `docker compose exec web cat /usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt`. [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) enumera los componentes que cubre.
