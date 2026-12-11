# Legal (es-AR) — borradores

Documentos legales en español (tercera persona «El Comercio» / neutro, como `/terms`).

| Documento | Archivo | Issue |
|---|---|---|
| Acuerdo con el Comercio | [acuerdo-con-el-comercio.md](acuerdo-con-el-comercio.md) | #744 |
| Anexo A — Encargado de tratamiento (Ley 25.326 art. 25) | [anexo-encargado-tratamiento.md](anexo-encargado-tratamiento.md) | #744 |
| Inventario de bases / tablas con datos personales | [inventario-bases-datos-personales.md](inventario-bases-datos-personales.md) | #741 |
| Aviso de consentimiento y derechos (arts. 14–16) | [aviso-consentimiento-y-derechos.md](aviso-consentimiento-y-derechos.md) | #741 |
| Transfer instrument assessment (MCA + DPA Argentina SCCs) | [2026-11-12-mca-dpa-argentina-transfer-instrument.md](../../legal/transfers/2026-11-12-mca-dpa-argentina-transfer-instrument.md) | Histórico (ADR-0013, retirado; hoy rige ADR-0019) |
| Investigación legal (provisoria, no es asesoramiento) | [2026-11-12-base-legal-transferencia-chile-central.md](../../legal/research/2026-11-12-base-legal-transferencia-chile-central.md) | Histórico (ADR-0013, retirado; hoy rige ADR-0019) |

> Borradores sujetos a revisión de abogado. No vigentes en producción.
> Traducción: `docs/en/legal/`.
> Página pública relacionada: `/privacy` (AAIP + transferencia al alojamiento en Brasil).

## Retención de aceptaciones (#1004 / #1009)

Las filas de `MerchantAgreementAcceptances` y los textos publicados en `MerchantAgreementDocuments` **no** entran en la depuración operativa a 90 días (#1003) ni en el borrado en cascada de la tienda. Se conservan hasta **5 años después de que termine la relación comercial** (provisional — CCyC art. 2560; **abogado debe confirmar**), y luego se destruyen con un proceso auditado. IP y User-Agent se guardan solo como evidencia de aceptación (Ley 25.326 art. 6) — `/privacy` lo menciona en la sección de conservación (plazo provisional; abogado debe confirmar).
