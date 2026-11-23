namespace ArggonStores.Application.Billing;





public sealed class PlatformMercadoPagoRequestException : Exception
{
    public PlatformMercadoPagoRequestException(string message, int? statusCode = null, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}





public sealed class PlatformMercadoPagoUpstreamException : Exception
{
    public PlatformMercadoPagoUpstreamException(
        string message,
        int? statusCode = null,
        bool rateLimited = false,
        Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
        RateLimited = rateLimited;
    }

    public int? StatusCode { get; }
    public bool RateLimited { get; }
}
