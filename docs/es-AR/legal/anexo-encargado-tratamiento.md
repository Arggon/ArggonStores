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
  - Razón social / nombre: *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
  - CUIT: *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
  - Domicilio: *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
  - Firmante: *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
  - Inscripción AAIP: *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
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

4.2. Conforme al art. 25.1 de la Ley 25.326, ArggonStores no cederá ni aplicará los datos a un fin distinto del contrato, **ni aun para su conservación**, salvo: (i) los **subencargados** que El Comercio **autoriza expresamente** en el §A.6 (y los que se incorporen con el aviso del mismo apartado); (ii) órdenes de autoridad competente; o (iii) instrucción escrita de El Comercio. La autorización del §A.6 no releva a ArggonStores de exigir a cada subencargado obligaciones de confidencialidad y seguridad compatibles con este Anexo y con el art. 9.

4.3. El Comercio garantiza que tiene base legítima (Ley 25.326) para recabar y encargar el tratamiento de los datos que carga o genera en la Plataforma, y que informó a los titulares cuando corresponda.

---

## A.5 Seguridad y confidencialidad (arts. 9 y 10)

5.1. ArggonStores aplicará medidas técnicas y organizativas de seguridad. Las obligaciones de seguridad del **art. 9** de la Ley 25.326 incumben también al encargado (Decreto 1558/2001 art. 25 lit. b)). La Res. AAIP 47/2018 aporta un catálogo **recomendado** (referencial); no sustituye el deber legal. El estado de implementación se describe con honestidad en la tabla siguiente y no afirma cumplimiento pleno mientras existan ítems en Proposed/TODO:

| Medida | Estado en código / infra (verificado 28/10/2026) |
|---|---|
| Aislamiento por tienda (`StoreId`) | Predicados por consulta; ADR-0008 (HasQueryFilter / RLS) en estado **Proposed** — no es filtro global EF todavía |
| Sin PAN/CVV en infraestructura propia | Pagos con Mercado Pago (Checkout / tokens); `PaymentTransaction` guarda ids y montos, no datos de tarjeta |
| Cookies de sesión HttpOnly / Secure | `arggonstores.customer.refresh`, etc. (ver `/privacy`) |
| Secretos / certificados de plataforma | Key Vault previsto en diseño de custodia (#739); **TODO:** confirmar despliegue prod |
| Registros de auditoría | Parciales (webhooks, OAuth); **TODO:** inventario de audit logs exigibles |
| Separación de entornos | Dev / CI / prod vía pipelines Azure |

5.2. **Confidencialidad (Ley 25.326 art. 10; Dec. 1558/2001 art. 25).** ArggonStores y su personal o subencargados con acceso a los datos del encargo guardarán secreto sobre ellos y no los divulgarán ni usarán fuera de las instrucciones de El Comercio y de este Anexo, aun después de finalizado el vínculo, en la medida exigida por el art. 10. El deber cede ante orden de autoridad competente o obligación legal, con aviso a El Comercio cuando la ley lo permita.

5.3. **Incidentes:** ArggonStores notificará al Comercio **sin demora indebida** (meta operativa propuesta: **72 horas** desde el conocimiento — **TODO (abogado):** no hay plazo legal argentino fijo verificado; confirmar). La notificación describirá, en lo posible: hechos, datos afectados y medidas tomadas. El Comercio sigue siendo responsable frente a los titulares y, en su caso, frente a ARCA por comprobantes indebidos.

---

## A.6 Subencargados

El Comercio autoriza los siguientes subencargados actuales (lista mínima verificada):

| Subencargado | Función | Ubicación / nota |
|---|---|---|
| **Mercado Pago** (MercadoLibre) | Procesamiento de pagos de compradores hacia la cuenta del Comercio; OAuth por tienda; webhooks | Argentina / infraestructura de Mercado Pago. ArggonStores no almacena PAN/CVV. |
| **Microsoft Azure** | Hosting (API, base PostgreSQL, contenedores). Región de producción observada: **Brazil South** (`*.brazilsouth.azurecontainerapps.io`; resource group `ArggonStoresProd`) | Brasil **no** figura en la lista argentina de países con nivel adecuado. Transferencia internacional (art. 12): consentimiento / este Anexo + cláusulas Res. AAIP 198/2023 / Disp. 60-E/2016 junto al DPA de Microsoft — **TODO (abogado):** validez del encadenamiento encargado→subencargado. |

**No verificado en código un proveedor de email transaccional** (SendGrid, ACS Email, SMTP propio, etc.). Cualquier envío de correo (avisos de baja, incidentes, exportación) queda como **TODO (infra / producto)** y, cuando exista, deberá agregarse a esta lista con aviso previo.

ArggonStores avisará al Comercio **por correo electrónico** a la dirección registrada, con una antelación de **al menos quince (15) días corridos**, antes de incorporar un subencargado materialmente nuevo, con derecho a oponerse por motivos fundados en protección de datos. Si El Comercio se opone de forma fundada y no hay alternativa razonable, podrá darse de baja sin recargo conforme a los Términos. (**TODO (abogado):** si el plazo debe ser 30 días; **TODO (producto):** página pública de subencargados.)

---

## A.7 Transferencias internacionales

7.1. El alojamiento en Azure Brazil South implica transferencia internacional de los datos del encargo.

7.2. Mecanismos previstos (provisionales): (a) aceptación de este Anexo por El Comercio; (b) cláusulas contractuales tipo de la **Disp. DNPDP 60-E/2016 Anexo II** (prestación de servicios) y/o cláusulas modelo de la **Res. AAIP 198/2023** (que no derogan la Disp. 60-E/2016); (c) DPA de Microsoft aplicable al hosting. **TODO (abogado):** si el DPA de Microsoft difiere de los modelos y debe presentarse ante la AAIP (Disp. 60-E/2016 art. 2); qué modelo aplica a la cadena encargado→subencargado; geo-backup a EE. UU. (§7.3).

7.3. El backup geo-redundante de PostgreSQL Flexible Server en producción **no está habilitado** (confirmado en la política de deploy #940 / `prod-deploy-strategy.md`: «geo-redundant backup off»; geo-restore no disponible). La región de datos permanece **Brazil South**. Si en el futuro se habilita geo-backup u otra región, deberá listarse aquí antes de activarla y avisarse a El Comercio como cambio de subencargado / transferencia.

---

## A.8 Conservación, exportación, devolución y destrucción

8.1. **Conservación operativa (política en Términos / Privacidad, PR #987):** tras suspensión por fin de prueba sin medio de pago, los datos operativos del Comercio (catálogo, pedidos, configuración, cuenta) se conservan **90 días** desde la suspensión, con aviso ≥7 días por correo e in-app antes de eliminar. Durante esos **90 días** posteriores a la suspensión, el encargo **continúa** a los solos fines de conservación, acceso, exportación y eventual reactivación; no habilita usos nuevos. La destrucción operativa al vencimiento se rige por el §8.5 y por los Términos. **TODO (ingeniería):** en `dev` **no** se encontró un job que ejecute esa eliminación a los 90 días; hoy es compromiso documental.

8.1 bis. **Evidencia de click-wrap (#1004 / #1009):** las filas de aceptación del Acuerdo y del DPA (`MerchantAgreementAcceptances`) y los textos publicados (`MerchantAgreementDocuments`) **quedan fuera** de la depuración operativa a 90 días y del borrado en cascada de la tienda. Se conservan hasta **5 años después de que termine la relación comercial** (provisional — CCyC art. 2560; **abogado debe confirmar**), luego se destruyen con un proceso auditado. IP y User-Agent se registran solo como evidencia de aceptación.

8.2. **Archivo fiscal (política en Términos / Privacidad):** Facturas C / NC emitidas **por ArggonStores** por la suscripción, cobros por banda y registros de pago necesarios: **diez (10) años** desde el cierre del ejercicio, en archivo separado de acceso restringido. Eso cubre datos de facturación **de la Plataforma como responsable**, no necesariamente los comprobantes del Comercio.

8.3. **Comprobantes del Comercio (cuando exista emisión ARCA):** **TODO (abogado / contador):** si el deber de conservación fiscal (≈10+ años; Decreto 1397/1979; CCyC art. 328) recae solo en El Comercio (emisor), de modo que ArggonStores deba devolver/exportar y luego borrar, o si como Representante debe conservar copia.

8.4. **Exportación:** los Términos prometen exportación de datos del Comercio disponible en todos los estados (incluso Suspendida/Cancelada), sin condicionarla al pago. **Enviado:** exportación CSV/JSON del encargado vía [#1023](https://github.com/Arggon/ArggonStores/pull/1023) (merge `6100a05b`); disponible bajo `CanExport` también en Suspendida/Cancelada. El export de comprador del marketplace sigue TODO (#742). **TODO (producto):** purge que preserve el archivo fiscal (#1003); streaming [#1025](https://github.com/Arggon/ArggonStores/issues/1025); índices [#1029](https://github.com/Arggon/ArggonStores/issues/1029).

8.5. **Fin del encargo (Ley 25.326 art. 25.2).** Una vez cumplida la prestación contractual, ArggonStores **destruirá** los datos personales tratados bajo este Anexo, salvo: (a) retención legal propia de ArggonStores en los términos de los §§8.2 y 8.3; o (b) **autorización expresa** de El Comercio para almacenarlos cuando razonablemente se presuma la posibilidad de ulteriores encargos, con las debidas condiciones de seguridad y por un período de **hasta dos (2) años**, conforme al art. 25.2. Cuando El Comercio solicite la **devolución** o exportación previa a la destrucción, ArggonStores la facilitará en formato razonable (CSV/JSON u otro acordado) y luego destruirá las copias residuales del encargo, salvo (a) o (b).

---

## A.9 Asistencia en derechos ARCO

ArggonStores asistirá al Comercio, en la medida de las funciones del producto, para atender pedidos de acceso, rectificación y eliminación (Ley 25.326 arts. 14–16) relativos a datos tratados bajo este Anexo. Los plazos legales de respuesta frente al titular siguen siendo del **Responsable** (El Comercio), salvo que la ley atribuya deber propio al encargado.

Canal de la Plataforma para coordinar: `/contact` (se publicará una dirección de correo de privacidad cuando esté disponible).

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
