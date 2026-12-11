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

O para compilar localmente desde el código fuente:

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

## Backups recomendados

Respaldá periódicamente los dos volúmenes persistentes:

- `postgres_data`: toda tu base de datos (ventas, caja, inventario, clientes, pedidos).
- `dataprotection_keys`: claves necesarias para descifrar tokens guardados en `StoreSettings`.

## Licencia

Este despliegue se distribuye bajo **GNU AGPL-3.0** ([`LICENSE`](LICENSE)). Si tu organización necesita modificar ArggonStores sin liberar el código fuente, ofrecer despliegues marca blanca o desconectados de la red oficial, consultá [`COMMERCIAL-LICENSE.md`](COMMERCIAL-LICENSE.md).

La generación de PDF usa [QuestPDF](https://www.questpdf.com/), que no es open source: se distribuye bajo su propia [QuestPDF Community License](https://www.questpdf.com/license/) (source-available). Es gratuita para personas, para proyectos open source con licencia aprobada por la OSI y para organizaciones con ingresos brutos anuales menores a USD 1.000.000; si tu organización no califica, necesitá tu propia licencia de QuestPDF antes del uso en producción (obtener la Licencia Comercial de ArggonStores no la reemplaza). El inventario completo de terceros está en [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).

La imagen `web` lleva dentro del contenedor una copia exacta de las notificaciones de terceros del runtime de WebAssembly, en `/usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt`; ese archivo no se sirve por HTTP. Para leerla: `docker compose exec web cat /usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt`. [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) enumera los componentes que cubre.
