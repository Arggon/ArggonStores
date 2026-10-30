namespace ArggonStores.Application.Payments;

/// <summary>Mercado Pago returned an HTTP 5xx (or equivalent server failure).</summary>
public sealed class MercadoPagoServerException : Exception
{
    public MercadoPagoServerException(string message, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
