# Acuerdo con el Comercio (borrador)

> **Borrador — no vigente en producción.** Este documento es un texto marco informativo y está **sujeto a revisión de un abogado matriculado**. No publica ni vincula hasta que Legal lo revise y se apruebe para publicación.
>
> Versión de borrador: `2026-11-02-draft-3`. Última actualización del borrador: 02/11/2026 (America/Buenos_Aires).
>
> El Anexo A (encargado de tratamiento) se publica en `/dpa`.

**Esto no constituye asesoramiento legal.** Un abogado o contador matriculado debe confirmar el alcance y la redacción antes de la publicación.

---

## Partes

1. **ArggonStores** (la "Plataforma"): el prestador del servicio SaaS / marketplace, identificado como el titular del CUIT de la plataforma.
   - **Razón social / nombre:** *Se completará antes de la publicación.*
   - **CUIT:** *Se completará antes de la publicación.*
   - **Domicilio legal:** *Se completará antes de la publicación.*
   - **Firmante / representante legal:** *Se completará antes de la publicación.*
   - **N.º de inscripción AAIP (Registro Nacional de Bases de Datos):** *Se completará antes de la publicación.*
   - Canal de soporte: ver `/contact` (correo, WhatsApp y horario se publicarán cuando estén disponibles; Disp. 954/2025 art. 6).

2. **El Comercio**: la tienda que se da de alta en ArggonStores y acepta este Acuerdo (y su Anexo A) al onboarding.
   - Los datos fiscales del Comercio (CUIT, razón social / nombre, condición frente al IVA, etc.) son los que El Comercio carga en **Mi tienda**. La Plataforma no inventa esos datos.

---

## 1. Objeto

Este Acuerdo regula la relación entre ArggonStores y El Comercio por el uso de la plataforma SaaS (punto de venta, gestión de tienda, tienda en línea y marketplace) y la suscripción asociada.

Los **Términos y condiciones** y la **Política de privacidad** publicados en `/terms` y `/privacy` forman parte del marco contractual con El Comercio en lo que no se oponga a este Acuerdo. En materia de datos personales de clientes finales del Comercio, prevalece el Anexo A publicado en `/dpa`.

---

## 2. Rol de la Plataforma

2.1. ArggonStores conecta compradores con tiendas. El contrato de compraventa de bienes se celebra **entre el comprador y El Comercio**. ArggonStores no es la vendedora de esos bienes.

2.2. Los pagos de los compradores por mercadería del Comercio se acreditan en la cuenta de Mercado Pago **del Comercio** (autorización OAuth / marketplace). **ArggonStores no custodia, cobra ni liquida el producido de esas ventas** y no cobra comisión porcentual sobre ellas (cuota mensual fija de suscripción SaaS, según los Términos).

2.3. Las cuotas de suscripción SaaS son un cobro separado hacia la cuenta de Mercado Pago de la Plataforma.

---

## 3. Datos personales — roles (Ley 25.326)

| Conjunto de datos | Responsable | Encargado |
|---|---|---|
| Clientes del Comercio en el punto de venta / lista Clientes (nombre, documento opcional, correo, teléfono, notas) | El Comercio | ArggonStores |
| Datos de comprador en pedidos online del Comercio (nombre, correo, teléfono, domicilio de envío, notas) | El Comercio | ArggonStores |
| Asociación cliente–venta en el punto de venta | El Comercio | ArggonStores |
| Cuenta de comprador del marketplace (correo, nombre, teléfono, credenciales) y direcciones de cuenta | ArggonStores | — |
| Cuenta de personal de la tienda / gestión y facturación de la suscripción SaaS | ArggonStores | — |

El detalle de instrucciones, seguridad, subencargados, conservación y fin del encargo está en el Anexo A (`/dpa`).

---

## 4. Facturación electrónica del Comercio (ARCA) — modelo delegado

4.1. Cuando la integración con el organismo fiscal esté activa, **El Comercio es el emisor** del comprobante. ArggonStores actúa solo como Representante técnico según la delegación que El Comercio configure en el Administrador de Relaciones de ARCA.

4.2. El Comercio puede **revocar** esa delegación en cualquier momento. ArggonStores dejará de emitir en cuanto detecte la revocación.

4.3. **ArggonStores no custodia claves privadas del Comercio** (modelo de plataforma; certificado propio de la Plataforma).

4.4. Hasta que esa integración esté disponible, el ticket del punto de venta **no es factura** (ver la guía de usuario sobre ticket y factura). Esta cláusula se actualizará cuando la emisión electrónica del Comercio esté habilitada en producción.

---

## 5. Aceptación

5.1. El Comercio acepta este Acuerdo y el Anexo A de forma activa al onboarding (casilla + versión + marca de tiempo).

5.2. La aceptación queda registrada de forma inalterable con la versión y la huella digital (SHA-256) del texto aceptado, el idioma, el rol de quien acepta, la versión del texto de la casilla y la fecha y hora del servidor. Quien acepta este Acuerdo y el Anexo A en nombre de El Comercio declara contar con facultades suficientes para obligarlo.

---

## 6. Vigencia y terminación

6.1. El Acuerdo rige mientras El Comercio mantenga una cuenta activa o en los plazos de conservación previstos en los Términos / Anexo A tras la suspensión o baja.

6.2. La baja del servicio y el arrepentimiento se rigen por los Términos (incluidos los botones exigidos por Disp. 954/2025 cuando estén publicados en la interfaz).

---

## 7. Responsabilidad (provisional)

7.1. ArggonStores no responde por el contenido fiscal o comercial que El Comercio carga, ni por caídas de ARCA o de Mercado Pago ajenas a la Plataforma.

7.2. Nada de lo dispuesto en esta cláusula 7 limita las obligaciones legales de ArggonStores bajo la Ley 25.326 (en especial arts. 9, 10 y 25) ni la responsabilidad por dolo o culpa grave. Cualquier tope cuantitativo de responsabilidad frente a PyME, y su validez si El Comercio califica como consumidor bajo la Ley 24.240, queda sujeto a revisión de un abogado matriculado antes de la publicación; este borrador **no** fija un tope numérico.

---

## 8. Ley aplicable y jurisdicción

Salvo disposición en contrario de los Términos vigentes, se aplica la ley de la República Argentina y los tribunales de la Provincia de Córdoba (alineado con `/terms`), sin perjuicio de los derechos irrenunciables del consumidor.

---

## Anexo

- Anexo A — Encargado de tratamiento (Ley 25.326 art. 25): `/dpa`
