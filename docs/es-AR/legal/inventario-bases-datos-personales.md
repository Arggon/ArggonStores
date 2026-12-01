# Inventario de bases / tablas con datos personales (Ley 25.326) (borrador)

> **Borrador — no vigente en producción.** Inventario técnico para la inscripción AAIP (#741) y el deber de información (art. 6). Sujeto a revisión de abogado. No sustituye la declaración jurada ante la AAIP.
>
> Versión de borrador: `2026-10-28-draft-741`. Última actualización: 13/11/2026 (America/Buenos_Aires).
>
> Fuente: modelo EF Core `PosDbContext` + entidades en `src/api/ArggonStores.Domain/Entities/` y snapshot `PosDbContextModelSnapshot.cs` en `dev` @ este PR. Alojamientos: ver §Ubicación.

**Esto no constituye asesoramiento legal.** El n.º de inscripción AAIP y el titular del CUIT siguen **TODO (#741 / #739)**.

---

## Ubicación del almacenamiento

| Recurso | Evidencia en repo | Región / nota |
|---|---|---|
| PostgreSQL Flexible Server (única BD de aplicación) | `PosDbContext`; [`docs/runbooks/postgres-chile-migration.md`](../../runbooks/postgres-chile-migration.md); `infra/postgres-chile/main.bicep` | **Chile Central** (`ArggonStoresProd`, ADR-0013). Chile **no** está en la lista argentina de países con nivel adecuado → transferencia internacional (art. 12), misma mecánica que antes (la aplicación/contenedores siguen en Brazil South). |
| Azure Container Apps (API) + Azure Static Web Apps (Web / POS) | Sitios públicos: **https://api.arggonstores.com** (API pública, Azure Container Apps) y **https://arggonstores.com** (tienda / POS, Azure Static Web Apps). Detalle técnico: el hostname interno de la API es `*.brazilsouth.azurecontainerapps.io`. | Brazil South (API / contenedores) |
| Backup geo-redundante Postgres | Política #940 / `prod-deploy-strategy.md` | **Deshabilitado** («geo-redundant backup off»). No hay geo-restore a South Central US. |
| Mercado Pago | OAuth / Checkout / preapproval; sin PAN/CVV en infra propia | Infraestructura de Mercado Pago (subencargado / destinatario) |
| Logs de ACS Email → Log Analytics (#1005, **aún no desplegado**; solo si `enableDiagnostics=true`) | `infra/email/acs-email.bicep`; `docs/runbooks/acs-email-setup.md` | Contiene **direcciones de email de destinatarios** + estado de entrega (`ACSEmailSendMailOperational`, `ACSEmailStatusUpdateOperational`). Región = la del workspace existente (**debe confirmarse que sea Brazil South, u otra región aprobada y documentada, antes de habilitar**). Retención: la del workspace, objetivo **30 días** (**TODO:** confirmar antes de habilitar). Acceso: solo administradores de plataforma (Log Analytics Reader en el workspace / RG); sin acceso de la app ni del Comercio. ACS (Microsoft) pasa a ser subencargado (DPA §A.6). |

**TODO (infra):** confirmar si logs de Application Insights / Log Analytics u otros sinks de Azure retienen PII fuera de Brazil South.

---

## Cómo leer la tabla

- **Rol ArggonStores:** *Responsable* (bases propias) o *Encargado* (datos del Comercio bajo el [Anexo A / DPA](anexo-encargado-tratamiento.md), #744 / PR #998).
- **Base jurídica (provisional):** pendiente de abogado; se anota la hipótesis operativa alineada a Terms/Privacy.
- **Conservación:** lo documentado en `/privacy` y `/terms` (PR #987+) o **TODO** si el código no implementa el borrado.

---

## Inventario (tablas con datos personales o identificadores ligados)

| Tabla EF | Campos personales / sensibles (código) | Titular | Rol ArggonStores | Finalidad | Base jurídica (provisional) | Conservación | Notas |
|---|---|---|---|---|---|---|---|
| `Customers` | `Email`, `FullName`, `Phone?`, `PasswordHash`, tokens de reset | Comprador marketplace | **Responsable** | Cuenta de comprador, login, pedidos asociados | Contrato / prestación del servicio (hipótesis) | Mientras la cuenta esté activa + plazos de pedido/reclamo/ley (`/privacy` §5); **TODO (eng):** no hay job de borrado de cuenta (#742) | Marketplace `Customer`, no cliente POS |
| `CustomerAddresses` | `Label`, `Line1`, `Line2?`, `City`, `StateOrProvince`, `PostalCode?` | Comprador marketplace | **Responsable** | Direcciones de entrega de la cuenta | Idem | Idem cuenta | Ligado a `CustomerId` |
| `EcommerceCarts` | `CustomerEmail?`, `CustomerId?` | Comprador / invitado | **Responsable** (carrito marketplace) | Carrito previo al checkout | Idem | **TODO:** retención de carritos abandonados no documentada en código | Puede existir sin cuenta |
| `EcommerceOrders` | `CustomerName`, `CustomerEmail`, `CustomerPhone?`, domicilio de envío (`ShippingAddressLine1/2`, `City`, `StateOrProvince`, `PostalCode?`), `Notes?`, `CustomerId?`, `OrderToken?` | Comprador del storefront del Comercio | **Encargado** (pedido de tienda) | Cumplir pedido online de la tienda | Instrucciones del Comercio (art. 25) + Terms | Operativa del Comercio: 90 días post-suspensión (política); export Comercio disponible (#1002 / #1023); job de purge operativo a 90 días (#1003) **presente** (`OperationalPurgeEnabled=false`, dry-run true por defecto) | `StoreId` aísla por tienda |
| `EcommerceOrderItems` | `ProductName` (no PII de persona) | — | — | Detalle de pedido | — | Con el pedido | Sin datos de persona humana |
| `PaymentTransactions` | `StoreId` (requerido, ADR-0008 S4 / #1036), `Provider`, `ProviderReference?`, `ProviderPaymentId?`, `Amount`, estados; **sin PAN/CVV** | Relacionados al pedido / tienda | **Encargado** / metadatos de pago | Cobro vía Mercado Pago | Instrucciones + obligación de traza de pago | Con el pedido / archivo fiscal plataforma cuando aplique | Entidad en `EcommerceOrder.cs` (`PaymentTransaction`) |
| `StoreCustomers` | `FullName`, `DocumentNumber?`, `Email?`, `Phone?`, `Notes?` | Cliente del Comercio (POS / lista) | **Encargado** | CRM / ventas POS del Comercio | Instrucciones del Comercio (art. 25) | Idem operativa Comercio | Alta por el Comercio |
| `Sales` | `CustomerName?`, `CustomerDocument?`, `CustomerId?` (→ StoreCustomer), `CashierName?`, `CashierId?` | Cliente del Comercio; cajero (staff) | **Encargado** (cliente); staff = cuenta tienda | Ticket / asociación venta–cliente | Instrucciones / prestación | Idem operativa + posibles deberes fiscales del Comercio (**TODO abogado** §DPA A.8.3) | |
| `Users` | `Username`, `FullName`, `PasswordHash`, `Role` (Cashier/Manager), `StoreId?` | Personal de tienda (staff) | **Responsable** (cuenta de acceso a la Plataforma) | Autenticación Manager/POS | Contrato / prestación SaaS | Mientras la cuenta esté activa; **TODO:** política de baja de usuarios de tienda | No hay rol PlatformAdmin en el enum `UserRole` actual |
| `MerchantAgreementAcceptances` | `UserId`, `StoreId`, `IpAddress?`, `UserAgent?`, `DocumentType`, `DocumentVersion`, `DocumentSha256`, `Locale`, `AcceptedByRole`, `CheckboxLabelVersion`, `CheckboxStartedUnticked`, `AcceptedAtUtc` | Personal de tienda (aceptante) | **Responsable** | Evidencia de click-wrap del Acuerdo del Comercio (Terms) / DPA (#1004) | Contrato SaaS / evidencia de consentimiento (hipótesis) | Excluida del purge operativo a 90 días (#1003); conservar ~5 años tras fin de la relación comercial (**TODO abogado**; CCyC art. 2560 provisional) | Solo append; `CheckboxStartedUnticked` siempre true al crear (UI inicia destildada); `IpAddress` se limita por longitud (64 caracteres), sin enmascarar octetos; compañera `MerchantAgreementDocuments` es catálogo de textos publicados (sin PII de persona humana) |
| `RefreshTokens` | `TokenHash`, `UserId?` / `CustomerId?`, `DeviceFingerprint?` | Staff o comprador | **Responsable** | Sesión / refresh | Prestación del servicio | Hasta expiración / revocación | Huella de dispositivo = identificador |
| `Stores` | `Name`, `Address`, `Phone?`, `Email?`, `Cuit?`, `LegalName?`, geo `Latitude/Longitude?`, `Subdomain` | Comercio (persona humana/jurídica titular) | **Responsable** (relación SaaS) | Alta de tienda, storefront, facturación de suscripción | Contrato SaaS | 90 días post-suspensión operativa + archivo fiscal 10 años (Factura C plataforma) | CUIT del Comercio lo carga El Comercio |
| `StoreSettings` | `MercadoPagoSellerEmail?`, tokens MP cifrados, `MercadoPagoUserId?`, `MercadoPagoCollectorId?` | Comercio / vendedor MP | **Responsable** (credenciales de integración) | Cobros del Comercio vía MP | Contrato + instrucción | Con la tienda | Secretos cifrados; email de vendedor MP es PII/contacto |
| `StoreSubscriptions` | `MpPayerId?`, `MpCardIdLast4?`, `MpPreapprovalId?`, estados de acceso | Comercio (pagador suscripción) | **Responsable** | Suscripción SaaS | Contrato | Con la suscripción + archivo fiscal | Last4 de tarjeta (no PAN completo) |
| `StoreSubscriptionEvents` | Eventos ligados a `StoreId` / suscripción | Comercio | **Responsable** | Auditoría de suscripción | Contrato / deber de traza | **TODO:** retención de eventos no fijada en código | |
| `SubscriptionCancellationRequests` | `Note?` (texto libre Manager ≤500), `RequestedByUserId?`, `TramiteId`, `StoreId` | Manager del comercio | **Responsable** | Acuse Disp. 954/2025 art. 5 / log de baja-arrepentimiento (#745) | Contrato / deber legal (hipótesis) | **Excluida del purge operativo de 90 días** (#745 B2 / Legal); destrucción solo por ruta auditada de retención larga junto con la constancia | Nunca loguear `Note`; nunca copiar `Note` al `ContentBody` de la constancia; UI admin futura debe HTML-encode al mostrar |
| `SubscriptionConstancias` | `TramiteId`, `StoreId`, `ContentBody` (solo salida de plantilla), `Kind`, canal/estado, `DecidedAt`, `EffectiveAt`, `RetainUntil`, `LegalHold` | Manager del comercio (vía baja) — el contacto del consumidor es `RequestedByUserId` del pedido de baja ligado | **Responsable** | Constancia fehaciente Ley 24.240 art. 10 ter (#745 B2) | Deber legal (hipótesis) | **RetainUntil** = ART(`CreatedAt`)+5 años; solo puede moverse más tarde a GREATEST con FYE fiscal +10 años; **LegalHold** bloquea destrucción; **excluida del purge operativo de 90 días** | Hechos de entrega → #1180 SubscriptionConstanciaDeliveries (#1005 + counsel); `ContentBody` solo plantilla controlada — nunca el `Note` del Manager; no inventar prosa legal en logs; contacto enmascarado al cablear entrega |
| `SubscriptionConstanciaDeliveries` | `ConstanciaId`, `StoreId`, `Channel`, `Outcome`, `MessageType`, `OccurredAt`, `EmailSendRecordId` opcional | Resultados de entrega append-only (acuse / constancia); sin email en claro | Billing / ACS | Retención alineada a la constancia; solo SELECT/INSERT |
| `EmailSendRecords` | `StoreId`, `IdempotencyKey`, `MessageType`, `MaskedTo`, `Status`, `ProviderMessageId`, `ErrorCode` | Solo destinatario enmascarado — nunca cuerpo ni email en claro | Ledger de envíos ACS (#1005b) | Operacional; app role sin DELETE/TRUNCATE |
| `SubscriptionCharges` | `AmountArs`, `ProviderPaymentId?`, `StoreId` | Comercio | **Responsable** | Cobros de cuota | Contrato / fiscal | Archivo fiscal 10 años (política) | |
| `SubscriptionInvoiceHooks` | `AuthorizedPaymentId`, montos, `StoreId` | Comercio | **Responsable** | Enganche a Factura C plataforma | Obligación fiscal (hipótesis) | Archivo fiscal 10 años | Emisión ARCA plataforma aún en curso (#739+) |
| `PlatformSubscriptionInvoices` / `PlatformSubscriptionCreditNotes` | `DocNro` (CUIT/DNI receptor), `ReceiverName?`, `ReceiverIvaCondition?`, XML fiscal (`Arca*Xml`, `LastConsultResponseXml`), CAE | Comercio (receptor de Factura C / NC plataforma) | **Responsable** | Factura C / NC plataforma (**ARCA** destinatario) | Ley 25.326 art. 5 inc. 2 b) (obligación legal) + fiscal (Ley 11.683 / RG ARCA) | FYE+10a (CCyC 328, Ley 11.683 art. 56, Dec. 1397/79 art. 48) | Tenant-scoped; XML sanitizado antes de guardar (quitar Token/Sign WSAA; `DtdProcessing.Prohibit`); nunca exponer XML en APIs de tenant |
| `PlatformSubscriptionInvoiceAttempts` | XML de intento (incluye CUIT/DNI y nombre del receptor en el body SOAP), `ReasonCode`, `AttemptedCbteNro`, `AttemptKey`, `StoreId`, `RetainUntil`, `LegalHold` | Comercio (factura vinculada) | **Responsable** | Auditoría append-only de emisión/consulta ARCA (#974 M1); **ARCA** es destinatario del tráfico WSFE | Ley 25.326 art. 5 inc. 2 b) + fiscal (Ley 11.683 / RG ARCA) | FYE+10a (CCyC 328, Ley 11.683 art. 56, Dec. 1397/79 art. 48); intentos never-reached quedan 10a con la factura Rejected como traza de numeración | Solo SELECT/INSERT; excluida del purge operativo a 90 días; purge largo solo DEFINER (flags off); Token/Sign strip + parseo XXE-safe antes de guardar |
| `PlatformSubscriptionCreditNoteAttempts` | XML de intento (incluye CUIT/DNI y nombre del receptor en el body SOAP), `ReasonCode`, `AttemptedCbteNro`, `AttemptKey`, `StoreId`, `RetainUntil`, `LegalHold` | Comercio (nota de crédito vinculada) | **Responsable** | Auditoría append-only de emisión/consulta ARCA para NC (#974 M6c); **ARCA** es destinatario del tráfico WSFE | Ley 25.326 art. 5 inc. 2 b) + fiscal (Ley 11.683 / RG ARCA) | FYE+10a (CCyC 328, Ley 11.683 art. 56, Dec. 1397/79 art. 48); intentos never-reached quedan 10a con la NC Rejected como traza de numeración | Solo SELECT/INSERT; excluida del purge operativo a 90 días; purge largo solo DEFINER (flags off); Token/Sign strip + parseo XXE-safe antes de guardar |
| `MercadoPagoOAuthStates` | `StoreId`, `UserId`, hashes de ticket/state | Staff que autoriza MP | **Responsable** | Flujo OAuth MP | Prestación | TTL corto (`ExpiresAt`) | |
| `WebhookEvents` | `RawPayload` (JSON del proveedor; **puede incluir PII** de pagador/pedido), `StoreId?` | Variable | **Responsable** / **Encargado** según evento | Inbox de webhooks MP | Prestación / seguridad | **TODO (sorpresa):** retención de `RawPayload` no documentada; puede conservar PII más allá de la política de pedidos | Revisar purga |
| `CashShifts` / `CashTransactions` | `CashierId`, aprobadores, notas | Staff | **Responsable** | Caja POS | Prestación | Con la tienda | Sin DNI del cajero aparte de `Users` |
| `OrderAttentionHistory` | `resolvedBy` (user id), motivos | Staff / ops | **Responsable** | Atención de pedidos pagos | Prestación / seguridad | **KEEP** frente al purge operativo a 90 días (#1003 / #1087); retención larga diferida | |

Tablas de catálogo (`Products`, `Categories`, `StoreProducts`, inventarios, precios) **no** se listan como bases de datos personales salvo que un campo libre contenga PII (**TODO producto:** revisar notas libres).

---

## Bases propias vs bases del Comercio (inscripción AAIP)

| Base (agrupación sugerida para TAD) | Quién inscribe (provisional) | Fuente |
|---|---|---|
| Cuentas de comprador marketplace + direcciones + sesiones | ArggonStores como **responsable** | Comment #741 / `06-741-aaip-registro.md` |
| Cuentas de personal de tienda + tienda + suscripción / facturación SaaS | ArggonStores como **responsable** | Idem |
| Clientes POS (`StoreCustomers`), pedidos storefront y ventas del Comercio | **El Comercio** como responsable; ArggonStores **encargado** (DPA) | art. 25; #744 |
| ¿Debe el encargado declararse también? | **TODO (abogado)** | Preguntas en comment del issue |

---

## Medidas de seguridad (referencia Res. AAIP 47/2018)

Catálogo **recomendado** (no sustituto del art. 9). Estado honesto en el [Anexo A §A.5](anexo-encargado-tratamiento.md) y ADR-0008 (**Accepted**). **TODO (seguridad):** paquete de evidencias para la declaración AAIP.

---

## Sorpresas / gaps de ingeniería (no bloquean este borrador)

1. Exportación del Comercio disponible (#1002 / [#1023](https://github.com/Arggon/ArggonStores/pull/1023)); seguimientos streaming [#1025](https://github.com/Arggon/ArggonStores/issues/1025) e índices [#1029](https://github.com/Arggon/ArggonStores/issues/1029).
2. Job de purge operativo a 90 días (#1003) **presente** (`OperationalPurgeService`); deshabilitado por defecto (`OperationalPurgeEnabled=false`, dry-run true). Acceptances excluidas del purge.
3. Persistencia de aceptación Terms/DPA **implementada** (#1004 / `MerchantAgreementAcceptances`; migración `AddMerchantAgreementAcceptance`).
4. No hay proveedor de email transaccional verificado (#1005) — avisos ARCO/borrado dependen de él.
5. `WebhookEvents.RawPayload` puede retener PII sin política de purga.
6. Export/delete de comprador marketplace incompleto (#742).
7. N.º AAIP y titular CUIT: **TODO (#741 / #739)**.

---

## Preguntas abiertas para el profesional

1. Agrupación exacta de “bases” a declarar en TAD (¿una por dominio funcional o una sola base “ArggonStores”?).
2. Base jurídica campo a campo (art. 5–6) para teléfono opcional, notas y huella de dispositivo.
3. Si el encargado debe figurar en el Registro además del responsable Comercio.
4. **TODO abogado (owner Legal, #1072):** confirmar retención de `MerchantAgreementAcceptances` (~5 años tras fin de la relación comercial; CCyC art. 2560 provisional) antes de confiar en producción.
5. **TODO abogado (owner Legal, #1072):** confirmar base jurídica de Acceptances (el inventario aún marca “contrato SaaS / evidencia de consentimiento” como hipótesis) antes de confiar en producción.
