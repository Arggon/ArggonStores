namespace ArggonStores.Shared.Store;

/// <summary>
/// Stable error codes for store-settings validation, shared between the API
/// (ProblemDetails "code" extension) and the Blazor settings panel.
/// </summary>
public static class StoreSettingsErrorCodes
{
    /// <summary>Card payments were switched on but the store has no linked Mercado Pago account.</summary>
    public const string MercadoPagoNotLinked = "mercadopago-not-linked";

    /// <summary>User-facing (voseo) message for <see cref="MercadoPagoNotLinked"/>.</summary>
    public const string MercadoPagoNotLinkedMessage =
        "Para aceptar tarjeta, primero vinculá tu cuenta de Mercado Pago con \"Conectar cuenta Mercado Pago\" o ingresá las credenciales manualmente.";
}
