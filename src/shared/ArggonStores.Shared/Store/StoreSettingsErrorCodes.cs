namespace ArggonStores.Shared.Store;

/// <summary>
/// Stable error codes for store-settings validation, shared between the API
/// (ProblemDetails "code" extension) and the Blazor settings panel.
/// </summary>
public static class StoreSettingsErrorCodes
{
    /// <summary>Card payments were switched from off to on but the store has no linked Mercado Pago account.</summary>
    public const string MercadoPagoNotLinked = "mercadopago-not-linked";

    /// <summary>User-facing (voseo) message for <see cref="MercadoPagoNotLinked"/>.</summary>
    public const string MercadoPagoNotLinkedMessage =
        "Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago o ingresá las credenciales a mano.";
}
