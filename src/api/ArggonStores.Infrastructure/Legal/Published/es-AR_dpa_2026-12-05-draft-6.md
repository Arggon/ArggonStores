# Anexo A — Encargado de tratamiento (Ley 25.326 art. 25) (borrador)

> **Borrador — no vigente en producción.** Sujeto a revisión de un abogado matriculado. No publica ni vincula hasta que Legal lo revise y se apruebe para publicación.
>
> Versión de borrador: `2026-12-05-draft-6`. Última actualización: 05/12/2026 (America/Buenos_Aires).
>
> Anexo del [Acuerdo con el Comercio](acuerdo-con-el-comercio.md). Norma: Ley 25.326 art. 25; Decreto 1558/2001 art. 25; Res. AAIP 47/2018 (medidas recomendadas); Res. AAIP 198/2023 y Res. AAIP 188/2026 (cláusulas modelo de transferencia).

**Esto no constituye asesoramiento legal.**

---

## A.1 Identificación del encargado

- **Encargado:** ArggonStores (titular del CUIT de la plataforma).
  - Titular del CUIT: persona humana, responsable monotributista. Nombre y apellido: **Gonzalo Matias Argañaraz**.
  - CUIT: **20-37956533-7**.
  - Domicilio: **Manuel Mujica Lainez 1293, piso 1, La Calera (CP 5151), Córdoba**.
  - Firmante: *Se completará antes de la publicación.*
  - Inscripción AAIP: *Se completará antes de la publicación.*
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

**Fuera de este Anexo (ArggonStores es responsable, no encargado):** cuentas de comprador del marketplace, cuentas del personal de la tienda (gestión y caja), y datos de facturación de la suscripción al servicio de ArggonStores.

El detalle campo a campo de qué es obligatorio u opcional para el deber de información del art. 6 se completa en la Política de Privacidad y en el inventario interno; este Anexo describe las categorías del encargo.

---

## A.4 Instrucciones del Comercio

4.1. El Comercio instruye a ArggonStores a tratar los datos únicamente para: (a) registrar y gestionar clientes y ventas; (b) procesar pedidos y su preparación o entrega; (c) facilitar el cobro vía Mercado Pago en la cuenta del Comercio; (d) emitir o transmitir comprobantes cuando la integración con el organismo fiscal esté activa y exista delegación vigente; (e) permitir la exportación y el ejercicio asistido de derechos de acceso, rectificación y eliminación; (f) cumplir obligaciones legales aplicables a la Plataforma como encargado.

4.2. Conforme al art. 25.1 de la Ley 25.326, ArggonStores no cederá ni aplicará los datos a un fin distinto del contrato, **ni aun para su conservación**, salvo: (i) los **subencargados** que El Comercio **autoriza expresamente** en el §A.6 (y los que se incorporen con el aviso del mismo apartado); (ii) órdenes de autoridad competente; o (iii) instrucción escrita de El Comercio. La autorización del §A.6 no releva a ArggonStores de exigir a cada subencargado obligaciones de confidencialidad y seguridad compatibles con este Anexo y con el art. 9.

4.3. El Comercio garantiza que tiene base legítima (Ley 25.326) para recabar y encargar el tratamiento de los datos que carga o genera en la Plataforma, y que informó a los titulares cuando corresponda.

---

## A.5 Seguridad y confidencialidad (arts. 9 y 10)

5.1. ArggonStores aplicará medidas técnicas y organizativas de seguridad. Las obligaciones de seguridad del **art. 9** de la Ley 25.326 incumben también al encargado (Decreto 1558/2001 art. 25 lit. b)). La Res. AAIP 47/2018 aporta un catálogo **recomendado** (referencial); no sustituye el deber legal. El estado de implementación se describe con honestidad en la tabla siguiente y no afirma cumplimiento pleno:

| Medida | Estado (verificado 31/10/2026, salvo las filas que indican otra fecha) |
|---|---|
| Aislamiento de datos por tienda | Cada consulta se limita a la tienda del Comercio; el refuerzo adicional de aislamiento a nivel de base de datos sigue en mejora continua |
| Sin datos de tarjeta en infraestructura propia | Los pagos corren por Mercado Pago (redirección o tokenización); ArggonStores guarda identificadores de operación y montos, no el número de tarjeta ni el código de seguridad |
| Cookies de sesión con flags HttpOnly y Secure | Aplicadas a las sesiones de comprador y de personal (detalle en `/privacy`) |
| Secretos y certificados de la plataforma | Los secretos están en archivos de entorno del servidor de producción, legibles por el usuario de despliegue y por los contenedores que los usan; los certificados TLS los emite Let's Encrypt y los guarda el borde en un volumen del servidor. No se usa un servicio de secretos externo (verificado 05/12/2026) |
| Claves de protección de datos en reposo | Guardadas en un volumen del servidor de producción, sin cifrar en reposo; cifrarlas en reposo está pendiente (verificado 05/12/2026) |
| Registros de auditoría | Parciales (avisos de pago, vinculación de cuenta de cobro); el inventario de registros exigibles se completa en el plan de seguridad |
| Separación de entornos | Desarrollo, integración continua y producción separados por los procesos de despliegue |

5.2. **Confidencialidad (Ley 25.326 art. 10; Dec. 1558/2001 art. 25).** ArggonStores y su personal o subencargados con acceso a los datos del encargo guardarán secreto sobre ellos y no los divulgarán ni usarán fuera de las instrucciones de El Comercio y de este Anexo, aun después de finalizado el vínculo, en la medida exigida por el art. 10. El deber cede ante orden de autoridad competente o obligación legal, con aviso a El Comercio cuando la ley lo permita.

5.3. **Incidentes:** ArggonStores notificará al Comercio **sin demora indebida**. Meta operativa: **setenta y dos (72) horas** desde el conocimiento del incidente (plazo operativo propio; no es un plazo legal argentino fijo). La notificación describirá, en lo posible: hechos, datos afectados y medidas tomadas. El Comercio sigue siendo responsable frente a los titulares y, en su caso, frente al organismo fiscal por comprobantes indebidos.

---

## A.6 Subencargados

> **TODO (abogado): aprobar antes de publicar — esta revisión es un borrador y NO está aprobada legalmente.** Cambio técnico de esta revisión: el alojamiento pasa a un servidor de Hostinger en Campinas (Brasil), el texto dice el estado real de las claves en reposo, los respaldos, los registros y el correo, y el §A.7 pasa a describir la transferencia a Brasil.

El Comercio autoriza los siguientes subencargados actuales:

| Subencargado | Función | Ubicación / nota |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Procesamiento de pagos de compradores hacia la cuenta del Comercio; vinculación por tienda; avisos de pago | Argentina / infraestructura de Mercado Pago. ArggonStores no almacena número de tarjeta ni código de seguridad. |
| **Hostinger** (Hostinger International Ltd., Chipre) | Alojamiento del borde, la web, la API y la base de datos PostgreSQL 16, todos en contenedores. Sitios públicos: **https://arggonstores.com** (tienda / POS) y **https://api.arggonstores.com** (API pública). Un servidor Linux alquilado a Hostinger, en su centro de datos de **Campinas (Brasil)** (ADR-0019). El alojamiento cambió de proveedor el 4/12/2026 | Brasil no figura en la lista argentina de países con nivel adecuado. Transferencia internacional (art. 12): la del §A.7, junto al acuerdo de tratamiento de datos de Hostinger aplicable al alojamiento. La aceptación de este Anexo por El Comercio no reemplaza las cláusulas que el §A.7 declara pendientes. |
| **Cloudflare** (Email Routing) | Recepción y reenvío del correo de los alias públicos `hola@arggonstores.com` y `security@arggonstores.com` (no se usa para correo de compradores) | Estados Unidos / infraestructura de Cloudflare. Transferencia internacional (art. 12): cláusulas de la Res. AAIP 198/2023 y/o de la Disp. 60-E/2016 Anexo II, junto con los términos de tratamiento de datos de Cloudflare aplicables al servicio. La aceptación de este Anexo por El Comercio no reemplaza esas cláusulas. |

Si en el futuro ArggonStores incorpora un proveedor de correo transaccional u otro subencargado materialmente nuevo, lo agregará a esta lista con el aviso previo de este apartado.

Hoy no hay envío de correo transaccional habilitado y el proveedor no fue elegido. Cuando se habilite, el proveedor de correo se incorporará como subencargado con el aviso previo de este apartado.

ArggonStores avisará al Comercio **por correo electrónico** a la dirección registrada —y, mientras el canal de envío transaccional no esté habilitado, mediante **aviso destacado en la aplicación**—, con una antelación de **al menos quince (15) días corridos**, antes de incorporar un subencargado materialmente nuevo, con derecho a oponerse por motivos fundados en protección de datos. Si El Comercio se opone de forma fundada y no hay alternativa razonable, podrá darse de baja sin recargo conforme a los Términos. El cambio de alojamiento del 4/12/2026 no llevó ese aviso previo: al producirse, este Anexo era un borrador sin aceptaciones registradas y el canal de correo transaccional no estaba habilitado.

---

## A.7 Transferencias internacionales

7.1. El alojamiento en un servidor de Hostinger en Campinas (Brasil; ADR-0019) implica transferencia internacional de los datos del encargo. La entidad contratada, Hostinger International Ltd., tiene su domicilio en Chipre; el tratamiento se hace en ese centro de datos.

7.2. Mecanismos previstos (provisionales, sujetos a revisión profesional antes de la publicación): (a) cláusulas contractuales tipo de la **Disp. DNPDP 60-E/2016 Anexo II** (prestación de servicios) y/o cláusulas modelo de la **Res. AAIP 198/2023** (que no derogan la Disp. 60-E/2016) o de la **Res. AAIP 188/2026** (cláusulas del Convenio 108 del Consejo de Europa); (b) acuerdo de tratamiento de datos de Hostinger aplicable al alojamiento; (c) términos de tratamiento de datos de Cloudflare aplicables a Email Routing (EE.UU.). La aceptación de este Anexo por El Comercio no basta por sí sola: el art. 12 de la Ley 25.326 admite transferencia a países no adecuados solo por las excepciones tasadas, no por la aceptación del anexo.

7.2 bis. La adopción/firma de las cláusulas modelo con cada importador y, si correspondiera, su presentación ante la AAIP (Disp. 60-E/2016 art. 2) es un paso pendiente de revisión profesional. Al 05/12/2026 el acuerdo de tratamiento de datos de Hostinger incorpora las cláusulas contractuales tipo de la Unión Europea (Decisión 2021/914) y no incluye las cláusulas modelo argentinas.

7.2 ter. Destinos y mecanismo previsto:

| País destino | Proveedor / servicio | Mecanismo previsto |
|---|---|---|
| **Brasil** | Hostinger — borde, web, aplicación, base de datos PostgreSQL, respaldos y registros | Disp. DNPDP 60-E/2016 Anexo II y/o Res. AAIP 198/2023 o 188/2026 + acuerdo de tratamiento de datos de Hostinger |
| **Estados Unidos** | Cloudflare Email Routing (`hola@`/`security@`) | Res. AAIP 198/2023 y/o Disp. 60-E/2016 Anexo II + términos de Cloudflare |
| *(futuro)* a definir | Proveedor de correo transaccional, cuando se habilite | a definir antes de habilitarlo |

7.3. No hay respaldo automático fuera del servidor. Los respaldos de la base de datos y de las claves se cifran con `age` y se conservan **treinta (30) días en el mismo servidor**; no se envían a otro almacenamiento. ArggonStores guarda además una **copia cifrada fuera del servidor, en Argentina, en un equipo bajo su control**. Los registros (logs) de los contenedores permanecen en el servidor, con tamaño acotado, y no se envían a ningún servicio externo. Si en el futuro se habilita un respaldo en otra ubicación o un servicio externo de registros, deberá listarse aquí antes de activarlo y avisarse a El Comercio como cambio de subencargado o de transferencia.

---

## A.8 Conservación, exportación, devolución y destrucción

8.1. **Conservación operativa (política en Términos / Privacidad):** tras suspensión por fin de prueba sin medio de pago, los datos operativos del Comercio (catálogo, pedidos, configuración, cuenta) se conservan **noventa (90) días** desde la suspensión, con aviso de al menos siete (7) días por correo y en la aplicación antes de eliminar. Durante esos **noventa (90) días** posteriores a la suspensión, el encargo **continúa** a los solos fines de conservación, acceso, exportación y eventual reactivación; no habilita usos nuevos. La destrucción operativa al vencimiento está prevista mediante un proceso automatizado **controlado** (exportación previa del Comercio, exclusiones del §8.1 bis y salvaguardas de la Plataforma). Ese proceso **no está habilitado por defecto en producción**; solo corre cuando la Plataforma lo activa de forma expresa bajo esas salvaguardas. Hasta entonces, la conservación y la destrucción se rigen por este Anexo, los Términos y la activación operativa de la Plataforma.

8.1 bis. **Evidencia de aceptación del Acuerdo y de este Anexo:** los registros de aceptación (versión, huella digital del texto, idioma, rol, casilla y fecha) y los textos publicados aceptados **quedan fuera** de la depuración operativa a noventa (90) días y del borrado en cascada de la tienda. Se conservan hasta **cinco (5) años después de que termine la relación comercial** (plazo provisional alineado al CCyC art. 2560, sujeto a confirmación profesional), luego se destruyen con un proceso auditado. La dirección IP y el agente de usuario se registran solo como evidencia de aceptación.

8.2. **Archivo fiscal (política en Términos / Privacidad):** Facturas C / NC emitidas **por ArggonStores** por la suscripción, cobros por banda y registros de pago necesarios: **diez (10) años** desde el cierre del ejercicio, en archivo separado de acceso restringido. Eso cubre datos de facturación **de la Plataforma como responsable**, no necesariamente los comprobantes del Comercio.

8.3. **Comprobantes del Comercio (cuando exista emisión ante el organismo fiscal):** el deber de conservación fiscal de los comprobantes emitidos en nombre del Comercio recae, en principio, en El Comercio como emisor. ArggonStores facilitará la exportación o devolución de esos datos del encargo y, salvo obligación legal propia o instrucción distinta, no los conservará más allá de lo previsto en este Anexo y en los Términos. El alcance exacto cuando ArggonStores actúe como representante ante el organismo fiscal se confirma antes de habilitar esa función en producción.

8.4. **Exportación:** El Comercio puede exportar los datos operativos de su tienda en formato CSV o JSON desde el panel de gestión, en todos los estados de la cuenta (incluida Suspendida o Cancelada), sin condicionar la exportación al pago. El archivo incluye, en lo aplicable a esa tienda: datos de la tienda y su configuración no secreta; catálogo y precios; clientes de tienda; pedidos en línea e ítems; ventas del punto de venta e ítems; metadatos de pago (montos, estado e identificadores de operación, sin datos de tarjeta); movimientos de stock; turnos de caja; personal de la tienda (sin contraseñas); y datos de la suscripción. No incluye secretos, tokens, cargas crudos de avisos de pago ni cuentas de comprador del marketplace. La exportación de la cuenta de comprador del marketplace, cuando corresponda, es un flujo aparte fuera de este Anexo.

8.5. **Fin del encargo (Ley 25.326 art. 25.2).** Una vez cumplida la prestación contractual, ArggonStores **destruirá** los datos personales tratados bajo este Anexo, salvo: (a) retención legal propia de ArggonStores en los términos de los §§8.2 y 8.3; o (b) **autorización expresa** de El Comercio para almacenarlos cuando razonablemente se presuma la posibilidad de ulteriores encargos, con las debidas condiciones de seguridad y por un período de **hasta dos (2) años**, conforme al art. 25.2. Cuando El Comercio solicite la **devolución** o exportación previa a la destrucción, ArggonStores la facilitará en formato razonable (CSV/JSON u otro acordado) y luego destruirá las copias residuales del encargo, salvo (a) o (b).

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
