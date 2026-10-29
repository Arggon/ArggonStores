# Legal (es-AR) — borradores

Documentos legales en español (tercera persona «El Comercio», como `/terms`).

| Documento | Archivo | Issue |
|---|---|---|
| Acuerdo con el Comercio | [acuerdo-con-el-comercio.md](acuerdo-con-el-comercio.md) | #744 |
| Anexo A — Encargado de tratamiento (Ley 25.326 art. 25) | [anexo-encargado-tratamiento.md](anexo-encargado-tratamiento.md) | #744 |

> Borradores sujetos a revisión de abogado. No vigentes en producción.
> Traducción: `docs/en/legal/`.

## Retención de aceptaciones (#1004 / #1009)

Las filas de `MerchantAgreementAcceptances` y los textos publicados en `MerchantAgreementDocuments` **no** entran en la depuración operativa a 90 días (#1003) ni en el borrado en cascada de la tienda. Se conservan hasta **5 años después de que termine la relación comercial** (provisional — CCyC art. 2560; **abogado debe confirmar**), y luego se destruyen con un proceso auditado. IP y User-Agent se guardan solo como evidencia de aceptación (Ley 25.326 art. 6) — la política de privacidad debe mencionarlo (TODO Legal).
