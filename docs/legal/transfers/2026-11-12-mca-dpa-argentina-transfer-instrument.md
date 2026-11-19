# Instrumento de transferencia AR→Microsoft: MCA + DPA Argentina (evaluación)

**Fecha:** 2026-11-12. **Alcance:** ADR-0013 (PostgreSQL en Chile Central; app/logs en Brazil
South). **Estado:** evaluación técnica preliminar, **no es asesoramiento jurídico**; revisión de
abogado diferida (`task-legal-lawyer-review`).

## Pregunta

El runbook de migración exige un instrumento para la transferencia internacional del art. 12 de la
Ley 25.326 (Brasil y Chile no están en el listado de adecuación de la Disp. 60-E/2016 art. 3 /
Res. AAIP 34/2019). ¿Hace falta firmar un contrato nuevo con Microsoft o ya existe uno aplicable?

## Hallazgo

**Ya existe y aplica.** La suscripción `ArggonStores` está bajo un **Microsoft Customer Agreement**
(agreement type verificado con `az billing account list` el 2026-11-12:
`MicrosoftCustomerAgreement`). El **Microsoft Customer Agreement — Data Protection Addendum —
Argentina (Octubre 2019)** incluye, como Attachment 1, las **Standard Contractual Clauses for
Argentina** y dispone:

> "For the Online Services, all transfers of Customer Data processed by Microsoft and/or Microsoft's
> agents out of Argentina will be governed by the Standard Contractual Clauses for Argentina (the
> 'Argentina Standard Clauses'), attached to this Amendment as Attachment 1. For purposes of such
> transfers, the Data Processing Terms ... also include the Argentina Standard Clauses. This
> paragraph and the Attachment 1 herein shall be considered included in Section 4 ('Security,
> Privacy and Data Protection'), Subsection 4.(b) of the agreement."

Las cláusulas se otorgan "For the purposes of the Argentine Personal Data Protection Act 25,326
and its Regulatory Decree 1558/2001 for the transfer of personal data to processors established in
third countries which do not ensure an adequate level of data protection", con Customer como
**data exporter** y **Microsoft Corporation** como **data importer**, definiciones de
subprocesador, medidas de seguridad, tercero beneficiario (AAIP) y jurisdicción argentina.

## Por qué cubre ADR-0013

- Chile Central y Brazil South están **fuera de Argentina** → entran en "transfers ... out of
  Argentina".
- La cláusula aplica a **todos los Online Services** de Microsoft (Azure incluido) y a Microsoft
  y sus agentes/subprocesadores → cubre la base en Chile y los servicios de la app en Brasil.
- El **Customer** del MCA es ArggonStores (exportador de los datos que trata por cuenta de los
  Comercios); la cadena Comercio (responsable) → ArggonStores (encargado) → Microsoft
  (subencargado) queda alineada con el Anexo A/DPA draft-3 y con el art. 25 de la Ley 25.326.

## Acciones residuales (no bloquean el cutover; sí la operación con usuarios legales)

- [ ] **Archivar la evidencia** del acuerdo aplicable: en el portal de MCA → *Agreements*,
  descargar el Customer Agreement + DPA vigente con sus anexos Argentina; guardar fecha/versión.
- [ ] Verificar que la **versión vigente** del DPA incorporada por el MCA siga incluyendo las
  Argentina Standard Clauses; si Microsoft las hubiera movido/suprimido, ejecutar la Disp.
  60-E/2016 Anexo II o pedir la enmienda al account team.
- [ ] Evaluar la inscripción en el **RNBDP** (Ley 25.326 arts. 21/24) — ítem separado.
- [ ] Revisión de abogado (`task-legal-lawyer-review`), incluida la confirmación de esta vía.

## Fuentes

| Fuente | URL | Uso |
|---|---|---|
| Microsoft Customer Agreement — DPA Argentina (Oct 2019), copia pública | https://www.bechtle.com/dam/jcr:3844f3fe-7fb3-4af7-8d8f-4778a1e790f2/Microsoft%20Customer%20Agreement_DPA_Argentina_Oct2019_en-US.pdf | texto de la enmienda + Attachment 1 (SCC Argentina) |
| Microsoft — Products and Services DPA (índice oficial) | https://www.microsoft.com/licensing/docs/view/Microsoft-Products-and-Services-Data-Protection-Addendum-DPA | ubicar la versión del DPA del MCA |
| Ley 25.326 (InfoLeg) | https://servicios.infoleg.gob.ar/infolegInternet/anexos/60000-64999/64790/norma.htm | art. 12 y art. 25 |
| Disp. 60-E/2016 (AAIP) | https://www.argentina.gob.ar/normativa/nacional/disposici%EF%BF%BD%EF%BF%BDn-60-2016-267922/actualizacion | adecuación + Anexo II |

**Limitación:** la copia del DPA Argentina es un PDF público alojado por un tercero; su texto debe
contrastarse con la copia oficial del acuerdo en el portal de MCA antes de archivarla como evidencia.
