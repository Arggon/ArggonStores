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
channel_placeholder: |
  Mientras el envío esté stubbeado, {{Channel}} se renderiza exactamente como:
    Pendiente de envío
  Cuando el correo transaccional esté cableado, {{Channel}} se renderiza como:
    Correo electrónico a {{maskedEmail}}
  ({{maskedEmail}} = dirección de la cuenta enmascarada, p. ej. m***@ejemplo.com).
placeholders:
  - "{{Kind}} — Baja o Arrepentimiento"
  - "{{TramiteId}} — código de identificación del trámite"
  - "{{StoreName}} — nombre de la tienda"
  - "{{RequestedAt}} — dd/MM/yyyy HH:mm, hora Argentina (America/Argentina/Buenos_Aires)"
  - "{{DecidedAt}} — dd/MM/yyyy HH:mm, hora Argentina"
  - "{{Channel}} — ver channel_placeholder"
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
| Trámite efectivizado | {{DecidedAt}} (hora Argentina) |
| Medio de entrega de esta constancia | {{Channel}} |

## Qué quedó registrado

Confirmamos que recibimos tu pedido de **{{Kind}}** y que el trámite quedó iniciado bajo el código **{{TramiteId}}**.

Conservá este código: te identifica ante nosotros si necesitás consultar el estado del trámite.

Esta constancia se emite **sin cargo**.

## Base normativa

Esta constancia se emite en los términos de la **Ley 24.240 art. 10 ter** (constancia fehaciente de la rescisión, sin cargo).

Cuando el trámite es de **Arrepentimiento**, también aplica el plazo de retracto del **Código Civil y Comercial art. 1110**.

La solicitud se canaliza por el botón habilitado al efecto, conforme a la **Disposición 954/2025 arts. 4 y 5** (etiqueta del botón, código de identificación del pedido y efectivización).

## Cómo seguir

Si tenés dudas sobre este trámite, respondé a este mensaje o ingresá a **Mi suscripción** con tu cuenta. Mencioná el código **{{TramiteId}}**.

—
Arggon Stores  
Constancia automática · no responde a este pie
