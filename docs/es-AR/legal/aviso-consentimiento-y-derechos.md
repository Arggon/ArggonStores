# Aviso de consentimiento y derechos de los titulares (Ley 25.326) (borrador)

> **Borrador — no vigente en producción.** Texto marco para titulares de datos (compradores, personal de tienda y, en lo que corresponda, El Comercio como persona). Sujeto a revisión de abogado matriculado. Complementa `/privacy` y el [inventario](inventario-bases-datos-personales.md).
>
> Versión de borrador: `2026-10-28-draft-741`. Última actualización: 29/10/2026 (America/Buenos_Aires).
>
> Redacción en tercera persona / neutra.

**Esto no constituye asesoramiento legal.**

---

## 1. Quién es el responsable

El responsable del tratamiento de las **bases propias** de la plataforma (cuentas de comprador del marketplace, cuentas de personal de tienda, datos de la tienda y de la suscripción SaaS) es el **titular del CUIT de ArggonStores**.

- Razón social / nombre, CUIT y domicilio: *TODO (titular del CUIT, #739/#741) — se completarán antes de la publicación.*
- N.º de inscripción en el Registro Nacional de Bases de Datos (AAIP): *TODO (#741) — la inscripción es tarea administrativa del titular del CUIT vía TAD; no inventar número.*
- Canal para ejercer derechos: `/contact` (se publicará una dirección de correo de privacidad cuando esté disponible).

Respecto de los datos de **clientes finales del Comercio** tratados en POS / storefront, El Comercio es **responsable** y ArggonStores actúa como **encargado** conforme al [Acuerdo con el Comercio](acuerdo-con-el-comercio.md) y su [Anexo A](anexo-encargado-tratamiento.md) (#744).

---

## 2. Finalidades e información (art. 6)

ArggonStores informa a los titulares, en lo esencial:

| Finalidad | Datos típicos | Carácter |
|---|---|---|
| Crear y administrar la cuenta de comprador o de personal de tienda | Nombre, correo, teléfono, credenciales | Necesario para el servicio |
| Procesar pedidos y entregas / retiros | Datos de pedido y domicilio de envío | Necesario para cumplir el pedido |
| Cobrar la suscripción SaaS al Comercio | Identificación del Comercio, plan, metadatos de pago (sin PAN/CVV) | Necesario para el contrato SaaS |
| Cumplir deberes fiscales de la Plataforma | Datos mínimos de facturación | Obligación legal (hipótesis; contador) |
| Seguridad y prevención de abuso | Tokens de sesión, huella de dispositivo | Necesario / **TODO (abogado):** base exacta |

**TODO (producto / abogado):** inventario campo a campo de obligatoriedad u opcionalidad (también abierto en `/privacy`).

La negativa a suministrar datos necesarios impide completar el registro, el pedido o el alta de tienda.

---

## 3. Consentimiento

3.1. El tratamiento se basa, según el caso, en la ejecución de la relación contractual / prestación del servicio, en obligaciones legales y, cuando la ley lo exija, en el **consentimiento libre, informado y expreso** del titular (Ley 25.326 arts. 5–6).

3.2. **Estándar previsto de aceptación** (producto / ingeniería — las casillas aún no están cableadas en `dev`; ver también #1004 para Terms/DPA del Comercio). Al crear la cuenta, el titular / El Comercio:

1. declara haber leído la [Política de Privacidad](/privacy) (información del art. 6 de la Ley 25.326);
2. acepta los [Términos del Servicio](/terms) (relación contractual);
3. **solo si** alguna finalidad requiera consentimiento específico (p. ej. marketing propio de la Plataforma o una transferencia internacional fundada únicamente en consentimiento), marca una casilla **separada**, no pre-tildada, con el texto de esa finalidad.

Las finalidades necesarias para prestar el servicio y cumplir deberes legales se informan en `/privacy` y no se condicionan a un “consentimiento” genérico único. ArggonStores **no** solicita hoy consentimiento para marketing propio hacia clientes del Comercio (Anexo A). **No** se usa una sola casilla «Acepto Privacy y Terms» como único consentimiento del art. 5 para la transferencia a Brazil South.

3.3. El consentimiento para finalidades distintas (p. ej. marketing propio de la Plataforma hacia clientes del Comercio) **no** se solicita hoy; ArggonStores declara no usar esos datos para marketing propio ajeno al servicio (Anexo A).

---

## 4. Derechos de acceso, rectificación y eliminación (arts. 14–16)

El titular puede solicitar:

| Derecho | Plazo legal de respuesta (frente al responsable) | Cómo ejercerlo en ArggonStores (bases propias) |
|---|---|---|
| **Acceso** (art. 14) | Dentro de **diez (10) días** corridos | Perfil de cuenta (edición hoy; **exportación: TODO #742**) o `/contact` |
| **Rectificación** (art. 16) | Dentro de **cinco (5) días hábiles** | Perfil / `/contact` |
| **Eliminación / actualización** (art. 16) | Dentro de **cinco (5) días hábiles** | `/contact` (**borrado de cuenta: TODO #742**; límites por archivo fiscal) |

Para datos de clientes del **Comercio** tratados bajo el Anexo A, el titular debe dirigirse en primer lugar al **Comercio** (responsable). ArggonStores asistirá al Comercio en la medida de las funciones del producto (Anexo A §A.9).

La exportación CSV/JSON del Comercio en todos los estados se envió en [#1023](https://github.com/Arggon/ArggonStores/pull/1023) (merge `6100a05b`). UI del encargado: **Datos → Exportar**. Seguimientos: streaming [#1025](https://github.com/Arggon/ArggonStores/issues/1025), índices [#1029](https://github.com/Arggon/ArggonStores/issues/1029).

---

## 5. Destinatarios y transferencias internacionales

- **Tiendas** involucradas en un pedido (datos necesarios para cumplirlo).
- **Mercado Pago** (pagos y preapproval de suscripción); sin PAN/CVV en infraestructura de ArggonStores.
- **Microsoft Azure**, región de producción **Brazil South**. Brasil no tiene nivel adecuado declarado por la AAIP. La transferencia internacional (art. 12) se cubre con cláusulas contractuales tipo Disp. **60-E/2016** Anexo II y/o Res. AAIP **198/2023**, junto al DPA de Microsoft, una vez ejecutadas por el abogado (**TODO abogado / bloquea prod:** ejecutar y, si el contrato difiere del modelo, presentar a la AAIP en 30 días corridos).
  - **Clientes finales del Comercio** (POS / storefront): El Comercio (responsable) → ArggonStores (encargado, Anexo A) → Azure Brazil South (subencargado); el Comercio autoriza esa ruta vía el DPA.
  - **Bases propias de la Plataforma** (compradores marketplace, personal de tienda, facturación SaaS): el titular del CUIT (responsable) transfiere a Azure bajo las cláusulas / DPA de Microsoft de la Plataforma; el Anexo A del Comercio **no** cubre por sí solo esa ruta.

Detalle técnico: [inventario](inventario-bases-datos-personales.md). Backup geo-redundante: **no habilitado** (#940).

---

## 6. Órgano de control (AAIP)

LA AGENCIA DE ACCESO A LA INFORMACIÓN PÚBLICA, en su carácter de Órgano de Control de la Ley N° 25.326, tiene la atribución de atender las denuncias y reclamos que interpongan quienes resulten afectados en sus derechos por incumplimiento de las normas vigentes en materia de protección de datos personales.

Más información: https://www.argentina.gob.ar/aaip/datospersonales  
(texto exigido por Res. AAIP 14/2018; también reproducido en `/privacy`).

---

## 7. Conservación (resumen)

- Datos operativos del Comercio tras suspensión por fin de prueba sin medio de pago: **90 días**, con aviso ≥7 días antes del borrado operativo (política en Terms/Privacy; **TODO eng:** job #1003).
- Archivo fiscal de Facturas C / NC de la **Plataforma**: **diez (10) años**.
- Datos de comprador marketplace: mientras la cuenta esté activa y los plazos de pedido, reclamo y ley; borrado de cuenta **TODO #742**.

---

## 8. Vigencia

Este aviso es borrador hasta la revisión de abogado, la inscripción AAIP (#741), la definición del titular del CUIT (#739) y la implementación de los TODOs de producto citados. Español es la versión autoritativa frente a la traducción EN.
