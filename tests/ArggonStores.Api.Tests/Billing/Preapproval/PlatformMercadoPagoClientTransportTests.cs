using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Error;
using MercadoPago.Resource.PreApproval;
using MpPreapproval = MercadoPago.Resource.PreApproval.Preapproval;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>
/// mercadopago-sdk 2.11.0 wraps HTTP-layer errors as <see cref="MercadoPagoException"/>
/// with an inner <see cref="HttpRequestException"/> or <see cref="TaskCanceledException"/>.
/// Those wrapped forms (and raw belt-and-braces throws) must surface as
/// <see cref="PlatformMercadoPagoUpstreamException"/> so band reconcile retries.
/// Caller cancellation must propagate and never be wrapped.
/// </summary>
public class PlatformMercadoPagoClientTransportTests
{
    private static PlatformMercadoPagoClient CreateSut(
        Func<PreapprovalCreateRequest, MercadoPago.Client.RequestOptions, CancellationToken, Task<MpPreapproval>> create) =>
        new(
            Options.Create(new PlatformMercadoPagoOptions
            {
                AccessToken = "APP_USR-unit-token",
                WebhookSecret = "wh",
                UseSandbox = true,
            }),
            new PreapprovalClient(),
            new AuthorizedPaymentClient(),
            new PaymentClient(),
            NullLogger<PlatformMercadoPagoClient>.Instance,
            createPreapproval: create);

    private static PlatformPreapprovalCreateRequest SampleRequest() =>
        new(
            ExternalReference: "store:11111111-2222-3333-4444-555555555555",
            AmountArs: 19999m,
            Currency: "ARS",
            Reason: "unit",
            PayerEmail: null,
            BackUrl: null,
            IdempotencyKey: "preapproval:store:11111111-2222-3333-4444-555555555555");

    [Fact]
    public async Task CreatePreapprovalAsync_HttpRequestException_WrapsAsUpstream()
    {
        var sut = CreateSut((_, _, _) => throw new HttpRequestException("connection reset"));

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CreatePreapprovalAsync(SampleRequest()));

        Assert.IsType<HttpRequestException>(ex.InnerException);
        Assert.False(ex.RateLimited);
    }

    [Fact]
    public async Task CreatePreapprovalAsync_HttpClientTimeout_WrapsAsUpstream()
    {
        // HttpClient timeout → TaskCanceledException with a non-cancelled caller token.
        var sut = CreateSut((_, _, _) => throw new TaskCanceledException("HTTP timeout"));

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CreatePreapprovalAsync(SampleRequest()));

        Assert.IsType<TaskCanceledException>(ex.InnerException);
        Assert.False(ex.RateLimited);
    }

    [Fact]
    public async Task CreatePreapprovalAsync_CallerCancellation_DoesNotWrap()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var sut = CreateSut((_, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new MpPreapproval());
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.CreatePreapprovalAsync(SampleRequest(), cts.Token));
    }

    [Fact]
    public async Task CreatePreapprovalAsync_WrappedHttpRequestException_WrapsAsUpstream()
    {
        var sut = CreateSut((_, _, _) =>
            throw new MercadoPagoException(new HttpRequestException("connection reset")));

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CreatePreapprovalAsync(SampleRequest()));

        Assert.IsType<HttpRequestException>(ex.InnerException);
        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
    }

    [Fact]
    public async Task CreatePreapprovalAsync_WrappedHttpClientTimeout_WrapsAsUpstream()
    {
        var sut = CreateSut((_, _, _) =>
            throw new MercadoPagoException(new TaskCanceledException("HTTP timeout")));

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CreatePreapprovalAsync(SampleRequest()));

        Assert.IsType<TaskCanceledException>(ex.InnerException);
        Assert.False(ex.RateLimited);
    }

    [Fact]
    public async Task CreatePreapprovalAsync_WrappedCallerCancellation_PropagatesCancel()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var sut = CreateSut((_, _, _) =>
            throw new MercadoPagoException(new TaskCanceledException("canceled", innerException: null, cts.Token)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.CreatePreapprovalAsync(SampleRequest(), cts.Token));
    }

    [Fact]
    public async Task CreatePreapprovalAsync_WrappedOtherInnerException_RethrowsUnchanged()
    {
        var inner = new InvalidOperationException("sdk-bug");
        var wrapped = new MercadoPagoException(inner);
        var sut = CreateSut((_, _, _) => throw wrapped);

        var ex = await Assert.ThrowsAsync<MercadoPagoException>(
            () => sut.CreatePreapprovalAsync(SampleRequest()));

        Assert.Same(wrapped, ex);
        Assert.Same(inner, ex.InnerException);
    }
}
