# Acuerdo con el Comercio (borrador)

> **Borrador — no vigente en producción.** Este documento es un texto marco informativo y está **sujeto a revisión de un abogado matriculado**. No publica ni vincula hasta que Legal lo revise y Gonzalo lo apruebe expresamente.
>
> Versión de borrador: `2026-10-28-draft-744`. Última actualización del borrador: 28/10/2026 (America/Buenos_Aires).
>
> El DPA es el [Anexo A — Encargado de tratamiento](anexo-encargado-tratamiento.md).

**Esto no constituye asesoramiento legal.** Un abogado o contador matriculado debe confirmar el alcance y la redacción antes de la publicación.

---

## Partes

1. **ArggonStores** (la "Plataforma"): el prestador del servicio SaaS / marketplace, identificado como el titular del CUIT de la plataforma.
   - **Razón social / nombre:** *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
   - **CUIT:** *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
   - **Domicilio legal:** *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
   - **Firmante / representante legal:** *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
   - **N.º de inscripción AAIP (Registro Nacional de Bases de Datos):** *TODO (titular del CUIT, #739/#741) — se completará antes de la publicación.*
   - Canal de soporte: ver `/contact` (correo, WhatsApp y horario se publicarán cuando estén disponibles; Disp. 954/2025 art. 6).

2. **El Comercio**: la tienda que se da de alta en ArggonStores y acepta este Acuerdo (y su Anexo A) al onboarding.
   - Los datos fiscales del Comercio (CUIT, razón social / nombre, condición frente al IVA, etc.) son los que El Comercio carga en **Mi tienda**. La Plataforma no inventa esos datos.

---

## 1. Objeto

Este Acuerdo regula la relación entre ArggonStores y El Comercio por el uso de la plataforma SaaS (POS, gestión de tienda, storefront y marketplace) y la suscripción asociada.

Los **Términos y condiciones** y la **Política de privacidad** publicados en `/terms` y `/privacy` forman parte del marco contractual con El Comercio en lo que no se oponga a este Acuerdo. En materia de datos personales de clientes finales del Comercio, prevalece el [Anexo A](anexo-encargado-tratamiento.md).

---

## 2. Rol de la Plataforma

2.1. ArggonStores conecta compradores con tiendas. El contrato de compraventa de bienes se celebra **entre el comprador y El Comercio**. ArggonStores no es la vendedora de esos bienes.

2.2. Los pagos de los compradores por mercadería del Comercio se acreditan en la cuenta de Mercado Pago **del Comercio** (OAuth / marketplace). **ArggonStores no custodia, cobra ni liquida el producido de esas ventas** y no cobra comisión porcentual sobre ellas (cuota mensual fija de suscripción SaaS, según los Términos).

2.3. Las cuotas de suscripción SaaS son un cobro separado hacia la cuenta de Mercado Pago de la Plataforma.

---

## 3. Datos personales — roles (Ley 25.326)

| Conjunto de datos | Responsable | Encargado | Evidencia en código (dev) |
|---|---|---|---|
| Clientes del Comercio en POS / lista Clientes (`StoreCustomer`: nombre, DNI/CUIT opcional, email, teléfono, notas) | El Comercio | ArggonStores | `Domain/Entities/StoreCustomer.cs` |
| Datos de comprador en pedidos online del Comercio (`EcommerceOrder`: nombre, email, teléfono, domicilio de envío, notas) | El Comercio | ArggonStores | `Domain/Entities/EcommerceOrder.cs` |
| Asociación cliente–venta POS (`Sale.CustomerId` / `CustomerName`) | El Comercio | ArggonStores | `Domain/Entities/Sale.cs` |
| Cuenta de comprador del marketplace (`Customer`: email, nombre, teléfono, hash de contraseña) y direcciones de cuenta | ArggonStores | — | `Domain/Entities/Customer.cs`, `CustomerAddress.cs` |
| Cuenta de personal de la tienda / Manager y facturación de la suscripción SaaS | ArggonStores | — | usuarios de tienda; cobros de suscripción (Mercado Pago preapproval) |

El detalle de instrucciones, seguridad, subencargados, conservación y fin del encargo está en el [Anexo A](anexo-encargado-tratamiento.md).

---

## 4. Facturación electrónica del Comercio (ARCA) — modelo delegado

4.1. Cuando exista la integración ARCA (issue #739 y siguientes), **El Comercio es el emisor** del comprobante. ArggonStores actúa solo como Representante técnico según la delegación que El Comercio configure en el Administrador de Relaciones de ARCA.

4.2. El Comercio puede **revocar** esa delegación en cualquier momento. ArggonStores dejará de emitir en cuanto detecte la revocación.

4.3. **ArggonStores no custodia claves privadas del Comercio** (ADR-0009: modelo de plataforma; certificado propio de la Plataforma).

4.4. Hasta que la integración esté disponible, el ticket del POS **no es factura** (ver guía de usuario, capítulo ticket/factura). TODO: actualizar esta cláusula cuando #739/#772 (u issues de emisión) entren en producción.

---

## 5. Aceptación

5.1. El Comercio acepta este Acuerdo y el Anexo A de forma activa al onboarding (casilla + versión + marca de tiempo), según el requisito de #744.

5.2. La aceptación se persiste de forma append-only (`MerchantAgreementAcceptances`) con versión, SHA-256 del texto publicado, locale, rol del aceptante, versión del texto de la casilla y marca de tiempo UTC del servidor (#1004 / #1009). **TODO (abogado):** declarar que el Manager que acepta (alta o re-aceptación) manifiesta autoridad para vincular a El Comercio; no existe un rol Owner separado en el producto.

---

## 6. Vigencia y terminación

6.1. El Acuerdo rige mientras El Comercio mantenga una cuenta activa o en los plazos de conservación previstos en los Términos / Anexo A tras la suspensión o baja.

6.2. La baja del servicio y el arrepentimiento se rigen por los Términos (botones exigidos por Disp. 954/2025 — UI pendiente #745).

---

## 7. Responsabilidad (provisional)

7.1. ArggonStores no responde por el contenido fiscal o comercial que El Comercio carga, ni por caídas de ARCA o de Mercado Pago ajenas a la Plataforma.

7.2. Nada de lo dispuesto en esta cláusula 7 limita las obligaciones legales de ArggonStores bajo la Ley 25.326 (en especial arts. 9, 10 y 25) ni la responsabilidad por dolo o culpa grave. **TODO (abogado):** tope cuantitativo razonable frente a PyME; validez frente a Ley 24.240 si El Comercio califica como consumidor.

---

## 8. Ley aplicable y jurisdicción

Salvo disposición en contrario de los Términos vigentes, se aplica la ley de la República Argentina y los tribunales de la Provincia de Córdoba (alineado con `/terms` §9), sin perjuicio de los derechos irrenunciables del consumidor.

---

## Anexo

- [Anexo A — Encargado de tratamiento (Ley 25.326 art. 25)](anexo-encargado-tratamiento.md)
