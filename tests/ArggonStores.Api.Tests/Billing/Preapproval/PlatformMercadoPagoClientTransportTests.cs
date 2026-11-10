using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Resource.PreApproval;
using MpPreapproval = MercadoPago.Resource.PreApproval.Preapproval;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>
/// HttpRequestException and HttpClient timeouts (TaskCanceledException without caller cancel)
/// must surface as <see cref="PlatformMercadoPagoUpstreamException"/> so band reconcile retries.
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
}
