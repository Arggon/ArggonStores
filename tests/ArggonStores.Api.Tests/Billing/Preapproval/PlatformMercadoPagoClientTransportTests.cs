using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using MercadoPago.Error;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>
/// Unit coverage for <see cref="PlatformMercadoPagoClient.TryMapTransport"/>.
/// GET is the only wired caller in this PR. mercadopago-sdk 2.11.0 wraps HTTP-layer errors as
/// <see cref="MercadoPagoException"/> with an inner <see cref="HttpRequestException"/>
/// or <see cref="TaskCanceledException"/>. Those wrapped forms (and raw
/// belt-and-braces throws) must surface as <see cref="PlatformMercadoPagoUpstreamException"/>.
/// Caller cancellation must propagate and never be wrapped.
/// </summary>
public class PlatformMercadoPagoClientTransportTests
{
    [Fact]
    public void TryMapTransport_HttpRequestException_ReturnsTransportFault()
    {
        var ok = PlatformMercadoPagoClient.TryMapTransport(
            new HttpRequestException("connection reset"),
            CancellationToken.None,
            out var fault);

        Assert.True(ok);
        Assert.NotNull(fault);
        Assert.IsType<HttpRequestException>(fault.InnerException);
        Assert.False(fault.RateLimited);
        Assert.Null(fault.StatusCode);
    }

    [Fact]
    public void TryMapTransport_HttpClientTimeout_ReturnsTransportFault()
    {
        // HttpClient timeout → TaskCanceledException with a non-cancelled caller token.
        var ok = PlatformMercadoPagoClient.TryMapTransport(
            new TaskCanceledException("HTTP timeout"),
            CancellationToken.None,
            out var fault);

        Assert.True(ok);
        Assert.NotNull(fault);
        Assert.IsType<TaskCanceledException>(fault.InnerException);
        Assert.False(fault.RateLimited);
        Assert.Null(fault.StatusCode);
    }

    [Fact]
    public void TryMapTransport_CallerCancellation_ThrowsCancel()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = Assert.Throws<OperationCanceledException>(() =>
            PlatformMercadoPagoClient.TryMapTransport(
                new TaskCanceledException("canceled", innerException: null, cts.Token),
                cts.Token,
                out _));

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public void TryMapTransport_WrappedHttpRequestException_ReturnsTransportFault()
    {
        var ok = PlatformMercadoPagoClient.TryMapTransport(
            new MercadoPagoException(new HttpRequestException("connection reset")),
            CancellationToken.None,
            out var fault);

        Assert.True(ok);
        Assert.NotNull(fault);
        Assert.IsType<HttpRequestException>(fault.InnerException);
        Assert.False(fault.RateLimited);
        Assert.Null(fault.StatusCode);
    }

    [Fact]
    public void TryMapTransport_WrappedHttpClientTimeout_ReturnsTransportFault()
    {
        var ok = PlatformMercadoPagoClient.TryMapTransport(
            new MercadoPagoException(new TaskCanceledException("HTTP timeout")),
            CancellationToken.None,
            out var fault);

        Assert.True(ok);
        Assert.NotNull(fault);
        Assert.IsType<TaskCanceledException>(fault.InnerException);
        Assert.False(fault.RateLimited);
        Assert.Null(fault.StatusCode);
    }

    [Fact]
    public void TryMapTransport_WrappedCallerCancellation_ThrowsCancel()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var ex = Assert.Throws<OperationCanceledException>(() =>
            PlatformMercadoPagoClient.TryMapTransport(
                new MercadoPagoException(new TaskCanceledException("canceled", innerException: null, cts.Token)),
                cts.Token,
                out _));

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public void TryMapTransport_WrappedOtherInnerException_ReturnsFalse()
    {
        var inner = new InvalidOperationException("sdk-bug");
        var wrapped = new MercadoPagoException(inner);

        var ok = PlatformMercadoPagoClient.TryMapTransport(
            wrapped,
            CancellationToken.None,
            out var fault);

        Assert.False(ok);
        Assert.Null(fault);
    }
}
