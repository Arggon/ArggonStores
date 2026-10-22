# Capítulo 1: Primeros pasos para el dueño de la tienda (borrador)

> Basado en el código de `dev` (864d69e6). Lo marcado **TODO** falta confirmar.

En este capítulo vas a dejar tu tienda lista para vender en el mostrador y online.

## 1. Registrá tu tienda
1. Entrá a **Empezar a vender** (`/marketplace/start-selling`) y seguí a **Crear tienda** (`/marketplace/create-store`).
2. Completá:
   - **Nombre de la tienda**
   - **Subdominio**: es la dirección de tu tienda online (ver el paso 7)
   - **Dirección**, **Teléfono** y **Email**
   - **Usuario** y **Contraseña**: con estos datos vas a entrar al panel
3. Al confirmar, la cuenta que creaste queda como **Manager** (encargado) de la tienda y te lleva a la página pública de tu tienda en el marketplace.

TODO: reglas del subdominio (caracteres permitidos, largo) y si hay aprobación manual.

## 2. Entrá al panel
Entrá en `/login` con tu usuario y contraseña. Como Manager tenés acceso a todo el panel (`/inventory`).

> Si usás letra grande (por ejemplo, 200%), el menú lateral pasa a un menú desplegable para dejarle lugar al contenido. Lo abrís con el botón **Menú de navegación**. *(Próximamente).*

## 3. Configurá la tienda
Andá a **Configuración de la tienda** (`/inventory/store-settings`). Vas a encontrar:
- **Exigir aprobador independiente**: si lo activás, nadie puede aprobar ni ajustar su propio cierre de caja.
- **Ventas con envío a domicilio**: si lo desactivás, la tienda online solo ofrece retiro en tienda.
- **Zona horaria**: se usa para los cierres de caja y los horarios. Si no la configurás, se usa la del navegador. Para Argentina elegí la de Buenos Aires.
- **Mercado Pago**: ver el paso 5.

Tocá **Guardar** para aplicar los cambios.

## 4. Cargá tus productos
En **Productos** (`/inventory/products`):
1. Creá tus categorías.
2. Cargá cada producto con nombre, código de barras, precio y stock.
3. Cada cambio de precio queda registrado en el historial.

TODO: campos obligatorios exactos y si se puede importar en masa.

## 5. Vinculá Mercado Pago
1. En **Configuración de la tienda**, sección **Mercado Pago**, tocá el botón para vincular tu cuenta. Vas a ir a Mercado Pago a autorizar y después volvés a ArggonStores.
2. Ya vinculada, activá **Cobrar con tarjeta (Mercado Pago)**. Así se habilita la opción "Tarjeta (Mercado Pago)" en el POS y el pago en la tienda online.

TODO: qué pasa si la vinculación vence (el sistema renueva los tokens automáticamente, falta confirmar qué ve el usuario si falla).

## 6. Hacé tu primera venta en el POS
1. Abrí el **POS** (`/pos`).
2. **Abrí tu turno de caja** indicando el efectivo inicial.
3. Buscá productos por nombre o escaneá el código de barras.
4. Si querés, asociá un cliente a la venta.
5. Cobrá en efectivo o con tarjeta (Mercado Pago).
6. Al final del día, **cerrá el turno**. Después lo revisás en **Conciliación de caja** (`/inventory/cash-reconciliation`) y lo aprobás o ajustás.

TODO: cómo se imprime o envía el ticket.

## 7. Compartí tu tienda online
Tu tienda online está en `https://<dominio-de-produccion>/storefront/{tu-subdominio}`, y tu ficha en el marketplace en `https://<dominio-de-produccion>/marketplace/stores/{tu-subdominio}`.

TODO: reemplazar `<dominio-de-produccion>` por el dominio real.

## ¿Y los cajeros?
El rol **Cajero** existe en el sistema, pero no encontré en el código una pantalla para dar de alta usuarios. TODO: definir cómo se crean.

## Siguiente capítulo
Panel y navegación. TODO
