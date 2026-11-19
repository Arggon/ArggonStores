using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using ArggonStores.Application.Billing;
using ArggonStores.Infrastructure.Billing;
using MercadoPago.Client.AuthorizedPayment;
using MercadoPago.Client.Payment;
using MercadoPago.Client.Preapproval;
using MercadoPago.Error;
using MercadoPago.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>
/// #1264 / Reviewer M1+M2 — live <see cref="PlatformMercadoPagoClient.GetPreapprovalAsync"/>
/// mapping through a stub <see cref="HttpMessageHandler"/> (not the sandbox fake).
/// </summary>
public class PlatformMercadoPagoClientGetTests
{
    private const string PreapprovalId = "preapproval-unit-1";

    [Fact]
    public async Task GetPreapprovalAsync_BlankInput_ReturnsInvalid_WithoutHttp()
    {
        var handler = new StubHandler(HttpStatusCode.OK, "{}");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync("  ");

        Assert.IsType<PlatformPreapprovalGetResult.Invalid>(result);
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"id":""}""")]
    [InlineData("""{"id":null,"status":"authorized"}""")]
    public async Task GetPreapprovalAsync_EmptyOrMissingId_ReturnsInvalid(string body)
    {
        var handler = new StubHandler(HttpStatusCode.OK, body);
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        Assert.IsType<PlatformPreapprovalGetResult.Invalid>(result);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http404_ReturnsNotFound()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, """{"message":"not found","status":404}""");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        Assert.IsType<PlatformPreapprovalGetResult.NotFound>(result);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http200WithId_ReturnsFound()
    {
        var handler = new StubHandler(
            HttpStatusCode.OK,
            """{"id":"preapproval-unit-1","status":"authorized","external_reference":"store:abc","auto_recurring":{"transaction_amount":19999,"currency_id":"ARS"}}""");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        var found = Assert.IsType<PlatformPreapprovalGetResult.Found>(result);
        Assert.Equal(PreapprovalId, found.Snapshot.Id);
        Assert.Equal("authorized", found.Snapshot.Status);
        Assert.Equal("store:abc", found.Snapshot.ExternalReference);
        Assert.Equal(19999m, found.Snapshot.AutoRecurringAmount);
        Assert.Equal("ARS", found.Snapshot.CurrencyId);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http500_ThrowsUpstreamNotRateLimited()
    {
        var handler = new StubHandler(HttpStatusCode.InternalServerError, """{"message":"boom","status":500}""");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));
        Assert.Equal(500, ex.StatusCode);
        Assert.False(ex.RateLimited);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http429_ThrowsUpstreamRateLimited()
    {
        var handler = new StubHandler((HttpStatusCode)429, """{"message":"slow down","status":429}""");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));
        Assert.Equal(429, ex.StatusCode);
        Assert.True(ex.RateLimited);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http401_ThrowsRequestException()
    {
        var handler = new StubHandler(HttpStatusCode.Unauthorized, """{"message":"unauthorized","status":401}""");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoRequestException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));
        Assert.Equal(401, ex.StatusCode);
    }

    [Fact]
    public async Task GetPreapprovalAsync_Http200JsonNull_ReturnsInvalid()
    {
        // mercadopago-sdk 2.11.0 ParseResponse NREs on a 200 JSON-null body.
        // Map that to Invalid (mp_unavailable at the cancel endpoint); never finalize.
        var handler = new StubHandler(HttpStatusCode.OK, "null");
        var sut = CreateSut(handler);

        var result = await sut.GetPreapprovalAsync(PreapprovalId);

        Assert.IsType<PlatformPreapprovalGetResult.Invalid>(result);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_WrappedHttpRequestException_ThrowsUpstream()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("connection reset"));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));

        Assert.IsType<HttpRequestException>(ex.InnerException);
        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_WrappedHttpClientTimeout_ThrowsUpstream()
    {
        var handler = new StubHandler((_, _) => throw new TaskCanceledException("HTTP timeout"));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));

        Assert.IsType<TaskCanceledException>(ex.InnerException);
        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task GetPreapprovalAsync_WrappedCallerCancellation_PropagatesCancel()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new StubHandler((_, ct) =>
            throw new TaskCanceledException("canceled", innerException: null, ct));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.GetPreapprovalAsync(PreapprovalId, cts.Token));

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task GetPreapprovalAsync_WrappedOtherInnerException_RethrowsUnchanged()
    {
        var inner = new InvalidOperationException("sdk-bug");
        var handler = new StubHandler((_, _) => throw inner);
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<MercadoPagoException>(
            () => sut.GetPreapprovalAsync(PreapprovalId));

        Assert.IsType<InvalidOperationException>(ex.InnerException);
        Assert.Equal("sdk-bug", ex.InnerException!.Message);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_Http400ThenJsonNullGet_ThrowsRequestException()
    {
        var handler = new StubHandler(request =>
        {
            if (request.Method == System.Net.Http.HttpMethod.Put)
            {
                return JsonResponse(HttpStatusCode.BadRequest, """{"message":"cannot cancel","status":400}""");
            }

            return JsonResponse(HttpStatusCode.OK, "null");
        });
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoRequestException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));
        Assert.Equal(400, ex.StatusCode);
        Assert.True(handler.Calls >= 2);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_Http400ThenWrappedTimeoutGet_ThrowsUpstream()
    {
        var handler = new StubHandler(request =>
        {
            if (request.Method == System.Net.Http.HttpMethod.Put)
            {
                return JsonResponse(HttpStatusCode.BadRequest, """{"message":"cannot cancel","status":400}""");
            }

            throw new TaskCanceledException("HTTP timeout");
        });
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));
        Assert.IsType<TaskCanceledException>(ex.InnerException);
        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
        Assert.True(handler.Calls >= 2);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_WrappedPutTimeout_ThrowsUpstream()
    {
        // PUT itself times out (SDK wraps as MercadoPagoException); no GET recovery.
        var handler = new StubHandler((_, _) => throw new TaskCanceledException("HTTP timeout"));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));

        Assert.IsType<TaskCanceledException>(ex.InnerException);
        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_WrappedPutHttpRequestException_ThrowsUpstream()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("connection reset"));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));

        Assert.IsType<HttpRequestException>(ex.InnerException);
        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_WrappedPutCallerCancellation_PropagatesCancel()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new StubHandler((_, ct) =>
            throw new TaskCanceledException("canceled", innerException: null, ct));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId, cts.Token));

        Assert.Equal(cts.Token, ex.CancellationToken);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_Http200JsonNull_ThrowsUpstream()
    {
        // mercadopago-sdk 2.11.0 ParseResponse NREs on a 200 JSON-null body.
        // Same mapping as GET Invalid: 502 / mp_unavailable; never fake a successful cancel.
        var handler = new StubHandler(HttpStatusCode.OK, "null");
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoUpstreamException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));

        Assert.False(ex.RateLimited);
        Assert.Null(ex.StatusCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task RefundPaymentAsync_AuthorizedPaymentTransportFault_ReturnsUnknown()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("connection reset"));
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync("123456789", 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-transport", result.ErrorCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task RefundPaymentAsync_AuthorizedPaymentTimeout_ReturnsUnknown()
    {
        var handler = new StubHandler((_, _) => throw new TaskCanceledException("HTTP timeout"));
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync("123456789", 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-timeout", result.ErrorCode);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task CancelPreapprovalAsync_Http400ThenEmptyIdGet_ThrowsRequestException()
    {
        var handler = new StubHandler(request =>
        {
            if (request.Method == System.Net.Http.HttpMethod.Put)
            {
                return JsonResponse(HttpStatusCode.BadRequest, """{"message":"cannot cancel","status":400}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"id":"","status":"authorized"}""");
        });
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAsync<PlatformMercadoPagoRequestException>(
            () => sut.CancelPreapprovalAsync(PreapprovalId));
        Assert.Equal(400, ex.StatusCode);
        Assert.True(handler.Calls >= 2);
    }

    private const string RefundPaymentId = "123456789";

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsHttp500_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.InternalServerError,
            listRefundsBody: """{"message":"boom","status":500}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-server-error", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsHttp400_ReturnsUnknown_WithoutPost()
    {
        // Any list-refunds status that does not prove "no refunds" fails closed.
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.BadRequest,
            listRefundsBody: """{"message":"bad request","status":400}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-400", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsTransportFault_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(listRefundsError: new HttpRequestException("connection reset"));
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-transport", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsHttp429_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: (HttpStatusCode)429,
            listRefundsBody: """{"message":"slow down","status":429}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-rate-limited", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsHttp404_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.NotFound,
            listRefundsBody: """{"message":"not found","status":404}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-404", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsTimeout_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(listRefundsError: new TaskCanceledException("HTTP timeout"));
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-timeout", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsCallerCancel_PropagatesCancel()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var handler = new RefundStubHandler(
            listRefundsError: new TaskCanceledException("canceled", innerException: null, cts.Token));
        var sut = CreateSut(handler);

        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1", cts.Token));

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsMalformedJson_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "{not-json");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-200", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsEmptyBody_ReturnsUnknown_WithoutPost()
    {
        // SDK 2.11.0 deserializes a 200 empty body to null without throwing.
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-empty-body", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsNullBody_ReturnsUnknown_WithoutPost()
    {
        // SDK 2.11.0 ParseResponse NREs on a 200 JSON-null body (same quirk as GET).
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "null");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-malformed", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.True(handler.ListRefundsGets >= 1);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsItemWithNullAmount_ReturnsUnknown_WithoutPost()
    {
        // A malformed item must not under-count and proceed to POST.
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved"},{"id":12,"payment_id":123456789,"status":"approved"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-malformed", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsItemMissingAmount_ReturnsUnknown_WithoutPost()
    {
        // Security P2 #1281 repro: a 200 approved row with no amount must not POST.
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"status":"approved"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-malformed", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task RefundPaymentAsync_ListRefundsItemWithNonPositiveAmount_ReturnsUnknown_WithoutPost(decimal amount)
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: $$"""[{"id":11,"payment_id":123456789,"amount":{{amount}},"status":"approved"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-malformed", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsRejectedRow_IsExcluded_AndMayPost()
    {
        // Rejected/cancelled rows are not proof of a refunded amount; only approved/in-flight count.
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":100,"status":"rejected"}]""",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: """{"id":99,"payment_id":123456789,"amount":100,"status":"approved"}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsUnknownStatus_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved"},{"id":12,"payment_id":123456789,"amount":60,"status":"mystery"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-unknown-status", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsUnknownStatus_LogsError_WithoutPost()
    {
        var logger = new CapturingLogger<PlatformMercadoPagoClient>();
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved"},{"id":12,"payment_id":123456789,"amount":60,"status":"mystery"}]""");
        var sut = CreateSut(handler, logger);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-unknown-status", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Contains(logger.Entries, e =>
            e.Level == LogLevel.Error
            && e.Message.Contains("unknown or missing status", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""[{"id":11,"payment_id":123456789,"amount":100}]""")]
    [InlineData("""[{"id":11,"payment_id":123456789,"amount":100,"status":null}]""")]
    [InlineData("""[{"id":11,"payment_id":123456789,"amount":100,"status":""}]""")]
    [InlineData("""[{"id":11,"payment_id":123456789,"amount":100,"status":"   "}]""")]
    public async Task RefundPaymentAsync_ListRefundsMissingStatus_ReturnsUnknown_LogsError_WithoutPost(string body)
    {
        var logger = new CapturingLogger<PlatformMercadoPagoClient>();
        var handler = new RefundStubHandler(listRefundsStatus: HttpStatusCode.OK, listRefundsBody: body);
        var sut = CreateSut(handler, logger);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-list-refunds-unknown-status", result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Contains(logger.Entries, e =>
            e.Level == LogLevel.Error
            && e.Message.Contains("unknown or missing status", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("approved")]
    [InlineData(" APPROVED ")]
    [InlineData("Approved")]
    public async Task RefundPaymentAsync_ApprovedCoverage_MixedCaseOrWhitespace_ReturnsAlreadyRefunded_WithoutPost(string status)
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: $$"""[{"id":11,"payment_id":123456789,"amount":100,"status":"{{status}}"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.AlreadyRefunded, result.Outcome);
        Assert.Equal("11", result.RefundId);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData(" PENDING ")]
    [InlineData("in_process")]
    [InlineData("In_Process")]
    [InlineData("authorized")]
    [InlineData(" AUTHORIZED ")]
    public async Task RefundPaymentAsync_InFlightCoverage_ReturnsUnknown_WithoutPost(string status)
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: $$"""[{"id":11,"payment_id":123456789,"amount":100,"status":"{{status}}"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal(PlatformRefundAmountGuard.InFlightUnknownErrorCode, result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("in_process")]
    [InlineData("authorized")]
    public async Task RefundPaymentAsync_PartialInFlight_ReturnsUnknown_WithoutPost(string status)
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: $$"""[{"id":11,"payment_id":123456789,"amount":40,"status":"{{status}}"}]""",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: """{"id":99,"payment_id":123456789,"amount":60,"status":"approved"}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal(PlatformRefundAmountGuard.InFlightUnknownErrorCode, result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_PartialApprovedNoInFlight_PostsRemainder()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved"}]""",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: """{"id":99,"payment_id":123456789,"amount":60,"status":"approved"}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Succeeded, result.Outcome);
        Assert.Equal(60m, result.RequestedAmountArs);
        Assert.Equal(1, handler.RefundPosts);
    }

    [Theory]
    [InlineData("authorized")]
    [InlineData(" AUTHORIZED ")]
    [InlineData("pending")]
    [InlineData("in_process")]
    [InlineData("In_Process")]
    public async Task RefundPaymentAsync_PostInFlightStatus_ReturnsUnknown(string status)
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "[]",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: $$"""{"id":99,"payment_id":123456789,"amount":100,"status":"{{status}}"}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.StartsWith("refund-status-", result.ErrorCode);
        Assert.Equal(1, handler.RefundPosts);
        Assert.Equal(100m, result.RequestedAmountArs);
    }

    [Fact]
    public async Task RefundPaymentAsync_InFlightThenRejected_RePostsRemainder()
    {
        var first = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":100,"status":"pending"}]""");
        var firstResult = await CreateSut(first).RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");
        Assert.Equal(PlatformRefundOutcome.Unknown, firstResult.Outcome);
        Assert.Equal(PlatformRefundAmountGuard.InFlightUnknownErrorCode, firstResult.ErrorCode);
        Assert.Equal(0, first.RefundPosts);

        // Next attempt: the in-flight row was rejected, so the remainder (the full charge) may POST.
        var second = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":100,"status":"rejected"}]""",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: """{"id":100,"payment_id":123456789,"amount":100,"status":"approved"}""");
        var secondResult = await CreateSut(second).RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");
        Assert.Equal(PlatformRefundOutcome.Succeeded, secondResult.Outcome);
        Assert.Equal(100m, secondResult.RequestedAmountArs);
        Assert.Equal(1, second.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_PartialApprovedPlusInFlightCoveringRest_ReturnsUnknown_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved"},{"id":12,"payment_id":123456789,"amount":60,"status":"pending"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal(PlatformRefundAmountGuard.InFlightUnknownErrorCode, result.ErrorCode);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Theory]
    [InlineData(" REJECTED ")]
    [InlineData("Cancelled")]
    [InlineData(" canceled ")]
    public async Task RefundPaymentAsync_ExcludedStatus_MixedCaseOrWhitespace_MayPost(string status)
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: $$"""[{"id":11,"payment_id":123456789,"amount":100,"status":"{{status}}"}]""",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: """{"id":99,"payment_id":123456789,"amount":100,"status":"approved"}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsLatestId_PrefersDateCreatedThenMaxId()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved","date_created":"2026-01-01T00:00:00Z"},{"id":22,"payment_id":123456789,"amount":60,"status":"approved","date_created":"2026-06-01T00:00:00Z"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.AlreadyRefunded, result.Outcome);
        Assert.Equal("22", result.RefundId);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_ListRefundsLatestId_FallsBackToMaxId()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":40,"status":"approved"},{"id":22,"payment_id":123456789,"amount":60,"status":"approved"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.AlreadyRefunded, result.Outcome);
        Assert.Equal("22", result.RefundId);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_AuthorizedPaymentHttp500_ReturnsUnknown_WithoutListOrPost()
    {
        var handler = new RefundStubHandler(
            authorizedStatus: HttpStatusCode.InternalServerError,
            authorizedBody: """{"message":"boom","status":500}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-server-error", result.ErrorCode);
        Assert.Equal(0, handler.ListRefundsGets);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_AuthorizedPaymentHttp429_ReturnsUnknown_WithoutListOrPost()
    {
        var handler = new RefundStubHandler(
            authorizedStatus: HttpStatusCode.TooManyRequests,
            authorizedBody: """{"message":"slow down","status":429}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-rate-limited", result.ErrorCode);
        Assert.Equal(0, handler.ListRefundsGets);
        Assert.Equal(0, handler.RefundPosts);
    }

    [Fact]
    public async Task RefundPaymentAsync_EmptyListThenApprovedPost_ReturnsSucceeded()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "[]",
            refundPostStatus: HttpStatusCode.OK,
            refundPostBody: """{"id":99,"payment_id":123456789,"amount":100,"status":"approved"}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Succeeded, result.Outcome);
        Assert.Equal("99", result.RefundId);
        Assert.Equal(1, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ExistingFullRefund_ReturnsAlreadyRefunded_WithoutPost()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: """[{"id":11,"payment_id":123456789,"amount":100,"status":"approved"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.AlreadyRefunded, result.Outcome);
        Assert.Equal("11", result.RefundId);
        Assert.Equal(0, handler.RefundPosts);
        Assert.Equal(1, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ConflictThenListRefundsHttp500_ReturnsUnknown()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "[]",
            refundPostStatus: HttpStatusCode.Conflict,
            refundPostBody: """{"message":"conflict","status":409}""",
            listRefundsAfterPostStatus: HttpStatusCode.InternalServerError,
            listRefundsAfterPostBody: """{"message":"boom","status":500}""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-server-error", result.ErrorCode);
        Assert.Equal(1, handler.RefundPosts);
        Assert.Equal(2, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ConflictThenListRefundsTransport_ReturnsUnknown()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "[]",
            refundPostStatus: HttpStatusCode.Conflict,
            refundPostBody: """{"message":"conflict","status":409}""",
            listRefundsAfterPostError: new HttpRequestException("connection reset"));
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.Unknown, result.Outcome);
        Assert.Equal("mp-transport", result.ErrorCode);
        Assert.Equal(1, handler.RefundPosts);
        Assert.Equal(2, handler.ListRefundsGets);
    }

    [Fact]
    public async Task RefundPaymentAsync_ConflictThenExistingFullRefund_ReturnsAlreadyRefunded()
    {
        var handler = new RefundStubHandler(
            listRefundsStatus: HttpStatusCode.OK,
            listRefundsBody: "[]",
            refundPostStatus: HttpStatusCode.Conflict,
            refundPostBody: """{"message":"conflict","status":409}""",
            listRefundsAfterPostStatus: HttpStatusCode.OK,
            listRefundsAfterPostBody: """[{"id":11,"payment_id":123456789,"amount":100,"status":"approved"}]""");
        var sut = CreateSut(handler);

        var result = await sut.RefundPaymentAsync(RefundPaymentId, 100m, "refund-key-1");

        Assert.Equal(PlatformRefundOutcome.AlreadyRefunded, result.Outcome);
        Assert.Equal("11", result.RefundId);
        Assert.Equal(1, handler.RefundPosts);
        Assert.Equal(2, handler.ListRefundsGets);
    }

    private static PlatformMercadoPagoClient CreateSut(
        HttpMessageHandler handler,
        ILogger<PlatformMercadoPagoClient>? logger = null)
    {
        var mpHttp = new NoRetrySdkHttp(handler);
        return new PlatformMercadoPagoClient(
            Options.Create(new PlatformMercadoPagoOptions
            {
                AccessToken = "APP_USR-unit-token",
                WebhookSecret = "wh",
                UseSandbox = true,
            }),
            new PreapprovalClient(mpHttp),
            new AuthorizedPaymentClient(mpHttp),
            new PaymentClient(mpHttp),
            logger ?? NullLogger<PlatformMercadoPagoClient>.Instance);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string body)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return response;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> _respond;

        public int Calls { get; private set; }

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this((request, _) => respond(request))
        {
        }

        public StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> respond) =>
            _respond = respond;

        public StubHandler(HttpStatusCode status, string body)
            : this(_ => JsonResponse(status, body))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_respond(request, cancellationToken));
        }
    }

    /// <summary>
    /// Wraps <see cref="DefaultHttpClient"/> but forces zero retries so 5xx/429 tests stay fast.
    /// </summary>
    private sealed class NoRetrySdkHttp : IHttpClient
    {
        private readonly DefaultHttpClient _inner;

        public NoRetrySdkHttp(HttpMessageHandler handler) =>
            _inner = new DefaultHttpClient(new HttpClient(handler));

        public Task<MercadoPagoResponse> SendAsync(
            MercadoPagoRequest request,
            IRetryStrategy retryStrategy,
            CancellationToken cancellationToken) =>
            _inner.SendAsync(request, new DefaultRetryStrategy(0), cancellationToken);
    }

    /// <summary>
    /// Routes authorized-payment GET, list-refunds GET, and refund POST for refund-client tests.
    /// Authorized-payment GET is 404 so ResolveRefundablePaymentIdAsync falls through to the numeric id.
    /// </summary>
    private sealed class RefundStubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _authorizedStatus;
        private readonly string _authorizedBody;
        private readonly HttpStatusCode? _listRefundsStatus;
        private readonly string? _listRefundsBody;
        private readonly Exception? _listRefundsError;
        private readonly HttpStatusCode? _refundPostStatus;
        private readonly string? _refundPostBody;
        private readonly HttpStatusCode? _listRefundsAfterPostStatus;
        private readonly string? _listRefundsAfterPostBody;
        private readonly Exception? _listRefundsAfterPostError;

        public int RefundPosts { get; private set; }
        public int ListRefundsGets { get; private set; }

        public RefundStubHandler(
            HttpStatusCode? listRefundsStatus = null,
            string? listRefundsBody = null,
            Exception? listRefundsError = null,
            HttpStatusCode? refundPostStatus = null,
            string? refundPostBody = null,
            HttpStatusCode? listRefundsAfterPostStatus = null,
            string? listRefundsAfterPostBody = null,
            Exception? listRefundsAfterPostError = null,
            HttpStatusCode? authorizedStatus = null,
            string? authorizedBody = null)
        {
            _authorizedStatus = authorizedStatus ?? HttpStatusCode.NotFound;
            _authorizedBody = authorizedBody ?? """{"message":"not found","status":404}""";
            _listRefundsStatus = listRefundsStatus;
            _listRefundsBody = listRefundsBody;
            _listRefundsError = listRefundsError;
            _refundPostStatus = refundPostStatus;
            _refundPostBody = refundPostBody;
            _listRefundsAfterPostStatus = listRefundsAfterPostStatus;
            _listRefundsAfterPostBody = listRefundsAfterPostBody;
            _listRefundsAfterPostError = listRefundsAfterPostError;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            if (path.Contains("/authorized_payments/", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(_authorizedStatus, _authorizedBody));
            }

            if (path.Contains("/refunds", StringComparison.Ordinal)
                && request.Method == System.Net.Http.HttpMethod.Get)
            {
                ListRefundsGets++;
                var afterPost = RefundPosts > 0;
                if (afterPost && _listRefundsAfterPostError is not null)
                    throw _listRefundsAfterPostError;
                if (afterPost && _listRefundsAfterPostStatus is { } afterStatus)
                    return Task.FromResult(JsonResponse(afterStatus, _listRefundsAfterPostBody ?? "{}"));
                if (_listRefundsError is not null)
                    throw _listRefundsError;
                if (_listRefundsStatus is { } status)
                    return Task.FromResult(JsonResponse(status, _listRefundsBody ?? "{}"));
                throw new InvalidOperationException("list-refunds response not configured");
            }

            if (path.Contains("/refunds", StringComparison.Ordinal)
                && request.Method == System.Net.Http.HttpMethod.Post)
            {
                RefundPosts++;
                if (_refundPostStatus is { } status)
                    return Task.FromResult(JsonResponse(status, _refundPostBody ?? "{}"));
                throw new InvalidOperationException("refund POST was not expected");
            }

            throw new InvalidOperationException($"unexpected request {request.Method} {path}");
        }
    }
}
