namespace ArggonStores.Application.Payments;


public sealed class MercadoPagoRateLimitedException : Exception
{
    public MercadoPagoRateLimitedException(string message, TimeSpan? retryAfter = null, int? statusCode = null)
        : base(message)
    {
        RetryAfter = retryAfter;
        StatusCode = statusCode;
    }

    public TimeSpan? RetryAfter { get; }
    public int? StatusCode { get; }
}
