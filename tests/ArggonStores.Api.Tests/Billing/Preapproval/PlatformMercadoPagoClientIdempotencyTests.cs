using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using MercadoPago.Client;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Http;
using MpPreapproval = MercadoPago.Resource.PreApproval.Preapproval;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>
/// Architect M1 — live <see cref="PlatformMercadoPagoClient"/> must send a stable
/// <c>X-Idempotency-Key</c> header equal to <c>preapproval:{external_reference}</c>.
/// </summary>
public class PlatformMercadoPagoClientIdempotencyTests
{
    [Fact]
    public void BuildCreateRequestOptions_SetsXIdempotencyKeyHeader()
    {
        var opts = PlatformMercadoPagoClient.BuildCreateRequestOptions(
            "APP_USR-unit-token",
            "preapproval:store:aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        Assert.Equal("APP_USR-unit-token", opts.AccessToken);
        Assert.True(opts.CustomHeaders.TryGetValue(Headers.IDEMPOTENCY_KEY, out var key));
        Assert.Equal("X-Idempotency-Key", Headers.IDEMPOTENCY_KEY);
        Assert.Equal("preapproval:store:aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", key);
    }

    [Fact]
    public async Task CreatePreapprovalAsync_MapsStartDate_ToAutoRecurring()
    {
        PreapprovalCreateRequest? capturedRequest = null;
        var startDate = new DateTime(2027, 2, 10, 3, 4, 5, DateTimeKind.Utc);
        var sut = new PlatformMercadoPagoClient(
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
            createPreapproval: (request, _, _) =>
            {
                capturedRequest = request;
                return Task.FromResult(new MpPreapproval
                {
                    Id = "preapproval-unit-start",
                    Status = "pending",
                    ExternalReference = "store:11111111-2222-3333-4444-555555555555",
                    SandboxInitPoint = "https://sandbox.mercadopago.com/checkout/v1/redirect?preapproval_id=preapproval-unit-start",
                });
            });

        await sut.CreatePreapprovalAsync(new PlatformPreapprovalCreateRequest(
            ExternalReference: "store:11111111-2222-3333-4444-555555555555",
            AmountArs: 19999m,
            Currency: "ARS",
            Reason: "unit",
            PayerEmail: null,
            BackUrl: null,
            IdempotencyKey: "preapproval:store:11111111-2222-3333-4444-555555555555",
            StartDate: startDate));

        Assert.NotNull(capturedRequest);
        Assert.NotNull(capturedRequest!.AutoRecurring);
        Assert.Equal(startDate, capturedRequest.AutoRecurring!.StartDate);
    }

    [Fact]
    public async Task CreatePreapprovalAsync_SendsStableXIdempotencyKey_OnRequestOptions()
    {
        RequestOptions? captured = null;
        var externalReference = "store:11111111-2222-3333-4444-555555555555";
        var expectedKey = $"preapproval:{externalReference}";

        var sut = new PlatformMercadoPagoClient(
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
            createPreapproval: (_, options, _) =>
            {
                captured = options;
                return Task.FromResult(new MpPreapproval
                {
                    Id = "preapproval-unit-1",
                    Status = "pending",
                    ExternalReference = externalReference,
                    SandboxInitPoint = "https://sandbox.mercadopago.com/checkout/v1/redirect?preapproval_id=preapproval-unit-1",
                    InitPoint = "https://www.mercadopago.com.ar/checkout/v1/redirect?preapproval_id=preapproval-unit-1",
                });
            });

        var result = await sut.CreatePreapprovalAsync(
            new PlatformPreapprovalCreateRequest(
                ExternalReference: externalReference,
                AmountArs: 19999m,
                Currency: "ARS",
                Reason: "unit",
                PayerEmail: null,
                BackUrl: null,
                IdempotencyKey: expectedKey));

        Assert.Equal("preapproval-unit-1", result.PreapprovalId);
        Assert.NotNull(captured);
        Assert.True(captured!.CustomHeaders.TryGetValue(Headers.IDEMPOTENCY_KEY, out var sent));
        Assert.Equal(expectedKey, sent);

        // Stable across retries: same key → same header value.
        RequestOptions? capturedRetry = null;
        var sutRetry = new PlatformMercadoPagoClient(
            Options.Create(new PlatformMercadoPagoOptions { AccessToken = "APP_USR-unit-token" }),
            new PreapprovalClient(),
            new AuthorizedPaymentClient(),
            new PaymentClient(),
            NullLogger<PlatformMercadoPagoClient>.Instance,
            createPreapproval: (_, options, _) =>
            {
                capturedRetry = options;
                return Task.FromResult(new MpPreapproval
                {
                    Id = "preapproval-unit-1",
                    Status = "pending",
                    ExternalReference = externalReference,
                    SandboxInitPoint = "https://sandbox.mercadopago.com/checkout/v1/redirect?preapproval_id=preapproval-unit-1",
                });
            });

        await sutRetry.CreatePreapprovalAsync(
            new PlatformPreapprovalCreateRequest(
                ExternalReference: externalReference,
                AmountArs: 19999m,
                Currency: "ARS",
                Reason: "unit",
                PayerEmail: null,
                BackUrl: null,
                IdempotencyKey: expectedKey));

        Assert.Equal(expectedKey, capturedRetry!.CustomHeaders[Headers.IDEMPOTENCY_KEY]);
        Assert.Equal(captured.CustomHeaders[Headers.IDEMPOTENCY_KEY], capturedRetry.CustomHeaders[Headers.IDEMPOTENCY_KEY]);
    }
}
