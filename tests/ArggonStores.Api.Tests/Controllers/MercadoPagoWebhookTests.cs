using ArggonStores.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Api.Controllers;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoWebhookTests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoWebhookTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<MercadoPagoWebhookTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private const string TestWebhookSecret = "test_webhook_secret_key_123";
    private const string TestAccessToken = "TEST_ACCESS_TOKEN";
    private const string TestUserId = "987654321";
    private const string TestCollectorId = "123456789";

    private const string StoreBWebhookSecret = "store_b_webhook_secret_456";
    private const string StoreBAccessToken = "TEST_ACCESS_TOKEN_B";
    private const string StoreBUserId = "555666777";

    private static readonly Guid OrderId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid StoreBId = Guid.Parse("b0b0b0b0-b0b0-b0b0-b0b0-b0b0b0b0b0b0");
    private static readonly Guid ProductId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CategoryId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    public MercadoPagoWebhookTests(PostgreSqlDatabaseFixture<MercadoPagoWebhookTests> fixture)
    {
        _fixture = fixture;
        _factory = new MercadoPagoWebhookTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);
        await SeedStoreCredentialsAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Webhook_ForUnconfiguredStore_Returns503NoEvent()
    {
        var unconfiguredStoreId = Guid.NewGuid();
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"12345\"}}";

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=12345&cliente={unconfiguredStoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", "ts=1234567890,v1=somesignature");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
    }

    [Fact]
    public async Task Webhook_WithoutSignature_Returns403()
    {
        var body = new StringContent("{}", Encoding.UTF8, "application/json");
        var response = await _client.PostAsync($"/api/webhooks/mercadopago?cliente={StoreId}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithInvalidSignature_Returns403()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=12345&cliente={StoreId}");
        request.Content = new StringContent("{\"topic\":\"payment\"}", Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", "ts=1234567890,v1=invalidsignature");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithValidSignature_UnsupportedAction_Returns200()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.refunded\",\"data\":{\"id\":\"12345\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "12345");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=12345&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Security P2-6: the signature manifest only covers the query data.id, so a body
    // payment id that is not the signed one (here: none signed at all) is a forgery.
    [Fact]
    public async Task Webhook_WithValidSignature_WithoutSignedDataId_Returns403AndStoresNothing()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"12345\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: null);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
    }

    [Fact]
    public async Task Webhook_ReplayedSignatureWithDifferentBodyPaymentId_Returns403AndStoresNothing()
    {
        // A captured, valid signature for data.id=54321 reused with another body id.
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"99999\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "54321");

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
    }

    // 24-hour window (#746 round 2): MP retries after an outage on our side keep the
    // original signature, so only signatures older (or newer) than 24 h are rejected.
    [Theory]
    [InlineData(-24 * 60 - 10)]
    [InlineData(-3 * 24 * 60)]
    [InlineData(24 * 60 + 10)]
    public async Task Webhook_SignatureTimestampOutsideWindow_Returns403AndStoresNothing(int minutesFromNow)
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
        var (ts, signature) = ComputeSignature(body, signedAt: DateTimeOffset.UtcNow.AddMinutes(minutesFromNow));

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(-120)]
    [InlineData(-23 * 60)]
    public async Task Webhook_SignatureTimestampWithinWindow_Returns200(int minutesFromNow)
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
        var (ts, signature) = ComputeSignature(body, signedAt: DateTimeOffset.UtcNow.AddMinutes(minutesFromNow));

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_TwoHourOldRetry_IsStoredForProcessing()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.updated\",\"data\":{\"id\":\"54321\"}}";
        var (ts, signature) = ComputeSignature(body, signedAt: DateTimeOffset.UtcNow.AddHours(-2));

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = _fixture.CreateContext();
        var stored = await context.WebhookEvents.SingleAsync();
        Assert.Equal("54321", stored.ProviderReference);
    }

    [Fact]
    public async Task Webhook_MalformedJson_Returns400AndStoresNothing()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
        request.Content = new StringContent("{\"topic\":\"payment\",", Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", "ts=1234567890,v1=whatever");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
    }

    // Security P2-1 (#746 round 2): two different approved payments that both carry
    // this order's external_reference, processed concurrently (as two API replicas
    // would), produce exactly one Sale and one stock deduction.
    [Fact]
    public async Task Processor_TwoConcurrentApprovedPaymentsForSameOrder_CreateOneSaleAndOneDeduction()
    {
        async Task<ArggonStores.Application.Orders.WebhookEventProcessingResult> ProcessAsync(string paymentId)
        {
            using var scope = _factory.Services.CreateScope();
            var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", paymentId, "{}", DateTime.UtcNow, StoreId);
            webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
            return await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);
        }

        var results = await Task.WhenAll(ProcessAsync("54321"), ProcessAsync("54322"));

        // A loser may come back as a retryable failure (it is retried and then sees
        // the order paid); it must never be a second sale.
        Assert.Contains(results, r => r.Succeeded);
        foreach (var retry in results.Where(r => !r.Succeeded))
        {
            Assert.True(retry.IsRetryableFailure);
        }
        if (results.Any(r => !r.Succeeded))
        {
            Assert.True((await ProcessAsync("54322")).Succeeded);
        }

        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.SingleAsync(o => o.Id == OrderId);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Equal(1, await context.Sales.CountAsync(s => s.OrderId == OrderId));
        var inventory = await context.StoreInventories.SingleAsync(i => i.StoreId == StoreId && i.ProductId == ProductId);
        Assert.Equal(99m, inventory.Stock);
    }

    // The manual status endpoint path (UpdateOrderStatusAsync) racing the webhook.
    [Fact]
    public async Task ManualPaidAndWebhookPaidConcurrently_CreateOneSaleAndOneDeduction()
    {
        async Task WebhookAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", "54321", "{}", DateTime.UtcNow, StoreId);
            webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
            await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);
        }

        async Task ManualAsync()
        {
            using var scope = _factory.Services.CreateScope();
            try
            {
                await UpdateStatusUnderStoreAsync(scope.ServiceProvider, OrderId, nameof(EcommerceOrderStatus.Paid), StoreId);
            }
            catch (Exception ex) when (ex is ArggonStores.Domain.Exceptions.OrderConcurrencyException
                                           or ArggonStores.Domain.Exceptions.InvalidStatusException)
            {
                // Lost the race to the webhook: a 409/400, never a second sale.
            }
        }

        await Task.WhenAll(WebhookAsync(), ManualAsync());

        await using var context = _fixture.CreateContext();
        Assert.Equal(1, await context.Sales.CountAsync(s => s.OrderId == OrderId));
        var inventory = await context.StoreInventories.SingleAsync(i => i.StoreId == StoreId && i.ProductId == ProductId);
        Assert.Equal(99m, inventory.Stock);
    }

    // Regression for QA's #746 blocker at 3eb7751a: with StockReserved set, the
    // reservation consume (a bulk UPDATE on the order row) ran in the same
    // transaction as the tracked order update. Every approved webhook and every
    // manual "Marcar como Pagado" then failed with a concurrency conflict.
    private async Task ReserveSeededOrderAsync()
    {
        await using var context = _fixture.CreateContext();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"EcommerceOrders\" SET \"StockReserved\" = TRUE WHERE \"Id\" = {OrderId}");
        // A reservation already took the unit out of stock.
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"StoreInventories\" SET \"Stock\" = 99 WHERE \"StoreId\" = {StoreId} AND \"ProductId\" = {ProductId}");
    }

    private async Task AssertPaidOnceWithReservationConsumedAsync()
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.False(order.StockReserved);
        Assert.Equal(1, await context.Sales.CountAsync(s => s.OrderId == OrderId));
        var inventory = await context.StoreInventories.AsNoTracking().SingleAsync(i => i.StoreId == StoreId && i.ProductId == ProductId);
        Assert.Equal(99m, inventory.Stock);
    }

    private async Task<ArggonStores.Application.Orders.WebhookEventProcessingResult> ProcessEventAsync(string paymentId)
    {
        using var scope = _factory.Services.CreateScope();
        var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", paymentId, "{}", DateTime.UtcNow, StoreId);
        webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));
        var result = await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);
        Assert.True(result.Succeeded || result.IsRetryableFailure, webhookEvent.LastError);
        return result;
    }

    [Fact]
    public async Task Processor_ApprovedPaymentForReservedOrder_PaysOnceAndConsumesReservation()
    {
        await ReserveSeededOrderAsync();

        Assert.True((await ProcessEventAsync("54321")).Succeeded);
        // A second approved payment for the same order is a no-op.
        Assert.True((await ProcessEventAsync("54322")).Succeeded);

        await AssertPaidOnceWithReservationConsumedAsync();
    }

    [Fact]
    public async Task ManualMarkPaid_ReservedOrder_Succeeds_ThenWebhookIsNoOp()
    {
        await ReserveSeededOrderAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var dto = await UpdateStatusUnderStoreAsync(scope.ServiceProvider, OrderId, nameof(EcommerceOrderStatus.Paid), StoreId);
            Assert.Equal(nameof(EcommerceOrderStatus.Paid), dto.Status.ToString());
        }

        Assert.True((await ProcessEventAsync("54321")).Succeeded);

        await AssertPaidOnceWithReservationConsumedAsync();
    }

    [Fact]
    public async Task ManualMarkPaidAndWebhookConcurrently_ReservedOrder_PayOnce()
    {
        await ReserveSeededOrderAsync();

        async Task ManualAsync()
        {
            using var scope = _factory.Services.CreateScope();
            try
            {
                await UpdateStatusUnderStoreAsync(scope.ServiceProvider, OrderId, nameof(EcommerceOrderStatus.Paid), StoreId);
            }
            catch (Exception ex) when (ex is ArggonStores.Domain.Exceptions.InvalidStatusException
                                           or ArggonStores.Domain.Exceptions.OrderConcurrencyException)
            {
                // The webhook won (400) or the row lock saw it commit first (409).
            }
        }

        var webhook = ProcessEventAsync("54321");
        await Task.WhenAll(webhook, ManualAsync());
        if (!(await webhook).Succeeded)
        {
            Assert.True((await ProcessEventAsync("54321")).Succeeded);
        }

        await AssertPaidOnceWithReservationConsumedAsync();
    }

    // Reviewer blocker / Security P2-b (#746): a cancel commits after the order was
    // loaded but before the paid transaction takes the row lock.
    private MercadoPagoWebhookTestFactory CancelBeforeLockFactory() =>
        new(_fixture.ConnectionString, cancelBeforeLock: true);

    private async Task AssertStillCancelledNoSaleStockUnchangedAsync()
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
        Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
        Assert.Equal(0, await context.Sales.CountAsync(s => s.OrderId == OrderId));
        var inventory = await context.StoreInventories.AsNoTracking().SingleAsync(i => i.StoreId == StoreId && i.ProductId == ProductId);
        Assert.Equal(100m, inventory.Stock);
    }

    [Fact]
    public async Task ManualMarkPaid_CancelCommittedBetweenLoadAndLock_Returns409NoSaleStockUnchanged()
    {
        await using var factory = CancelBeforeLockFactory();
        using var scope = factory.Services.CreateScope();

        await Assert.ThrowsAsync<ArggonStores.Domain.Exceptions.OrderConcurrencyException>(
            () => UpdateStatusUnderStoreAsync(scope.ServiceProvider, OrderId, nameof(EcommerceOrderStatus.Paid), StoreId));

        await AssertStillCancelledNoSaleStockUnchangedAsync();
    }

    [Fact]
    public async Task Webhook_PaidAfterCancelBetweenLoadAndLock_StaysCancelledAndFlagsRefund()
    {
        await using var factory = CancelBeforeLockFactory();
        using var scope = factory.Services.CreateScope();
        var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", "54321", "{}", DateTime.UtcNow, StoreId);
        webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));

        var result = await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);

        // #759: the refund flag is on the order; the event itself is Processed.
        Assert.True(result.Succeeded);
        Assert.Equal(WebhookEventStatus.Processed, webhookEvent.Status);
        await AssertStillCancelledNoSaleStockUnchangedAsync();

        await using var context = _fixture.CreateContext();
        var transaction = await context.PaymentTransactions.AsNoTracking().SingleAsync(t => t.EcommerceOrderId == OrderId);
        Assert.Equal(PaymentStatus.Paid, transaction.Status);
        Assert.Equal("54321", transaction.ProviderPaymentId);
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
        Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        Assert.NotNull(order.AttentionRaisedAt);
    }

    // #746 round 4 (QA round-3 blocker 2 / P2): the payment transaction clears the
    // ChangeTracker, which detached the claimed event, so its outcome was never written
    // and the row stayed Processing until the lease expired (then refetched from MP).
    // These run the real claim -> process path and assert the persisted row.
    private async Task<WebhookEvent> ClaimPersistedEventAsync(IServiceProvider services, string paymentId)
    {
        var repository = services.GetRequiredService<IWebhookEventRepository>();
        Assert.True(await repository.AddAsync(new WebhookEvent(Guid.NewGuid(), "MercadoPago", paymentId, "{}", DateTime.UtcNow, StoreId)));
        var claimed = await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5));
        return Assert.Single(claimed, e => e.ProviderReference == paymentId);
    }

    private async Task<WebhookEvent> LoadPersistedEventAsync(Guid id)
    {
        await using var context = _fixture.CreateContext();
        return await context.WebhookEvents.AsNoTracking().SingleAsync(e => e.Id == id);
    }

    [Fact]
    public async Task Processor_ApprovedPayment_PersistsProcessed()
    {
        Guid eventId;
        using (var scope = _factory.Services.CreateScope())
        {
            var webhookEvent = await ClaimPersistedEventAsync(scope.ServiceProvider, "54321");
            eventId = webhookEvent.Id;
            Assert.True((await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent)).Succeeded);
        }

        var stored = await LoadPersistedEventAsync(eventId);
        Assert.Equal(WebhookEventStatus.Processed, stored.Status);
        Assert.Null(stored.LockedUntil);
        Assert.NotNull(stored.ProcessedAt);
    }

    [Fact]
    public async Task Processor_PaidAfterCancel_PersistsProcessed_FlagsOrder_AndIsNeverReclaimed()
    {
        await using var factory = CancelBeforeLockFactory();
        Guid eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var webhookEvent = await ClaimPersistedEventAsync(scope.ServiceProvider, "54321");
            eventId = webhookEvent.Id;
            var result = await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);
            Assert.False(result.IsRetryableFailure);
        }

        var stored = await LoadPersistedEventAsync(eventId);
        Assert.Equal(WebhookEventStatus.Processed, stored.Status);
        Assert.Null(stored.LastError);
        Assert.Null(stored.LockedUntil);
        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
            Assert.Equal(OrderAttentionReason.RefundRequired, order.AttentionReason);
        }

        await AssertStillCancelledNoSaleStockUnchangedAsync();

        // Even after the lease would have expired, the dispatcher never claims it again.
        using var claimScope = factory.Services.CreateScope();
        var repository = claimScope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
        var reclaimed = await repository.ClaimPendingAsync(10, DateTime.UtcNow.AddMinutes(10), TimeSpan.FromMinutes(5));
        Assert.DoesNotContain(reclaimed, e => e.Id == eventId);
    }

    // QA round-3 blocker 1 (#746): cancel racing Mark-as-Paid. Both now serialize on the
    // order row lock with a status re-check, so the end state is always consistent:
    // Cancelled with no completed sale and stock restored, or Paid with one sale.
    [Fact]
    public async Task CancelAndManualMarkPaidConcurrently_EndStateIsConsistent()
    {
        for (var round = 0; round < 12; round++)
        {
            if (round > 0)
            {
                await _fixture.ResetDatabaseAsync();
                await using (var seed = _fixture.CreateContext())
                {
                    await SeedTestDataAsync(seed);
                }

                await SeedStoreCredentialsAsync();
            }

            await ReserveSeededOrderAsync();

            async Task<bool> RunAsync(string status)
            {
                using var scope = _factory.Services.CreateScope();
                try
                {
                    await UpdateStatusUnderStoreAsync(scope.ServiceProvider, OrderId, status, StoreId);
                    return true;
                }
                catch (Exception ex) when (ex is ArggonStores.Domain.Exceptions.OrderConcurrencyException
                                               or ArggonStores.Domain.Exceptions.InvalidStatusException)
                {
                    return false;
                }
            }

            var outcomes = await Task.WhenAll(
                RunAsync(nameof(EcommerceOrderStatus.Cancelled)),
                RunAsync(nameof(EcommerceOrderStatus.Paid)));
            var cancelWon = outcomes[0];
            var paidWon = outcomes[1];
            Assert.True(cancelWon || paidWon, $"round {round}: neither request won");

            await using var context = _fixture.CreateContext();
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
            var completedSales = await context.Sales.CountAsync(s => s.OrderId == OrderId && s.Status == SaleStatus.Completed);
            var stock = (await context.StoreInventories.AsNoTracking().SingleAsync(i => i.StoreId == StoreId && i.ProductId == ProductId)).Stock;

            if (order.Status == EcommerceOrderStatus.Cancelled)
            {
                Assert.True(cancelWon, $"round {round}: cancelled but the cancel request failed");
                Assert.Equal(0, completedSales);
                Assert.Equal(100m, stock);
                Assert.False(order.StockReserved);
                if (!paidWon)
                {
                    Assert.NotEqual(PaymentStatus.Paid, order.PaymentStatus);
                }
            }
            else
            {
                Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
                Assert.True(paidWon && !cancelWon, $"round {round}: paid but cancel also reported success");
                Assert.Equal(1, completedSales);
                Assert.Equal(99m, stock);
            }
        }
    }

    // Security #723 end to end through the real processor, repositories and DB:
    // store B's verified webhook cannot pay store A's order, even though the payment
    // (from B's own MP lookup) carries A's order id as external_reference.
    [Fact]
    public async Task Processor_EventFromAnotherStore_DoesNotPayOrder()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", "54321", "{}", DateTime.UtcNow, StoreBId);
            webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));

            var result = await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);

            Assert.False(result.Succeeded);
            Assert.False(result.IsRetryableFailure);
            Assert.StartsWith("Rejected:", webhookEvent.LastError);
        }

        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.SingleAsync(o => o.Id == OrderId);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, order.Status);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
    }

    [Fact]
    public async Task Processor_MatchingPaymentForOwnStore_PaysOrder()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var webhookEvent = new WebhookEvent(Guid.NewGuid(), "MercadoPago", "54321", "{}", DateTime.UtcNow, StoreId);
            webhookEvent.MarkProcessing(DateTime.UtcNow.AddMinutes(5));

            var result = await ProcessUnderStoreAsync(scope.ServiceProvider, webhookEvent);

            Assert.True(result.Succeeded, webhookEvent.LastError);
        }

        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.SingleAsync(o => o.Id == OrderId);
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
    }

    [Fact]
    public async Task Webhook_WithValidSignatureAndNotification_Returns200AndPersistsWebhookEventWithStoreId()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
        var (ts, signature) = ComputeSignature(body);

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var webhookEvents = await context.WebhookEvents.ToListAsync();

        var webhookEvent = Assert.Single(webhookEvents);
        Assert.Equal("MercadoPago", webhookEvent.Provider);
        Assert.Equal("54321", webhookEvent.ProviderReference);
        Assert.Equal(StoreId, webhookEvent.StoreId);
        Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
    }

    [Fact]
    public async Task Webhook_StoreResolvedFromUserIdFallback_Returns200AndPersistsWithStoreId()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"778899\"},\"user_id\":\"987654321\"}";
        var (ts, signature) = ComputeSignature(body, dataId: "778899");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=778899");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var webhookEvent = await context.WebhookEvents.SingleAsync();
        Assert.Equal(StoreId, webhookEvent.StoreId);
        Assert.Equal("778899", webhookEvent.ProviderReference);
    }

    [Fact]
    public async Task Webhook_ResolvedStore_SignatureWithDifferentSecret_Returns403()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"112233\"},\"user_id\":\"987654321\"}";
        var (ts, signature) = ComputeSignature(body, dataId: "112233", secret: "wrong_store_secret");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=112233");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await context.WebhookEvents.CountAsync());
    }

    [Fact]
    public async Task Webhook_UnknownUserIdFallback_Returns503()
    {
        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"445566\"},\"user_id\":\"999999999\"}";
        var (ts, signature) = ComputeSignature(body, dataId: "445566");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/mercadopago?data.id=445566");
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-123");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_WithDuplicateSignedNotification_StoresSingleWebhookEvent()
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
            var (ts, signature) = ComputeSignature(body);

            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
            request.Headers.Add("x-request-id", "req-123");

            var response = await _client.SendAsync(request);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var webhookEvents = await context.WebhookEvents.ToListAsync();

        var webhookEvent = Assert.Single(webhookEvents);
        Assert.Equal(WebhookEventStatus.Pending, webhookEvent.Status);
    }

    [Fact]
    public async Task Webhook_SamePaymentReferenceForTwoStores_CreatesOneRowPerStore()
    {
        const string paymentReference = "889900";

        // Deliver the same payment reference to Store A, signed with Store A's secret.
        var bodyA = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"889900\"}}";
        var (tsA, signatureA) = ComputeSignature(bodyA, dataId: paymentReference, secret: TestWebhookSecret);

        var requestA = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id={paymentReference}&cliente={StoreId}");
        requestA.Content = new StringContent(bodyA, Encoding.UTF8, "application/json");
        requestA.Headers.Add("x-signature", $"ts={tsA},v1={signatureA}");
        requestA.Headers.Add("x-request-id", "req-123");

        var responseA = await _client.SendAsync(requestA);
        Assert.Equal(HttpStatusCode.OK, responseA.StatusCode);

        // Deliver the same reference to Store B, signed with Store B's secret.
        var bodyB = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"889900\"}}";
        var (tsB, signatureB) = ComputeSignature(bodyB, dataId: paymentReference, secret: StoreBWebhookSecret);

        var requestB = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id={paymentReference}&cliente={StoreBId}");
        requestB.Content = new StringContent(bodyB, Encoding.UTF8, "application/json");
        requestB.Headers.Add("x-signature", $"ts={tsB},v1={signatureB}");
        requestB.Headers.Add("x-request-id", "req-123");

        var responseB = await _client.SendAsync(requestB);
        Assert.Equal(HttpStatusCode.OK, responseB.StatusCode);

        // Dedup is per (StoreId, Provider, ProviderReference): same reference for two
        // different stores creates two inbox rows.
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var events = await context.WebhookEvents
            .Where(we => we.ProviderReference == paymentReference)
            .OrderBy(we => we.StoreId)
            .ToListAsync();

        Assert.Equal(2, events.Count);
        Assert.Equal(
            new Guid?[] { StoreId, StoreBId }.OrderBy(id => id),
            events.Select(e => e.StoreId).OrderBy(id => id));
        Assert.All(events, e => Assert.Equal(WebhookEventStatus.Pending, e.Status));
    }

    [Fact]
    public async Task Webhook_ConcurrentSignedNotifications_AllRespondQuicklyWithinTimeoutBudget()
    {
        const int concurrentRequests = 10;

        var tasks = Enumerable.Range(0, concurrentRequests)
            .Select(async _ =>
            {
                var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"54321\"}}";
                var (ts, signature) = ComputeSignature(body);

                var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id=54321&cliente={StoreId}");
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
                request.Headers.Add("x-request-id", "req-123");

                var stopwatch = Stopwatch.StartNew();
                var response = await _client.SendAsync(request);
                stopwatch.Stop();

                return (response, elapsed: stopwatch.Elapsed);
            })
            .ToArray();

        var results = await Task.WhenAll(tasks);

        foreach (var (response, elapsed) in results)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(
                elapsed < TimeSpan.FromSeconds(22),
                $"Webhook response took {elapsed.TotalMilliseconds:F0} ms, exceeding the 22 s timeout budget (expected sub-second; slowest was {results.Max(r => r.elapsed).TotalMilliseconds:F0} ms).");
        }
    }

    [Fact]
    public async Task Receive_WhenRepositoryThrows_PropagatesException()
    {
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver.Setup(r => r.ResolveAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreMercadoPagoCredentials
            {
                AccessToken = TestAccessToken,
                PublicKey = "TEST_PUBLIC_KEY",
                WebhookSecret = TestWebhookSecret,
                Mode = "sandbox",
                CollectorId = TestCollectorId,
                UserId = TestUserId
            });

        var controller = new MercadoPagoWebhookController(
            new ThrowingWebhookEventRepository(),
            resolver.Object,
            new Mock<IStoreSettingsRepository>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            TimeProvider.System,
            NullLogger<MercadoPagoWebhookController>.Instance);

        var body = "{\"topic\":\"payment\",\"action\":\"payment.created\",\"data\":{\"id\":\"99999\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "99999");

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        httpContext.Request.ContentType = "application/json";
        httpContext.Request.Headers["x-signature"] = $"ts={ts},v1={signature}";
        httpContext.Request.Headers["x-request-id"] = "req-123";
        httpContext.Request.QueryString = new QueryString($"?data.id=99999&cliente={StoreId}");
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.Receive());
    }

    [Theory]
    [InlineData(ArggonStores.Domain.Webhooks.WebhookRequeueResult.NotEligible, Microsoft.Extensions.Logging.LogLevel.Warning)]
    [InlineData(ArggonStores.Domain.Webhooks.WebhookRequeueResult.Duplicate, Microsoft.Extensions.Logging.LogLevel.Debug)]
    [InlineData(ArggonStores.Domain.Webhooks.WebhookRequeueResult.Coalesced, Microsoft.Extensions.Logging.LogLevel.Debug)]
    public async Task Receive_DuplicateDelivery_LogsRequeueResultAtExpectedLevel(
        ArggonStores.Domain.Webhooks.WebhookRequeueResult result,
        Microsoft.Extensions.Logging.LogLevel expectedLevel)
    {
        // Security (#896): only NotEligible (Failed event, manual requeue) is a Warning;
        // Duplicate and Coalesced (requeue already pending) are routine MP redeliveries at Debug.
        var resolver = new Mock<IStoreMercadoPagoResolver>();
        resolver.Setup(r => r.ResolveAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreMercadoPagoCredentials
            {
                AccessToken = TestAccessToken,
                PublicKey = "TEST_PUBLIC_KEY",
                WebhookSecret = TestWebhookSecret,
                Mode = "sandbox",
                CollectorId = TestCollectorId,
                UserId = TestUserId
            });
        var repository = new Mock<IWebhookEventRepository>();
        repository.Setup(r => r.AddAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        repository.Setup(r => r.RequeueOnNewDeliveryAsync(It.IsAny<WebhookEvent>(), It.IsAny<CancellationToken>())).ReturnsAsync(result);
        var logger = new CapturingLogger<MercadoPagoWebhookController>();

        var controller = new MercadoPagoWebhookController(
            repository.Object,
            resolver.Object,
            new Mock<IStoreSettingsRepository>().Object,
            new TenantContext(NullLogger<TenantContext>.Instance),
            TimeProvider.System,
            logger);

        var body = "{\"topic\":\"payment\",\"action\":\"payment.updated\",\"data\":{\"id\":\"99999\"}}";
        var (ts, signature) = ComputeSignature(body, dataId: "99999");
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Method = HttpMethods.Post;
        httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        httpContext.Request.ContentType = "application/json";
        httpContext.Request.Headers["x-signature"] = $"ts={ts},v1={signature}";
        httpContext.Request.Headers["x-request-id"] = "req-123";
        httpContext.Request.QueryString = new QueryString($"?data.id=99999&cliente={StoreId}");
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

        Assert.IsType<OkResult>(await controller.Receive());

        var entry = Assert.Single(logger.Entries, e => e.Message.Contains("99999"));
        Assert.Equal(expectedLevel, entry.Level);
        Assert.Null(entry.Exception);
        if (result == ArggonStores.Domain.Webhooks.WebhookRequeueResult.NotEligible)
        {
            Assert.Contains("docs/runbooks/requeue-failed-webhook-event.md", entry.Message);
        }
    }

    private (string ts, string signature) ComputeSignature(string rawBody, string? dataId = "54321", string secret = TestWebhookSecret, DateTimeOffset? signedAt = null)
    {
        var ts = (signedAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString();
        var requestId = "req-123";

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(dataId))
            parts.Add($"id:{dataId.ToLowerInvariant()}");
        parts.Add($"request-id:{requestId}");
        parts.Add($"ts:{ts}");

        var manifest = string.Join(';', parts) + ";";

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest)))
            .ToLowerInvariant();

        return (ts, signature);
    }

    private async Task SeedStoreCredentialsAsync()
    {
        // Options-only fixture context bypasses tenant filter for seed writes; HTTP act
        // uses ProductionTenantTestFactory (fail-closed). Architect #1038 round 4.
        await using var context = _fixture.CreateContext();
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync(TestAccessToken),
            publicKey: "TEST_PUBLIC_KEY",
            webhookSecretEncrypted: await protector.EncryptAsync(TestWebhookSecret),
            mode: "sandbox",
            collectorId: TestCollectorId,
            userId: TestUserId,
            refreshTokenEncrypted: null);

        context.StoreSettings.Add(settings);

        var storeBSettings = new StoreSettings(Guid.NewGuid(), StoreBId);
        storeBSettings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync(StoreBAccessToken),
            publicKey: "TEST_PUBLIC_KEY_B",
            webhookSecretEncrypted: await protector.EncryptAsync(StoreBWebhookSecret),
            mode: "sandbox",
            collectorId: null,
            userId: StoreBUserId,
            refreshTokenEncrypted: null);

        context.StoreSettings.Add(storeBSettings);
        await context.SaveChangesAsync();
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Webhook Test Store", "321 Webhook Ave", null, null, null, null, null, null, "webhook-test", now);
        await context.Stores.AddAsync(store);

        var storeB = new Store(StoreBId, "Webhook Test Store B", "654 Webhook Ave", null, null, null, null, null, null, "webhook-test-b", now);
        await context.Stores.AddAsync(storeB);

        await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Webhook Test Category" });

        await context.Products.AddAsync(new Product(ProductId, "WEBHOOKTEST001", "Webhook Test Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));

        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 1, now));

        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 50m,
            UpdatedAt = now
        });

        var order = new EcommerceOrder(OrderId, StoreId, Guid.Empty, null!, "Webhook Customer", "webhook@test.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 50m, 5m, 55m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items = [
                new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Webhook Test Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)
            ],
            PaymentTransactions = [
                new PaymentTransaction(Guid.NewGuid(), StoreId, "MercadoPago", 55m, PaymentStatus.Pending, now, null, null, null)
            ]
        };
        await context.EcommerceOrders.AddAsync(order);

        await context.SaveChangesAsync();
    }


    /// <summary>
    /// Mirrors <c>WebhookEventProcessingService</c>: process under <c>RunAs(event.StoreId)</c>
    /// while the HTTP factory stays fail-closed (Architect #1038 round 4).
    /// </summary>

    private static async Task<ArggonStores.Shared.Products.EcommerceOrderDto> UpdateStatusUnderStoreAsync(
        IServiceProvider services,
        Guid orderId,
        string status,
        Guid storeId)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        var orders = services.GetRequiredService<ArggonStores.Application.Orders.IOrderService>();
        using (tenant.RunAs(storeId, "test-manual-order-status"))
        {
            return await orders.UpdateOrderStatusAsync(orderId, status, null, storeId);
        }
    }

    private static async Task<ArggonStores.Application.Orders.WebhookEventProcessingResult> ProcessUnderStoreAsync(
        IServiceProvider services,
        WebhookEvent webhookEvent)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        var processor = services.GetRequiredService<ArggonStores.Application.Orders.IWebhookEventProcessor>();
        if (webhookEvent.StoreId is not Guid storeId)
        {
            return await processor.ProcessAsync(webhookEvent);
        }

        using (tenant.RunAs(storeId, "test-webhook-process-event"))
        {
            return await processor.ProcessAsync(webhookEvent);
        }
    }

    private sealed class StubWebhookHttpClient(string content) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            // Echo the requested payment id (GET /v1/payments/{id}) so tests can use
            // several payment ids that all point at the same order.
            var requestedId = request.Url?.Split('?')[0].TrimEnd('/').Split('/').LastOrDefault();
            var body = long.TryParse(requestedId, out _)
                ? content.Replace("\"id\":54321", $"\"id\":{requestedId}", StringComparison.Ordinal)
                : content;
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(200, new Dictionary<string, string>(), body));
        }
    }

    private sealed class MercadoPagoWebhookTestFactory : ProductionTenantTestFactory
    {
        private readonly string _lockConnectionString;
        private readonly bool _cancelBeforeLock;

        public MercadoPagoWebhookTestFactory(string connectionString, bool cancelBeforeLock = false)
            : base(connectionString)
        {
            _lockConnectionString = connectionString;
            _cancelBeforeLock = cancelBeforeLock;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                if (_cancelBeforeLock)
                {
                    var lockConnectionString = _lockConnectionString;
                    services.AddScoped<IOrderRepository>(sp => new CancelBeforeLockOrderRepository(
                        sp.GetRequiredService<PosDbContext>(), lockConnectionString));
                }

                var orderIdStr = OrderId.ToString();
                var paymentResponse = JsonSerializer.Serialize(new
                {
                    id = 54321L,
                    external_reference = orderIdStr,
                    status = "approved",
                    transaction_amount = 55m,
                    currency_id = "ARS",
                    collector_id = long.Parse(TestCollectorId)
                });

                services.AddSingleton(_ => new MercadoPago.Client.Payment.PaymentClient(
                    new StubWebhookHttpClient(paymentResponse)));
            });
        }
    }

    /// <summary>
    /// Commits a cancel on a separate connection right before the first row lock, i.e.
    /// after the service loaded the PendingPayment order (#746 race).
    /// </summary>
    private sealed class CancelBeforeLockOrderRepository(PosDbContext context, string connectionString)
        : ArggonStores.Infrastructure.Repositories.OrderRepository(context)
    {
        private bool _cancelled;

        public override async Task<EcommerceOrderStatus?> LockStatusForUpdateAsync(Guid orderId, Guid storeId, CancellationToken cancellationToken = default)
        {
            if (!_cancelled)
            {
                _cancelled = true;
                var options = new DbContextOptionsBuilder<PosDbContext>().UseNpgsql(connectionString).Options;
                await using var other = new PosDbContext(options);
                await other.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE \"EcommerceOrders\" SET \"Status\" = {(int)EcommerceOrderStatus.Cancelled} WHERE \"Id\" = {orderId}",
                    cancellationToken);
            }

            return await base.LockStatusForUpdateAsync(orderId, storeId, cancellationToken);
        }
    }

    private sealed class ThrowingWebhookEventRepository : IWebhookEventRepository
    {
        public Task<bool> AddAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Simulated database failure.");
        }

        public Task<ArggonStores.Domain.Webhooks.WebhookRequeueResult> RequeueOnNewDeliveryAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyList<WebhookEvent>> ClaimPendingAsync(
            int batchSize,
            DateTime now,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task SaveAsync(CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<bool> SaveOutcomeAsync(WebhookEvent webhookEvent, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyList<WebhookEvent>> ListFailedAsync(Guid storeId, int take, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<WebhookEvent?> GetByIdForStoreAsync(Guid id, Guid storeId, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<int> DeleteProcessedOlderThanAsync(DateTime cutoff, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<bool> TryInsertPlatformSubscriptionInboxAsync(
            string providerReference,
            string rawPayload,
            DateTime createdAtUtc,
            CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }
    }
}
