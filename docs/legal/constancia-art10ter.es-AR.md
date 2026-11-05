---
# MAINTAINER NOTE (not user-facing — strip this front matter before sending to the consumer)
status: provisional
audience: maintainers
counsel_reviewed: false
language: es-AR
voseo: true
shared_for:
  - Baja
  - Arrepentimiento
path_in_repo: docs/legal/constancia-art10ter.es-AR.md
notes: |
  Plantilla provisional de constancia escrita (Ley 24.240 art. 10 ter).
  No está revisada por un abogado matriculado. Requiere sign-off de abogado
  antes de encender Billing:SelfServiceCancelEnabled en producción.
  El texto público debajo del cierre del front matter no debe incluir números
  de issue, TODOs, nombres internos de producto ni nombres de personas del equipo.
  El renderizador debe parsear y descartar este front matter; ningún token de
  maintainers (status:, counsel_reviewed, MAINTAINER) debe llegar al consumidor.
delivery_line: |
  La fila «Medio de entrega de esta constancia» es CONDICIONAL.
  Mientras el envío esté stubbeado: OMITIR la fila por completo.
  El consumidor NUNCA debe ver el texto «Pendiente de envío» en la constancia
  que recibe (ese valor, si se usa, queda solo en registros internos o previews).
  Cuando hay canal real (p. ej. correo cableado): incluir la fila y renderizar
    {{ChannelLabel}} a {{MaskedEmail}}
  Ejemplo: ChannelLabel = "Correo electrónico", MaskedEmail = "m***@ejemplo.com".
  Placeholders planos (sin anidamiento): {{ChannelLabel}} y {{MaskedEmail}} son
  tokens independientes; no embeber un {{…}} dentro del valor de otro.
kind_blocks: |
  Usar los bloques {{#if KindIsBaja}} / {{#if KindIsArrepentimiento}} (o el
  equivalente del motor de plantillas) para el párrafo de efecto. No mezclar
  ambas redacciones en el mismo envío.
placeholders:
  - "{{Kind}} — Baja o Arrepentimiento (etiqueta visible)"
  - "{{KindIsBaja}} / {{KindIsArrepentimiento}} — banderas booleanas para bloques"
  - "{{TramiteId}} — código de identificación del trámite"
  - "{{StoreName}} — nombre de la tienda"
  - "{{RequestedAt}} — dd/MM/yyyy HH:mm, hora Argentina (America/Argentina/Buenos_Aires)"
  - "{{IssuedAt}} — fecha y hora de emisión de esta constancia, dd/MM/yyyy HH:mm ART (CreatedAt)"
  - "{{DecidedAt}} — dd/MM/yyyy HH:mm, hora Argentina"
  - "{{HasDeliveryChannel}} — true solo cuando hay canal real; si false, omitir la fila"
  - "{{ChannelLabel}} — etiqueta plana del canal (p. ej. Correo electrónico); omitir si stub"
  - "{{MaskedEmail}} — dirección enmascarada; omitir si stub; nunca anidar dentro de otro token"
---

# Constancia de {{Kind}}

Te enviamos esta constancia gratuita para dejar asentado tu trámite de **{{Kind}}**.

## Datos del trámite

| Campo | Valor |
|---|---|
| Tipo de trámite | {{Kind}} |
| Código de identificación | **{{TramiteId}}** |
| Tienda | {{StoreName}} |
| Pedido registrado | {{RequestedAt}} (hora Argentina) |
| Emisión de esta constancia | {{IssuedAt}} (hora Argentina) |
{{#if IsRefundDecided}}| Trámite efectivizado | {{EffectiveAt}} (hora Argentina) |
{{/if}}{{#if IsRefundPending}}| Trámite efectivizado | Pendiente de resolución |
{{/if}}{{#if HasDeliveryChannel}}| Medio de entrega de esta constancia | {{ChannelLabel}} a {{MaskedEmail}} |
{{/if}}

## Qué quedó registrado

{{#if KindIsBaja}}
Tu baja quedó registrada y tiene efecto desde **{{DecidedAt}}** (hora Argentina), bajo el código **{{TramiteId}}**.
{{/if}}
{{#if KindIsArrepentimientoRefundDecided}}
Tu arrepentimiento quedó registrado el **{{RequestedAt}}** (hora Argentina). La decisión sobre el reintegro quedó asentada el **{{DecidedAt}}** (hora Argentina), bajo el código **{{TramiteId}}**.
{{/if}}
{{#if KindIsArrepentimientoRefundPending}}
Tu arrepentimiento quedó registrado el **{{RequestedAt}}** (hora Argentina). La decisión sobre el reintegro todavía está pendiente. Cuando quede asentada, vas a poder consultarla en Mi suscripción con el código **{{TramiteId}}**.
{{/if}}

Conservá este código: te identifica ante nosotros si necesitás consultar el estado del trámite.

Esta constancia se emite **sin cargo**.

## Base normativa

Esta constancia se emite en los términos de la **Ley 24.240 art. 10 ter** (constancia fehaciente de la rescisión, sin cargo).

Cuando el trámite es de **Arrepentimiento**, también aplica el plazo de retracto del **Código Civil y Comercial art. 1110**.

La solicitud se canaliza por el botón habilitado al efecto, conforme a la **Disposición 954/2025 arts. 4 y 5** (etiqueta del botón, código de identificación del pedido y efectivización).

## Cómo seguir

Si tenés dudas sobre este trámite, ingresá a **Mi suscripción** con tu cuenta y mencioná el código **{{TramiteId}}**.

—
Arggon Stores  
Constancia automática · este mensaje no admite respuesta
