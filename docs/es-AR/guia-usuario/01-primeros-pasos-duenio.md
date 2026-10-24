# Capítulo 1: Primeros pasos para el dueño de la tienda (borrador)

> Basado en el código de `dev` (d37fc450). Lo marcado **TODO** falta confirmar.

En este capítulo vas a dejar tu tienda lista para vender en el mostrador y online.

## 1. Registrá tu tienda
1. Entrá a **Comenzá a vender** (`/marketplace/start-selling`) y seguí a **Crear tienda** (`/marketplace/create-store`).
2. Completá:
   - **Nombre de la tienda**
   - **Subdominio**: es la dirección de tu tienda online (ver el paso 7). Reglas:
     - letras, números y guiones, sin guion al principio ni al final (las mayúsculas se pasan a minúsculas solas);
     - de 1 a 63 caracteres (no se aceptan subdominios de 2 caracteres);
     - no puede estar usado por otra tienda.
   - **Dirección**, **Teléfono** y **Email**
   - **Usuario** y **Contraseña**: con estos datos vas a entrar al panel
3. Al confirmar, tu tienda queda publicada al instante, sin aprobación. La cuenta que creaste queda como **Manager** (encargado) y te lleva a la página pública de tu tienda en el marketplace.

## 2. Entrá al panel
Entrá en `/login` con tu usuario y contraseña. Como Manager tenés acceso a todo el panel (`/inventory`).

> Si usás letra grande (por ejemplo, 200%), el menú lateral pasa a un menú desplegable para dejarle lugar al contenido. Lo abrís con el botón **Menú de navegación**.

## 3. Configurá la tienda
Andá a **Configuración de la tienda** (`/inventory/store-settings`). Vas a encontrar:
- **Exigir aprobador independiente**: si lo activás, nadie puede aprobar ni ajustar su propio cierre de caja.
- **Ventas con envío a domicilio**: si lo desactivás, la tienda online solo ofrece retiro en tienda.
- **Zona horaria**: se usa para los cierres de caja y los horarios. Si no la configurás, se usa la del navegador. Para Argentina elegí la de Buenos Aires.
- **Mercado Pago**: ver el paso 5.

Tocá **Guardar** para aplicar los cambios.

## 4. Cargá tus productos
En **Productos** (`/inventory/products`):
1. Primero creá tus categorías: cada producto necesita una categoría existente.
2. Cargá cada producto. Datos **obligatorios**:
   - nombre;
   - precio mayor a 0;
   - alícuota de IVA, en formato decimal (0.21 = 21%);
   - categoría.
3. Datos **opcionales**: código de barras, descripción y stock.
4. Cada cambio de precio queda registrado en el historial.

Por ahora no hay carga masiva: los productos se cargan de a uno.

## 5. Vinculá Mercado Pago
> Todo el detalle está en el [capítulo 7: Mercado Pago](07-mercado-pago.md).

1. En **Configuración de la tienda**, sección **Mercado Pago**, tocá el botón para vincular tu cuenta. Vas a ir a Mercado Pago a autorizar y después volvés a ArggonStores. Por seguridad, el enlace de autorización es de un solo uso: se abre dentro de los 60 segundos, después tenés 10 minutos para autorizar en Mercado Pago, y tenés que completarlo en el mismo navegador donde lo iniciaste: si tardás, volvé a empezar desde el botón.
2. Ya vinculada, activá **Cobrar con tarjeta (Mercado Pago)**. Así se habilita la opción "Tarjeta (Mercado Pago)" en el POS y el pago en la tienda online.

**Si hay que volver a autorizar**: la vinculación se renueva sola. Si la renovación falla durante mucho tiempo (más de 180 días desde la última renovación exitosa), en **Configuración > Mercado Pago** vas a ver la etiqueta **Requiere reautorización** y un aviso. Tocá **Reautorizar cuenta Mercado Pago** y repetí la autorización.

## 6. Hacé tu primera venta en el POS
1. Abrí el **POS** (`/pos`).
2. En **Abrir turno de caja**, cargá el **Monto inicial**.
3. Buscá productos por nombre o escaneá el código de barras.
4. Si querés, asociá un cliente a la venta.
5. Cobrá en efectivo o con tarjeta (Mercado Pago).
6. Entregá el comprobante:
   - **Imprimir recibo térmico**: imprime en una impresora térmica USB conectada a la computadora, directo desde el navegador. Si falla, tocá **Reintentar**.
   - **Descargar PDF**: baja el recibo en PDF.
   - Podés reimprimir desde **Historial de ventas** y desde **Pedidos online**.
   - Por ahora no se puede enviar el recibo por email ni por WhatsApp.
7. Al final del día, **cerrá el turno**. Después lo revisás en **Reconciliación de caja** (menú **Reconciliación**, `/inventory/cash-reconciliation`) y lo aprobás o ajustás.

TODO: navegadores compatibles con la impresión USB (WebUSB).

## 7. Compartí tu tienda online
Tu tienda online está en `https://<dominio-de-produccion>/storefront/{tu-subdominio}`, y tu ficha en el marketplace en `https://<dominio-de-produccion>/marketplace/stores/{tu-subdominio}`.

TODO: reemplazar `<dominio-de-produccion>` por el dominio real.

## ¿Y los cajeros?
El rol **Cajero** existe, pero por ahora **no hay forma de crear cajeros** desde la app. Los únicos usuarios del panel son:
- el Manager que registra la tienda;
- un usuario inicial que se configura en la instalación, solo cuando la base de datos está vacía.

Mientras tanto, el Manager puede usar el POS, porque tiene todos los permisos.

TODO: documentar el alta de cajeros cuando exista.

## Siguiente capítulo
Panel y navegación. TODO
