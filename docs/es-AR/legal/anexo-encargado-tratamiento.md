# Anexo A — Encargado de tratamiento (Ley 25.326 art. 25) (borrador)

> **Borrador — no vigente en producción.** Sujeto a revisión de un abogado matriculado. No publica ni vincula hasta que Legal lo revise y Gonzalo lo apruebe.
>
> Versión de borrador: `2026-10-28-draft-744`. Última actualización: 28/10/2026 (America/Buenos_Aires).
>
> Anexo del [Acuerdo con el Comercio](acuerdo-con-el-comercio.md). Norma: Ley 25.326 art. 25; Decreto 1558/2001 art. 25; Res. AAIP 47/2018 (medidas recomendadas); Res. AAIP 198/2023 (cláusulas modelo de transferencia).

**Esto no constituye asesoramiento legal.**

---

## A.1 Identificación del encargado

- **Encargado:** ArggonStores (titular del CUIT de la plataforma).
  - Razón social / nombre: *[PLACEHOLDER — TODO (titular del CUIT, #739/#741)]*
  - CUIT: *[PLACEHOLDER — TODO (titular del CUIT, #739/#741)]*
  - Domicilio: *[PLACEHOLDER — TODO (titular del CUIT, #739/#741)]*
  - Firmante: *[PLACEHOLDER — TODO (titular del CUIT, #739/#741)]*
  - Inscripción AAIP: *[PLACEHOLDER — TODO (titular del CUIT, #739/#741)]*
- **Responsable (respecto de los datos del presente Anexo):** El Comercio.

---

## A.2 Objeto del encargo

ArggonStores trata datos personales de clientes finales **por cuenta y según las instrucciones de El Comercio**, para prestar el POS, la lista de clientes, el storefront, los pedidos online y (cuando exista) la emisión de comprobantes en nombre del Comercio.

ArggonStores **no** usa esos datos para fines propios ajenos al servicio (por ejemplo, marketing propio hacia clientes del Comercio), salvo obligación legal o instrucción documentada del Comercio.

---

## A.3 Categorías de datos y titulares (verificado en código, `dev`)

| Categoría | Campos (código) | Titulares | Origen |
|---|---|---|---|
| Cliente de tienda (POS / Clientes) | `FullName`, `DocumentNumber?`, `Email?`, `Phone?`, `Notes?` | Personas humanas / jurídicas clientes del Comercio | Alta por el Comercio o asociación en venta |
| Pedido storefront | `CustomerName`, `CustomerEmail`, `CustomerPhone?`, domicilio de envío (`ShippingAddressLine1/2`, `City`, `StateOrProvince`, `PostalCode?`), `Notes?` | Compradores del storefront del Comercio | Checkout (cuenta o invitado) |
| Venta POS | `CustomerId?` → `StoreCustomer`, `CustomerName?` | Clientes asociados a la venta | POS |
| Pagos (metadatos) | `PaymentTransaction`: proveedor (Mercado Pago), montos, ids de preferencia/pago, estado; **sin PAN/CVV** | Relacionados al pedido | Webhooks / API Mercado Pago |

**Fuera de este Anexo (ArggonStores es responsable, no encargado):** cuentas de comprador del marketplace (`Customer` + `CustomerAddress`), cuentas de Manager/cajero, y datos de facturación de la suscripción SaaS a ArggonStores.

**TODO (producto):** inventario campo a campo de obligatoriedad / opcionalidad para el deber de información del art. 6 (también pendiente en `/privacy`).

---

## A.4 Instrucciones del Comercio

4.1. El Comercio instruye a ArggonStores a tratar los datos únicamente para: (a) registrar y gestionar clientes y ventas; (b) procesar pedidos y fulfillment; (c) facilitar el cobro vía Mercado Pago en la cuenta del Comercio; (d) emitir o transmitir comprobantes cuando la integración ARCA esté activa y exista delegación vigente; (e) permitir exportación y ejercicio de derechos ARCO asistidos; (f) cumplir obligaciones legales aplicables a la Plataforma como encargado.

4.2. ArggonStores no cederá los datos a terceros salvo: subencargados del §A.6, órdenes de autoridad competente, o instrucción escrita del Comercio.

4.3. El Comercio garantiza que tiene base legítima (Ley 25.326) para recabar y encargar el tratamiento de los datos que carga o genera en la Plataforma, y que informó a los titulares cuando corresponda.

---

## A.5 Seguridad y confidencialidad (arts. 9 y 10)

5.1. ArggonStores aplicará medidas técnicas y organizativas alineadas con las recomendaciones de la Res. AAIP 47/2018, en la medida implementada en el producto:

| Medida | Estado en código / infra (verificado 28/10/2026) |
|---|---|
| Aislamiento por tienda (`StoreId`) | Predicados por consulta; ADR-0008 (HasQueryFilter / RLS) en estado **Proposed** — no es filtro global EF todavía |
| Sin PAN/CVV en infraestructura propia | Pagos con Mercado Pago (Checkout / tokens); `PaymentTransaction` guarda ids y montos, no datos de tarjeta |
| Cookies de sesión HttpOnly / Secure | `arggonstores.customer.refresh`, etc. (ver `/privacy`) |
| Secretos / certificados de plataforma | Key Vault previsto en diseño de custodia (#739); **TODO:** confirmar despliegue prod |
| Registros de auditoría | Parciales (webhooks, OAuth); **TODO:** inventario de audit logs exigibles |
| Separación de entornos | Dev / CI / prod vía pipelines Azure |

5.2. El personal o subencargados con acceso estarán sujetos a deber de confidencialidad.

5.3. **Incidentes:** ArggonStores notificará al Comercio **sin demora indebida** (meta operativa propuesta: **72 horas** desde el conocimiento — **TODO (abogado):** no hay plazo legal argentino fijo verificado; confirmar). La notificación describirá, en lo posible: hechos, datos afectados y medidas tomadas. El Comercio sigue siendo responsable frente a los titulares y, en su caso, frente a ARCA por comprobantes indebidos.

---

## A.6 Subencargados

El Comercio autoriza los siguientes subencargados actuales (lista mínima verificada):

| Subencargado | Función | Ubicación / nota |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Procesamiento de pagos de compradores hacia la cuenta del Comercio; OAuth por tienda; webhooks | Argentina / infraestructura de Mercado Pago. ArggonStores no almacena PAN/CVV. |
| **Microsoft Azure** | Hosting (API, base PostgreSQL, contenedores). Región de producción observada: **Brazil South** (`*.brazilsouth.azurecontainerapps.io`; resource group `ArggonStoresProd`) | Brasil **no** figura en la lista argentina de países con nivel adecuado. Transferencia internacional (art. 12): consentimiento / este Anexo + cláusulas Res. AAIP 198/2023 / Disp. 60-E/2016 junto al DPA de Microsoft — **TODO (abogado):** validez del encadenamiento encargado→subencargado. |

**No verificado en código un proveedor de email transaccional** (SendGrid, ACS Email, SMTP propio, etc.). Cualquier envío de correo (avisos de baja, incidentes, exportación) queda como **TODO (infra / producto)** y, cuando exista, deberá agregarse a esta lista con aviso previo.

ArggonStores avisará al Comercio **antes** de incorporar un subencargado materialmente nuevo, con plazo razonable para oponerse por motivos fundados en protección de datos (**TODO (abogado):** plazo concreto; **TODO (producto):** página pública de subencargados).

---

## A.7 Transferencias internacionales

7.1. El alojamiento en Azure Brazil South implica transferencia internacional de los datos del encargo.

7.2. Mecanismos previstos (provisionales): (a) aceptación de este Anexo por El Comercio; (b) cláusulas contractuales tipo Res. AAIP 198/2023 y/o Disp. 60-E/2016 Anexo II; (c) DPA de Microsoft. **TODO (abogado):** si el DPA de Microsoft debe presentarse ante la AAIP (Disp. 60/2016 art. 2) y qué modelo aplica a encargado→subencargado.

7.3. Si se usan regiones adicionales (p. ej. respaldos geo hacia EE. UU.), deberán listarse aquí. **TODO (infra):** confirmar si el geo-backup a South Central US está activo y documentarlo o deshabilitarlo.

---

## A.8 Conservación, exportación, devolución y destrucción

8.1. **Conservación operativa (política en Términos / Privacidad, PR #987):** tras suspensión por fin de prueba sin medio de pago, los datos operativos del Comercio (catálogo, pedidos, configuración, cuenta) se conservan **90 días** desde la suspensión, con aviso ≥7 días por correo e in-app antes de eliminar. **TODO (ingeniería):** en `dev` **no** se encontró un job que ejecute esa eliminación a los 90 días; hoy es compromiso documental.

8.2. **Archivo fiscal (política en Términos / Privacidad):** Facturas C / NC emitidas **por ArggonStores** por la suscripción, cobros por banda y registros de pago necesarios: **diez (10) años** desde el cierre del ejercicio, en archivo separado de acceso restringido. Eso cubre datos de facturación **de la Plataforma como responsable**, no necesariamente los comprobantes del Comercio.

8.3. **Comprobantes del Comercio (cuando exista emisión ARCA):** **TODO (abogado / contador):** si el deber de conservación fiscal (≈10+ años; Decreto 1397/1979; CCyC art. 328) recae solo en El Comercio (emisor), de modo que ArggonStores deba devolver/exportar y luego borrar, o si como Representante debe conservar copia.

8.4. **Exportación:** los Términos prometen exportación de datos del Comercio disponible en todos los estados (incluso Suspendida/Cancelada), sin condicionarla al pago. **Hallazgo de código (sorpresa):** en `dev` **no** hay endpoint ni UI de exportación CSV/JSON del Comercio. El export de cuenta de comprador del marketplace también está marcado TODO (#742). **TODO (producto / #744 AC):** implementar exportación (CSV/JSON) y flujo de borrado que preserve el archivo fiscal legal.

8.5. Al terminar el encargo, ArggonStores devolverá o destruirá los datos del encargo según instrucción del Comercio, **salvo** retención legal propia o la del §8.2/8.3.

---

## A.9 Asistencia en derechos ARCO

ArggonStores asistirá al Comercio, en la medida de las funciones del producto, para atender pedidos de acceso, rectificación y eliminación (Ley 25.326 arts. 14–16) relativos a datos tratados bajo este Anexo. Los plazos legales de respuesta frente al titular siguen siendo del **Responsable** (El Comercio), salvo que la ley atribuya deber propio al encargado.

Canal de la Plataforma para coordinar: `/contact` (*[PLACEHOLDER — correo de privacidad pendiente]*).

---

## A.10 Auditoría

El Comercio podrá solicitar, con preaviso razonable, información razonable sobre el cumplimiento de este Anexo (informes, cuestionarios, extractos de controles). **TODO (abogado):** alcance, frecuencia y confidencialidad; **TODO (seguridad):** paquete de evidencias.

---

## A.11 Vigencia

Este Anexo rige mientras dure el Acuerdo con el Comercio y los plazos de conservación posteriores. La aceptación click-wrap (versión + timestamp) es el mecanismo previsto; **TODO (abogado):** validez frente a CCyC arts. 984–989 (contratos por adhesión).

---

## A.12 Preguntas abiertas para el profesional

1. ¿Es válido el acuerdo de encargado aceptado por clic, o debe firmarse?
2. ¿Qué plazo de conservación de comprobantes del Comercio aplica una vez dada de baja la cuenta, y debe ArggonStores conservar copia?
3. ¿Qué límite de responsabilidad es razonable frente a comercios PyME?
4. ¿Bastan el DPA de Microsoft + cláusulas Res. 198/2023 para Brazil South?
