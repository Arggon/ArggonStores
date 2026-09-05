# Configurar las credenciales de prueba de MercadoPago

Guía para vincular una tienda con credenciales **de prueba (sandbox)** en un entorno local/de desarrollo. Resume lo aprendido validando el flujo end-to-end (login → caja → tarjeta → venta) con `playwright-cli` y contra la [documentación oficial](https://www.mercadopago.com.ar/developers/es/docs).

## Por qué las cuentas de prueba no sirven para el pago con tarjeta

Las **cuentas de prueba** (`@testuser.com`, creadas en *Tus integraciones → Pruebas → Cuentas de prueba*) tienen las mismas características que una cuenta real, pero **Checkout Bricks no las soporta para pruebas de pago con tarjeta** (doc oficial). Intentar pagar a un test seller produce:

- **`Invalid users involved` (145 / 2034)**: el token OAuth de un test user es `APP_USR-...` con `live_mode=true`, y MP exige que **todos** los usuarios involucrados sean del mismo tipo (todos test o todos reales). La mezcla token-live + payer-test siempre falla.
- **`Unauthorized use of live credentials` (401)**: las credenciales propias del test seller no tienen scope de pagos.

La forma oficial de probar el brick es usar las **credenciales de prueba de la aplicación** (`TEST-...`) con un **email normal** (no `@testuser.com`) y las **tarjetas de prueba**.

## 1. Obtener las credenciales de prueba de la app

1. Ingresá a [Tus integraciones](https://www.mercadopago.com.ar/developers/panel/app) y seleccioná la aplicación (ArggonStores).
2. Menú lateral → **Pruebas → Credenciales de prueba** (si no aparecen, aceptá la declaración de privacidad y activá las credenciales).
3. Copiá el par:
   - **Public Key** (frontend): `TEST-<YOUR-APP-PUBLIC-KEY>`
   - **Access Token** (backend): `TEST-<YOUR-APP-ACCESS-TOKEN>`

> El **Access Token de pruebas comienza con `APP_USR`** cuando la cuenta vinculada es un test seller; el de la **app** es `TEST-...`. Usá el `TEST-...` para este flujo.

## 2. Cargar las credenciales en una tienda

Desde el POS (Manager):

1. Ingresá a **Gestión de Inventario → Configuración de la Tienda**.
2. Habilitá el switch **"Cobrar con tarjeta (MercadoPago)"**.
3. Click en **"Ingresar credenciales manualmente"** y pegá:
   - **Access Token**: el `TEST-...` de la app.
   - **Public Key**: el `TEST-...` de la app.
   - **Modo**: **Sandbox (pruebas)**.
   > No se solicita Webhook Secret: es un secreto a nivel de aplicación (Tus integraciones → Webhooks → Configurar notificaciones), no disponible para el vendedor; la API lo resuelve como fallback global.
4. **Guardar**. El panel muestra `••••cfa0` y `sandbox`.

Alternativa vía API (JWT de Manager):

```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"admin","password":"admin123"}' | python3 -c 'import sys,json;print(json.load(sys.stdin)["accessToken"])')

curl -s -X PUT http://localhost:5000/api/stores/settings \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{
    "mercadoPagoEnabled": true,
    "mercadoPagoAccessToken": "TEST-<YOUR-APP-ACCESS-TOKEN>",
    "mercadoPagoPublicKey": "TEST-<YOUR-APP-PUBLIC-KEY>",
    "mercadoPagoMode": "sandbox"
  }'
```

Verificá que el config expone la Public Key de prueba:

```bash
curl -s http://localhost:5000/api/sales/mercadopago-config -H "Authorization: Bearer $TOKEN"
# {"enabled":true,"publicKey":"TEST-<YOUR-APP-PUBLIC-KEY>"}
```

## 3. Probar el pago con tarjeta de prueba

En el POS:

1. Abrí caja, agregá un producto y **PAGAR AHORA → Tarjeta (MercadoPago)**.
2. En el brick, usá una [tarjeta de prueba MLA](https://www.mercadopago.com.ar/developers/es/docs/your-integrations/test/cards):

   | Resultado | Número | CVV | Venc. | Titular |
   |---|---|---|---|---|
   | Aprobado | `5031 7557 3453 0604` | `123` | `11/30` | `APRO` |
   | Rechazado | `5031 7557 3453 0604` | `123` | `11/30` | `OTHE` |

3. En el campo de email del brick ingresá un **email normal** (p. ej. `buyer@example.com`) — **no** un `@testuser.com`.
4. Confirmá la venta. Se crea en la API con `paymentMethod: card` y `status: Completed`.

## 4. Verificación directa (curl)

```bash
# 1) Card token con la TEST Public Key
CARD=$(curl -s -X POST "https://api.mercadopago.com/v1/card_tokens?public_key=TEST-<YOUR-APP-PUBLIC-KEY>" \
  -H "Content-Type: application/json" \
  -d '{"card_number":"5031755734530604","security_code":"123","expiration_month":11,"expiration_year":2030,"cardholder":{"name":"APRO","identification":{"type":"DNI","number":"12345678"}}}')

# 2) Pago con el TEST Access Token de la app
curl -s -X POST "https://api.mercadopago.com/v1/payments" \
  -H "Authorization: Bearer TEST-<YOUR-APP-ACCESS-TOKEN>" \
  -H "Content-Type: application/json" \
  -H "X-Idempotency-Key: $(cat /proc/sys/kernel/random/uuid)" \
  -d '{"transaction_amount":4.63,"token":"'"$CARD"'","description":"test","installments":1,"payment_method_id":"master","payer":{"email":"buyer@example.com"}}'
# → status: approved
```

## Notas

- **No usar `test_token=true`**: el parámetro `test_token` en el exchange OAuth devuelve las credenciales de la **app** (owner real) y mezcla collector real con payer de prueba → 145. La app ya fija `UseTestToken=false`.
- El **Webhook Secret** es global de la app (Tus integraciones → Webhooks → Configurar notificaciones → Guardar configuración). En local se inyecta vía AppHost (`mercadopago-webhook-secret` → `PosSettings__MercadoPago__WebhookSecret`).
- Para **producción**, la tienda debe vincular una cuenta real vía **OAuth** (no ingreso manual); el flujo de pago es idéntico.