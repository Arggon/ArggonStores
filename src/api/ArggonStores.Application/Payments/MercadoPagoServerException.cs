namespace ArggonStores.Application.Payments;


public sealed class MercadoPagoServerException : Exception
{
    public MercadoPagoServerException(string message, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
