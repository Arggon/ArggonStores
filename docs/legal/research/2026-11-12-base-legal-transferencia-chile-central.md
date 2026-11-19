# Base legal de la transferencia internacional a Chile Central (investigación web)

**Fecha de investigación:** 2026-11-12 (America/Buenos_Aires). **Alcance:** ADR-0013 — la base de
producción pasa a Chile Central; la aplicación/contenedores, logs y ACR siguen en Brazil South.
**Estado:** investigación técnica **preliminar, no es asesoramiento jurídico**. La revisión de un
abogado queda pendiente y presupuestada para cuando el proyecto lo permita
(`task-legal-lawyer-review`). El product owner aceptó continuar con esta base provisoria.

## 1. Qué se transfiere y quién es quién

| Rol | Quién | Nota |
|---|---|---|
| Titular de los datos | clientes finales / comercios (personas humanas o ideales) | Inventario: `docs/en/legal/personal-data-inventory.md` |
| Responsable del tratamiento | cada Comercio (Merchant) | Anexo A / DPA entre el Comercio y ArggonStores |
| Encargado del tratamiento | ArggonStores | Ley 25.326 art. 25; Anexo A |
| Subencargado | Microsoft (Azure) | PostgreSQL en **Chile Central**; app/logs en **Brazil South** |

Datos afectados: cuentas de comercio, clientes del comercio (nombre, email, teléfono, dirección),
ventas/carritos/pedidos, datos de facturación del comercio. **Beta:** no hay usuarios legales ni
pagos reales todavía; igual aplican los principios de la Ley 25.326.

## 2. Marco argentino aplicable (fuentes primarias consultadas)

1. **Ley 25.326** (B.O. 2000; texto InfoLeg): art. **12** prohíbe la transferencia a países u
   organismos que no proporcionen niveles de protección adecuados, con excepciones tasadas
   (colaboración judicial, datos médicos, transferencias bancarias/bursátiles, tratados,
   cooperación entre organismos de inteligencia). Art. **9** (seguridad), art. **10**
   (confidencialidad), art. **21 y 24** (inscripción obligatoria de bases privadas en el Registro
   Nacional de Bases de Datos), art. **25** (servicios de tratamiento por cuenta de terceros: uso
   limitado al contrato, no cesión, destrucción al finalizar salvo autorización), arts. 13–16
   (derechos de acceso/rectificación/supresión), art. **31** (sanciones: apercibimiento,
   suspensión, multa de $1.000 a $100.000, clausura/cancelación) y art. 32 (tipos penales, CP arts.
   117 bis y 157 bis).
2. **Disposición DNPDP 60-E/2016** (texto actualizado): aprueba las cláusulas contractuales tipo
   para transferencias internacionales (Anexo I cesión, **Anexo II prestación de servicios**) y fija
   en su art. 3 (sustituido por **Res. AAIP 34/2019**) el listado de países adecuados: UE/EEE,
   Reino Unido, Suiza, Guernsey, Jersey, Isla de Man, Islas Feroe, Canadá (sector privado),
   Andorra, Nueva Zelanda, Uruguay e Israel (datos automatizados). **Brasil y Chile no están en la
   lista.** Si se usa un contrato distinto al modelo, debe presentarse a la AAIP dentro de los 30
   días corridos de su firma.
3. **Resolución AAIP 198/2023** (B.O. 18/10/2023): incorpora las **Cláusulas Contractuales Modelo
   de la Red Iberoamericana de Protección de Datos (RIPD)**, con dos modelos: responsable→responsable
   y **responsable→encargado**. Son compatibles con la Disp. 60/2016 y son la alternativa prevista
   para transferencias a países sin adecuación.
4. **AAIP — Transferencias internacionales** (página oficial): confirma que a países no adecuados se
   puede transferir (i) al amparo de las excepciones del art. 12, (ii) con **consentimiento expreso
   del titular**, (iii) con cláusulas contractuales modelo (Disp. 60/2016 o Res. 198/2023), o (iv)
   con normas corporativas vinculantes; los contratos que se apartan de los modelos se aprueban por
   la AAIP dentro de los 30 días.
5. **AAIP — Registro Nacional de Bases de Datos Personales**: la inscripción/actualización es un
   trámite ante la AAIP (índice de trámites oficial). La obligación surge de los arts. 21/24 de la
   Ley 25.326 para bases privadas que no sean de uso exclusivamente personal.

> **Reforma en curso (2026):** hay proyectos de nueva ley de protección de datos en el Congreso
> (Cámara de Diputados/Senado, 2026; fuentes secundarias: Beccar Varela, exp. 601/26). No es ley
> vigente; monitorear porque podría cambiar el régimen de transferencias y crear autoridad/registro
> con nuevas obligaciones.

## 3. Análisis aplicado a ArggonStores

- **La transferencia existe y es a países no adecuados.** ArggonStores (Argentina) instruye a
  Microsoft a tratar datos en **Chile Central** (DB) y **Brazil South** (app/logs). Ninguno de los
  dos está en el listado de adecuación, así que el art. 12 exige un instrumento.
- **Instrumento recomendado:** contrato con Microsoft bajo **Disp. 60/2016 Anexo II** (prestación de
  servicios) o **Res. 198/2023 modelo responsable→encargado (RIPD)**, incorporado al DPA de
  Microsoft. Es la vía más robusta y no depende del consentimiento del titular para infraestructura.
  Microsoft ya ofrece un DPA con cláusulas estándar (SCC UE); hay que **verificar el mapeo** y
  agregar/ejecutar el modelo AAIP (o presentar el contrato a la AAIP en 30 días si difiere).
  El **consentimiento expreso** del titular (AAIP) es una alternativa subsidiaria, no la preferida
  para un cambio de infraestructura.
- **Anexo A (DPA) ya publicado** como draft-3 (`2026-11-12-draft-3`): lista las regiones y mantiene
  las cláusulas de subencargado; el Comercio (responsable) autoriza la ruta por el DPA. La
  obligación de instrumentar la transferencia sigue siendo de ArggonStores como exportador.
- **Registro:** evaluar la inscripción de la base en el RNBDP (arts. 21/24). No consta registro
  hecho; es una acción pendiente, no bloqueante para beta pero sí para producción con usuarios
  legales.
- **Seguridad y confidencialidad:** art. 9/10 — ya cubiertos por el diseño (Entra-only, cifrado en
  tránsito, key vault, backups); documentar en el runbook de incidentes.
- **Beta:** informar a los testers (aviso de consentimiento y derechos ya actualizado), minimizar
  datos y no usar la beta como excusa para omitir el instrumento con Microsoft.
- **Chile:** el proveedor (Microsoft) trata datos en territorio chileno; además de la ley argentina,
  hay que verificar el contrato de subencargado frente a la **Ley 21.719** chilena (entrada en
  vigor prevista para 2026-12-01 según fuentes secundarias; **verificar con abogado**). La
  obligación principal sigue siendo argentina (exportador), pero el DPA con Microsoft debe cubrir
  seguridad, subencargados, notificación de incidentes y devolución/destrucción también para Chile.

## 4. Acciones (priorizadas)

- [ ] **P0** Ejecutar/incorporar el instrumento AAIP (Disp. 60/2016 Anexo II o Res. 198/2023
      responsable→encargado) al contrato con Microsoft para Chile Central + Brazil South.
- [ ] **P0** Verificar el DPA de Microsoft vigente y archivar la evidencia (fecha, versión, URL).
- [ ] **P1** Evaluar e iniciar la inscripción en el RNBDP de las bases con datos personales.
- [ ] **P1** Actualizar el runbook de incidentes con el deber de seguridad/confidencialidad (arts.
      9/10) y el contacto del subencargado.
- [ ] **P1** Revisar la política de privacidad `/privacy` y el aviso para testers con la nueva región
      (textos ya actualizados; verificar que la página pública los sirva).
- [ ] **P2** Monitorear la reforma argentina 2026 y la entrada en vigor de la Ley 21.719 (Chile).
- [ ] **P2 (bloqueante para producción con usuarios legales)** Revisión de abogado
      (`task-legal-lawyer-review`), incluida la confirmación de la vía elegida y del registro.

## 5. Fuentes consultadas (2026-11-12)

| # | Fuente | URL | Uso |
|---|---|---|---|
| 1 | Ley 25.326 — InfoLeg | https://servicios.infoleg.gob.ar/infolegInternet/anexos/60000-64999/64790/norma.htm | arts. 9, 10, 12, 21, 24, 25, 31, 32 |
| 2 | Disposición 60-E/2016 — Argentina.gob.ar (texto actualizado) | https://www.argentina.gob.ar/normativa/nacional/disposici%EF%BF%BD%EF%BF%BDn-60-2016-267922/actualizacion | cláusulas tipo + listado de adecuación (art. 3) + 30 días |
| 3 | Resolución AAIP 198/2023 — Argentina.gob.ar | https://www.argentina.gob.ar/normativa/nacional/resoluci%C3%B3n-198-2023-391538/texto | cláusulas RIPD responsable→encargado |
| 4 | AAIP — Transferencias internacionales | https://www.argentina.gob.ar/transferencias-internacionales | mecanismos, consentimiento expreso, adecuación |
| 5 | AAIP — Trámites RNBDP | https://www.argentina.gob.ar/aaip/datospersonales/tramites | inscripción/actualización de bases |
| 6 | Proyecto de reforma 2026 (secundaria) | https://beccarvarela.com/novedades/nuevo-proyecto-de-ley-de-proteccion-de-datos-personales/ | reforma en trámite, no vigente |
| 7 | Chile — entrada en vigor Ley 21.719 (secundaria, verificar) | https://master.d1gbk9l3fmk3lt.amplifyapp.com/news/a/d-a-de-la-pdp-en-chile-estamos-preparados-para-la-entrada-en-vigor-de-la-normativa | fecha objetivo 2026-12-01 |

**Limitaciones:** fuentes secundarias marcadas como tales no fueron validadas contra el texto
oficial; la interpretación de la AAIP sobre el consentimiento expreso y la suficiencia de las
cláusulas estándar de Microsoft requiere confirmación profesional. Esta investigación no sustituye
la revisión de un abogado.
