# Anexo A — Encargado de tratamiento (Ley 25.326 art. 25)

> Versión `2026-12-15`. Vigente desde el 15/12/2026 (America/Buenos_Aires).
>
> Anexo del Acuerdo con el Comercio. Normas: Ley 25.326 art. 25; Decreto 1558/2001 art. 25; Res. AAIP 47/2018 (medidas de seguridad recomendadas).

## A.1 Identificación del encargado

- **Encargado:** ArggonStores (titular del CUIT de la plataforma).
  - Titular del CUIT: persona humana, responsable monotributista. Nombre y apellido: **Gonzalo Matias Argañaraz**.
  - CUIT: **20-37956533-7**.
  - Domicilio: **Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba**.
  - Firma: el titular del CUIT, en nombre propio.
- **Responsable (respecto de los datos del presente Anexo):** El Comercio.

---

## A.2 Objeto del encargo

ArggonStores trata datos personales de clientes finales **por cuenta y según las instrucciones de El Comercio**, para prestar el punto de venta, la lista de clientes, la tienda en línea, los pedidos online y (cuando exista) la emisión de comprobantes en nombre del Comercio.

ArggonStores **no** usa esos datos para fines propios ajenos al servicio (por ejemplo, marketing propio hacia clientes del Comercio), salvo obligación legal o instrucción documentada del Comercio.

---

## A.3 Categorías de datos y titulares

| Categoría | Datos (en lenguaje llano) | Titulares | Origen |
|---|---|---|---|
| Cliente de tienda (punto de venta / Clientes) | Nombre completo; documento (opcional); correo (opcional); teléfono (opcional); notas (opcional) | Personas humanas o jurídicas clientes del Comercio | Alta por el Comercio o asociación en una venta |
| Pedido de la tienda en línea | Nombre, correo y teléfono del comprador; domicilio de envío; notas | Compradores de la tienda en línea del Comercio | Checkout (con cuenta o como invitado) |
| Venta en el punto de venta | Identificación del cliente asociado (si la hay) y nombre en el ticket | Clientes asociados a la venta | Punto de venta |
| Metadatos de pago | Proveedor de pagos (Mercado Pago), montos, identificadores de la operación y estado; **sin número de tarjeta ni código de seguridad** | Relacionados al pedido o a la venta | Avisos y API de Mercado Pago |

**Fuera de este Anexo (ArggonStores es responsable, no encargado):** cuentas de comprador del marketplace y cuentas del personal de la tienda (gestión y caja).

El detalle campo a campo para el deber de información del art. 6 de la Ley 25.326 está en la Política de Privacidad.

---

## A.4 Instrucciones del Comercio

4.1. El Comercio instruye a ArggonStores a tratar los datos únicamente para: (a) registrar y gestionar clientes y ventas; (b) procesar pedidos y su preparación o entrega; (c) facilitar el cobro vía Mercado Pago en la cuenta del Comercio; (d) emitir o transmitir comprobantes cuando la integración con el organismo fiscal esté activa y exista delegación vigente; (e) permitir la exportación y el ejercicio asistido de derechos de acceso, rectificación y eliminación; (f) cumplir obligaciones legales aplicables a la Plataforma como encargado.

4.2. Conforme al art. 25.1 de la Ley 25.326, ArggonStores no cederá ni aplicará los datos a un fin distinto del contrato, **ni aun para su conservación**, salvo: (i) los **subencargados** que El Comercio **autoriza expresamente** en el §A.6 (y los que se incorporen con el aviso del mismo apartado); (ii) órdenes de autoridad competente; o (iii) instrucción escrita de El Comercio. La autorización del §A.6 no releva a ArggonStores de exigir a cada subencargado obligaciones de confidencialidad y seguridad compatibles con este Anexo y con el art. 9.

4.3. El Comercio garantiza que tiene base legítima (Ley 25.326) para recabar y encargar el tratamiento de los datos que carga o genera en la Plataforma, y que informó a los titulares cuando corresponda.

4.4. **Autorización del alojamiento (art. 12).** El Comercio autoriza expresamente que los datos del encargo se alojen en el servidor indicado en el §A.6, fuera de la República Argentina. El Comercio responde frente a los titulares por su propia base legítima para esa transferencia y por informarles ese destino (Ley 25.326 arts. 6 y 12; Decreto 1558/2001, Anexo I, art. 12).

---

## A.5 Seguridad y confidencialidad (arts. 9 y 10)

5.1. ArggonStores aplicará medidas técnicas y organizativas de seguridad. Las obligaciones de seguridad del **art. 9** de la Ley 25.326 incumben también al encargado (Decreto 1558/2001 art. 25 lit. b)). La Res. AAIP 47/2018 aporta un catálogo **recomendado** (referencial); no sustituye el deber legal. El estado al 11/12/2026 es el de la tabla siguiente:

| Medida | Estado (11/12/2026) |
|---|---|
| Aislamiento de datos por tienda | Cada consulta se limita a la tienda del Comercio |
| Sin datos de tarjeta en infraestructura propia | Los pagos corren por Mercado Pago (redirección o tokenización); ArggonStores guarda identificadores de operación y montos, no el número de tarjeta ni el código de seguridad |
| Cookies de sesión con flags HttpOnly y Secure | Aplicadas a las sesiones de comprador y de personal (detalle en `/privacy`) |
| Secretos y certificados de la plataforma | Los secretos están en archivos de entorno del servidor de producción, legibles por el usuario de despliegue y por los contenedores que los usan; los certificados TLS los emite Let's Encrypt y los guarda el borde en un volumen del servidor. No se usa un servicio de secretos externo |
| Claves de protección de datos en reposo | Las claves nuevas se cifran en reposo con un certificado generado en el servidor de producción, guardado con su contraseña en un archivo aparte. La clave creada antes del 11/12/2026 sigue sin cifrar hasta su vencimiento, previsto el 4/3/2027, y hasta que dejen de existir datos protegidos con ella |
| Registros de auditoría | Parciales (avisos de pago, vinculación de cuenta de cobro, aceptaciones de este Acuerdo y consentimientos de transferencia) |
| Separación de entornos | Desarrollo, integración continua y producción separados por los procesos de despliegue |

5.2. **Confidencialidad (Ley 25.326 art. 10; Dec. 1558/2001 art. 25).** ArggonStores y su personal o subencargados con acceso a los datos del encargo guardarán secreto sobre ellos y no los divulgarán ni usarán fuera de las instrucciones de El Comercio y de este Anexo, aun después de finalizado el vínculo, en la medida exigida por el art. 10. El deber cede ante orden de autoridad competente o obligación legal, con aviso a El Comercio cuando la ley lo permita.

5.3. **Incidentes:** ArggonStores notificará al Comercio **sin demora indebida**. Meta operativa: **setenta y dos (72) horas** desde el conocimiento del incidente (plazo operativo propio; no es un plazo legal argentino fijo). La notificación describirá, en lo posible: hechos, datos afectados y medidas tomadas. El Comercio sigue siendo responsable frente a los titulares y, en su caso, frente al organismo fiscal por comprobantes indebidos.

---

## A.6 Subencargados

El Comercio autoriza los siguientes subencargados actuales:

| Subencargado | Función | Ubicación / nota |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Procesamiento de pagos de compradores hacia la cuenta del Comercio; vinculación por tienda; avisos de pago | Argentina / infraestructura de Mercado Pago. ArggonStores no almacena número de tarjeta ni código de seguridad. |
| **Hostinger** (Hostinger International Ltd., Chipre) | Alojamiento del borde, la web, la API y la base de datos PostgreSQL 16, todos en contenedores. Sitios públicos: **https://arggonstores.com** (tienda / POS) y **https://api.arggonstores.com** (API pública). Un servidor Linux alquilado a Hostinger, en su centro de datos de **Campinas (Brasil)** | Brasil no figura en la lista argentina de países con nivel adecuado. Transferencia internacional (art. 12): la del §A.7. |
| **Cloudflare** (Email Routing) | Recepción y reenvío del correo enviado a las direcciones públicas de contacto de ArggonStores | Estados Unidos / infraestructura de Cloudflare. No forma parte del encargo: sólo trata el correo que El Comercio o sus clientes decidan enviar a esas direcciones. |
| **Resend** (Plus Five Five, Inc., Estados Unidos) | Envío de correo transaccional saliente desde `noreply@mail.arggonstores.com` (dominio `mail.arggonstores.com`) | Infraestructura de Resend en región **sa-east-1 (San Pablo, Brasil)**; proveedor radicado en Estados Unidos. Brasil y Estados Unidos no figuran en la lista argentina de países con nivel adecuado. Transferencia internacional (art. 12): la del §A.7. |

Si en el futuro ArggonStores incorpora otro subencargado materialmente nuevo, lo agregará a esta lista con el aviso previo de este apartado.

ArggonStores avisará al Comercio **por aviso destacado en la aplicación** y, cuando el envío de correo esté habilitado, **por correo electrónico** a la dirección registrada, con una antelación de **al menos quince (15) días corridos**, antes de incorporar un subencargado materialmente nuevo, con derecho a oponerse por motivos fundados en protección de datos. Si El Comercio se opone de forma fundada y no hay alternativa razonable, podrá dejar de usar la Plataforma sin costo.

---

## A.7 Transferencias internacionales

7.1. El alojamiento en un servidor de Hostinger en Campinas (Brasil) implica transferencia internacional de los datos del encargo. La entidad contratada, Hostinger International Ltd., tiene su domicilio en Chipre; el tratamiento se hace en ese centro de datos.

7.2. Base de la transferencia (Ley 25.326 art. 12; Decreto 1558/2001, Anexo I, art. 12):

   (a) respecto de los datos personales de los usuarios de la Plataforma (cuentas de comprador y de comercio), el **consentimiento expreso del titular**. ArggonStores lo solicita por separado, mediante una casilla específica, al crear una cuenta de comprador, al hacer un pedido y al dar de alta un comercio, y lo registra con fecha, versión del texto y proveedor (§A.8.6);

   (b) respecto de los datos tratados por cuenta de El Comercio, la **autorización expresa de El Comercio** de este Anexo (§A.4.4), quien responde frente a los titulares por su propia base legítima.

7.3. Contratos con los importadores: el acuerdo de tratamiento de datos de Hostinger aplicable al alojamiento incorpora las cláusulas contractuales tipo de la Unión Europea (Decisión 2021/914). Los términos de tratamiento de datos de Cloudflare se aplican al servicio de Email Routing, y los términos de tratamiento de datos de Resend (Plus Five Five, Inc.) se aplican al correo transaccional saliente.

7.4. Destinos:

| País destino | Proveedor / servicio | Datos |
|---|---|---|
| **Brasil** | Hostinger — borde, web, aplicación, base de datos PostgreSQL, respaldos y registros | Todos los datos del encargo |
| **Estados Unidos** | Cloudflare Email Routing (direcciones públicas de contacto) | Sólo el correo que se envíe a esas direcciones |
| **Brasil** / **Estados Unidos** | Resend (Plus Five Five, Inc., Estados Unidos; región de envío `sa-east-1`, San Pablo, Brasil) — correo transaccional saliente desde `noreply@mail.arggonstores.com` | Dirección de correo del destinatario y contenido del mensaje transaccional saliente |

7.5. Los respaldos de la base de datos, de las claves y del certificado se cifran con `age` y se conservan **treinta (30) días en el mismo servidor**; no se envían a otro almacenamiento en forma automática. ArggonStores guarda además una **copia cifrada fuera del servidor, en Argentina, en un equipo bajo su control**. Los registros (logs) de los contenedores permanecen en el servidor, con tamaño acotado, y no se envían a ningún servicio externo. Si en el futuro se habilita un respaldo en otra ubicación o un servicio externo de registros, se lo listará aquí antes de activarlo y se avisará a El Comercio como cambio de subencargado o de transferencia.

---

## A.8 Conservación, exportación, devolución y destrucción

8.1. **Conservación operativa:** mientras El Comercio mantenga su cuenta. Si pide la baja, los datos operativos del encargo (catálogo, pedidos, configuración, cuenta) se eliminan, salvo lo que los §§8.2 y 8.3 permitan conservar. Antes de pedir la baja, El Comercio puede exportar sus datos (§8.5). ArggonStores no ejecuta hoy un borrado automatizado de cuentas inactivas.

8.2. **Evidencia de aceptación y de consentimientos:** los registros de aceptación de este Acuerdo y de este Anexo (versión, huella digital del texto, idioma, rol, casilla y fecha), junto con los textos publicados aceptados, se conservan hasta **cinco (5) años después de que termine la relación comercial**, y luego se destruyen. Los registros de los consentimientos de transferencia de El Comercio se destruyen junto con los datos de su tienda. La dirección IP y el agente de usuario se registran solo como evidencia.

8.3. **Archivo fiscal:** cuando una obligación legal o fiscal obligue a ArggonStores a conservar registros, los conserva por el plazo que esa obligación fije, en un archivo separado de acceso restringido y sólo con los datos de identificación indispensables.

8.4. **Comprobantes del Comercio (cuando exista emisión ante el organismo fiscal):** el deber de conservación fiscal de los comprobantes emitidos en nombre del Comercio recae, en principio, en El Comercio como emisor. ArggonStores facilitará la exportación o devolución de esos datos del encargo y, salvo obligación legal propia o instrucción distinta, no los conservará más allá de lo previsto en este Anexo y en el Acuerdo.

8.5. **Exportación:** El Comercio puede exportar los datos operativos de su tienda en formato CSV o JSON desde el panel de gestión, en cualquier momento. El archivo incluye, en lo aplicable a esa tienda: datos de la tienda y su configuración no secreta; catálogo y precios; clientes de tienda; pedidos en línea e ítems; ventas del punto de venta e ítems; metadatos de pago (montos, estado e identificadores de operación, sin datos de tarjeta); movimientos de stock; turnos de caja; y personal de la tienda (sin contraseñas). No incluye secretos, tokens, cargas crudos de avisos de pago ni cuentas de comprador del marketplace. La exportación de la cuenta de comprador del marketplace es un flujo aparte, fuera de este Anexo.

8.6. **Registro de consentimientos:** ArggonStores lleva un registro de los consentimientos del §A.7.2 (a) con la fecha, la versión y la huella digital del texto, el proveedor y el país de destino. Un comprador puede consultarlos exportando sus datos, y cuando elimina su cuenta el registro de sus consentimientos se elimina con ella.

8.7. **Fin del encargo (Ley 25.326 art. 25.2).** Una vez cumplida la prestación contractual, ArggonStores **destruirá** los datos personales tratados bajo este Anexo, salvo: (a) retención legal propia de ArggonStores en los términos de los §§8.2 y 8.3; o (b) **autorización expresa** de El Comercio para almacenarlos cuando razonablemente se presuma la posibilidad de ulteriores encargos, con las debidas condiciones de seguridad y por un período de **hasta dos (2) años**, conforme al art. 25.2. Cuando El Comercio solicite la **devolución** o exportación previa a la destrucción, ArggonStores la facilitará en formato razonable (CSV/JSON u otro acordado) y luego destruirá las copias residuales del encargo, salvo (a) o (b).

---

## A.9 Asistencia en derechos ARCO

ArggonStores asistirá al Comercio, en la medida de las funciones del producto, para atender pedidos de acceso, rectificación y eliminación (Ley 25.326 arts. 14–16) relativos a datos tratados bajo este Anexo. Los plazos legales de respuesta frente al titular siguen siendo del **Responsable** (El Comercio), salvo que la ley atribuya deber propio al encargado.

Canal de la Plataforma para coordinar: **hola@arggonstores.com** y `/contact`; para incidentes de seguridad, **security@arggonstores.com**.

---

## A.10 Auditoría

El Comercio podrá solicitar, con preaviso razonable, información razonable sobre el cumplimiento de este Anexo (informes, cuestionarios o extractos de controles), con la frecuencia y el alcance que permitan la operación y la confidencialidad de la Plataforma y de otros comercios.

---

## A.11 Vigencia

Este Anexo rige mientras dure el Acuerdo con el Comercio y los plazos de conservación posteriores. La aceptación se registra de forma inalterable con la versión y la huella digital del texto aceptado, el idioma, el rol de quien acepta, la versión del texto de la casilla y la fecha y hora del servidor.
