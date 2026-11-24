using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Webhooks;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArggonStores.Tests.Controllers;

public class MercadoPagoRefundWebhookE2ETests : IClassFixture<PostgreSqlDatabaseFixture<MercadoPagoRefundWebhookE2ETests>>, IAsyncLifetime
{
    private const string WebhookSecret = "e2e_refund_webhook_secret";
    private const string AccessToken = "TEST_ACCESS_TOKEN_E2E";
    private const string CollectorId = "246813579";
    private const string PaymentId = "823001";

    private static readonly WebhookRequeueOptions Defaults = new();

    private static readonly Guid OrderId = Guid.Parse("82300000-0000-0000-0000-000000000001");
    private static readonly Guid StoreId = Guid.Parse("82300000-0000-0000-0000-000000000002");
    private static readonly Guid ProductId = Guid.Parse("82300000-0000-0000-0000-000000000003");
    private static readonly Guid CategoryId = Guid.Parse("82300000-0000-0000-0000-000000000004");

    private readonly PostgreSqlDatabaseFixture<MercadoPagoRefundWebhookE2ETests> _fixture;
    private readonly PaymentTruth _truth = new();
    private readonly E2EFactory _factory;
    private HttpClient _client = null!;
    private int _notificationId = 1000;

    public MercadoPagoRefundWebhookE2ETests(PostgreSqlDatabaseFixture<MercadoPagoRefundWebhookE2ETests> fixture)
    {
        _fixture = fixture;
        _factory = new E2EFactory(fixture.ConnectionString, _truth);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
        await SeedAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task ApproveThenRefund_SamePaymentId_RefundsOrderAndRestoresStockOnce_ReplayIsNoOp()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        var (paid, _) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Paid, paid.Status);
        Assert.Equal(99m, await StockAsync());

        var refundBody = await DeliverAndDrainAsync("refunded", 55m);

        var (order, rows) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.NotNull(order.StockRestoredAt);
        Assert.True(order.NeedsAttention);
        Assert.Equal(OrderAttentionReason.Refunded, order.AttentionReason);
        Assert.NotNull(order.AttentionRaisedAt);
        var row = Assert.Single(rows, r => r.ProviderPaymentId == PaymentId);
        Assert.Equal(PaymentStatus.Refunded, row.Status);
        Assert.Equal(55m, row.RefundedAmount);
        Assert.Equal(100m, await StockAsync());
        Assert.Single(await RestoreMovementsAsync());
        var raisedAt = order.AttentionRaisedAt;

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(refundBody)).StatusCode);
        var stored = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Processed, stored.Status);
        await DrainAsync();

        var (replayed, _) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Refunded, replayed.Status);
        Assert.Equal(raisedAt, replayed.AttentionRaisedAt);
        Assert.Equal(100m, await StockAsync());
        Assert.Single(await RestoreMovementsAsync());
    }

    [Fact]
    public async Task ChargebackAfterRefund_SamePaymentId_EscalatesFlagWithoutSecondRestore()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        await DeliverAndDrainAsync("refunded", 55m);
        await DeliverAndDrainAsync("charged_back", 55m);

        var (order, rows) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(OrderAttentionReason.ChargedBack, order.AttentionReason);
        Assert.Equal("charged_back", Assert.Single(rows, r => r.ProviderPaymentId == PaymentId).ProviderStatus);
        Assert.Equal(100m, await StockAsync());
        Assert.Single(await RestoreMovementsAsync());
        Assert.Equal(WebhookEventStatus.Processed, (await SingleEventAsync()).Status);
    }

    [Fact]
    public async Task NewDelivery_WhileEventIsProcessing_DoesNotStealLease_RequeuesAfterItFinishes()
    {
        _truth.Status = "approved";
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody("payment.created"))).StatusCode);
        WebhookEvent workerA;
        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            workerA = Assert.Single(await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5)));
        }

        var claimed = await SingleEventAsync();

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody())).StatusCode);

        var flagged = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Processing, flagged.Status);
        Assert.Equal(claimed.LockedUntil, flagged.LockedUntil);
        Assert.True(flagged.RequeueRequested);
        Assert.Equal(1, flagged.RequeueCount);

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            Assert.Empty(await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5)));
            var another = new WebhookEvent(Guid.NewGuid(), flagged.Provider, PaymentId, NextBody(), DateTime.UtcNow, flagged.StoreId);
            Assert.Equal(WebhookRequeueResult.Coalesced, await repository.RequeueOnNewDeliveryAsync(another));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
            var processor = scope.ServiceProvider.GetRequiredService<IWebhookEventProcessor>();
            using (tenant.RunAs(workerA.StoreId!.Value, "test-webhook-process-event"))
            {
                Assert.True((await processor.ProcessAsync(workerA)).Succeeded, workerA.LastError);
            }
        }

        var requeued = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Pending, requeued.Status);
        Assert.False(requeued.RequeueRequested);
        Assert.Null(requeued.LockedUntil);
        Assert.NotNull(requeued.NextRetryAt);
        Assert.Equal(EcommerceOrderStatus.Paid, (await LoadAsync()).Order.Status);

        _truth.Status = "refunded";
        _truth.Refunded = 55m;
        await ExpireCooldownAsync();
        await DrainAsync();

        var (order, _) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(100m, await StockAsync());
        Assert.Single(await RestoreMovementsAsync());
    }

    [Fact]
    public async Task NewDelivery_ByteOnlyDifference_SameIdAndAction_IsNotRequeued()
    {
        var body = await DeliverAndDrainAsync("approved", 0m, "payment.created");
        var processed = await SingleEventAsync();
        await ExpireCooldownAsync();

        using var parsed = JsonDocument.Parse(body);
        var id = parsed.RootElement.GetProperty("id").GetRawText();
        var reordered = $"{{ \"data\" : {{ \"id\" : \"{PaymentId}\" }},\n  \"action\": \"payment.created\", \"topic\": \"payment\", \"id\": {id} }}";
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(reordered)).StatusCode);

        var stored = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Processed, stored.Status);
        Assert.Equal(processed.RawPayload, stored.RawPayload);
        Assert.Equal(0, stored.RequeueCount);
    }

    [Fact]
    public async Task NewDelivery_InsideCooldown_IsDeferred_AndFurtherDeliveriesCoalesce()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        var processed = await SingleEventAsync();

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody())).StatusCode);
        var deferred = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Pending, deferred.Status);
        Assert.Equal(1, deferred.RequeueCount);
        Assert.NotNull(deferred.NextRetryAt);
        Assert.True(deferred.NextRetryAt >= processed.UpdatedAt!.Value.Add(Defaults.Cooldown).AddMilliseconds(-1));

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            Assert.Empty(await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5)));
        }

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody())).StatusCode);
        }

        var coalesced = await SingleEventAsync();
        Assert.Equal(1, coalesced.RequeueCount);
        Assert.Equal(deferred.RawPayload, coalesced.RawPayload);
        Assert.Equal(deferred.NextRetryAt, coalesced.NextRetryAt);
    }

    [Fact]
    public async Task AtRequeueCap_RefundStatusChange_IsStillProcessed_AndResetsCap()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        await SetRequeueCountAsync(Defaults.MaxRequeuesPerEvent);
        var atCap = await SingleEventAsync();

        _factory.Logs.Clear();
        _truth.Status = "refunded";
        _truth.Refunded = 55m;
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody())).StatusCode);

        var throttled = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Pending, throttled.Status);
        Assert.Equal(Defaults.MaxRequeuesPerEvent, throttled.RequeueCount);
        Assert.True(throttled.NextRetryAt >= atCap.UpdatedAt!.Value.Add(Defaults.CappedInterval).AddMilliseconds(-1));
        Assert.Contains(_factory.Logs, l => l.Level == LogLevel.Warning && l.Message.Contains("requeue cap"));

        await ExpireCooldownAsync();
        await DrainAsync();

        var (order, _) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Refunded, order.Status);
        Assert.Equal(100m, await StockAsync());
        Assert.Single(await RestoreMovementsAsync());
        var processed = await SingleEventAsync();
        Assert.Equal(0, processed.RequeueCount);
        Assert.NotEqual(atCap.LastProviderState, processed.LastProviderState);

        await DeliverAndDrainAsync("charged_back", 55m);
        Assert.Equal(OrderAttentionReason.ChargedBack, (await LoadAsync()).Order.AttentionReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AtRequeueCap_UnchangedStatus_StaysCapped(bool variedBody)
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        await SetRequeueCountAsync(Defaults.MaxRequeuesPerEvent);
        var atCap = await SingleEventAsync();
        Assert.NotNull(atCap.LastProviderState);

        for (var i = 0; i < 3; i++)
        {
            var body = NextBody();
            if (variedBody)
            {
                body = body.Insert(1, $" \"pad{i}\": \"{new string('x', i + 1)}\",\n ");
            }

            Assert.Equal(HttpStatusCode.OK, (await PostAsync(body)).StatusCode);
            var throttled = await SingleEventAsync();
            Assert.Equal(WebhookEventStatus.Pending, throttled.Status);
            Assert.True(throttled.NextRetryAt > DateTime.UtcNow.Add(Defaults.Cooldown));

            await ExpireCooldownAsync();
            await DrainAsync();

            var stored = await SingleEventAsync();
            Assert.Equal(Defaults.MaxRequeuesPerEvent, stored.RequeueCount);
            Assert.Equal(atCap.LastProviderState, stored.LastProviderState);
        }

        Assert.Equal(EcommerceOrderStatus.Paid, (await LoadAsync()).Order.Status);
    }

    [Fact]
    public async Task ParallelDeliveries_OneBelowCap_OnlyOneRequeueWins_AndCountNeverExceedsCap()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        await SetRequeueCountAsync(Defaults.MaxRequeuesPerEvent - 1);
        await ExpireCooldownAsync();

        var results = await ParallelRequeueAsync(8);

        Assert.Equal(1, results.Count(r => r == WebhookRequeueResult.Requeued));
        Assert.DoesNotContain(WebhookRequeueResult.Deferred, results);
        Assert.Equal(Defaults.MaxRequeuesPerEvent, (await SingleEventAsync()).RequeueCount);
    }

    [Fact]
    public async Task ParallelDeliveries_InsideCooldown_OneDeferredRequeue_RestCoalesce()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        var processed = await SingleEventAsync();

        var results = await ParallelRequeueAsync(8);

        Assert.Equal(1, results.Count(r => r == WebhookRequeueResult.Requeued));
        Assert.All(results.Where(r => r != WebhookRequeueResult.Requeued), r => Assert.True(r is WebhookRequeueResult.Coalesced or WebhookRequeueResult.Contended, r.ToString()));
        var stored = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Pending, stored.Status);
        Assert.Equal(1, stored.RequeueCount);
        Assert.True(stored.NextRetryAt >= processed.UpdatedAt!.Value.Add(Defaults.Cooldown).AddMilliseconds(-1));
    }

    [Fact]
    public async Task NewDelivery_ForAnotherStoresEvent_ChangesNothing()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        await ExpireCooldownAsync();
        var processed = await SingleEventAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            var foreign = new WebhookEvent(Guid.NewGuid(), processed.Provider, PaymentId, NextBody(), DateTime.UtcNow, Guid.NewGuid());
            Assert.Equal(WebhookRequeueResult.NotEligible, await repository.RequeueOnNewDeliveryAsync(foreign));
        }

        var stored = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Processed, stored.Status);
        Assert.Equal(processed.RawPayload, stored.RawPayload);
        Assert.Equal(processed.UpdatedAt, stored.UpdatedAt);
        Assert.Equal(0, stored.RequeueCount);
    }

    [Fact]
    public async Task OversizedBody_IsRejectedBeforeParsing_AndStoresNothing()
    {
        var padding = new string(' ', WebhookRequeuePolicy.MaxBodyBytes);
        var body = NextBody("payment.created").Insert(1, padding);

        var response = await PostAsync(body);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.False(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task OversizedChunkedBody_WithoutContentLength_Returns413_AndStoresNothing()
    {
        var padding = new string(' ', WebhookRequeuePolicy.MaxBodyBytes);
        var body = NextBody("payment.created").Insert(1, padding);

        var response = await PostAsync(ChunkedContent(body));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.False(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task ChunkedBody_WithinLimit_IsProcessed()
    {
        var response = await PostAsync(ChunkedContent(NextBody("payment.created")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.True(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task ChunkedBody_ExactlyAtMaxBodyBytes_Returns200_AndStoresEvent()
    {
        var response = await PostAsync(ChunkedContent(ExactBody(WebhookRequeuePolicy.MaxBodyBytes)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.True(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task ChunkedBody_OneByteOverMaxBodyBytes_Returns413_AndStoresNothing()
    {
        var response = await PostAsync(ChunkedContent(ExactBody(WebhookRequeuePolicy.MaxBodyBytes + 1)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.False(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task ContentLengthBody_ExactlyAtMaxBodyBytes_Returns200_AndStoresEvent()
    {
        var response = await PostAsync(ExactBody(WebhookRequeuePolicy.MaxBodyBytes));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.True(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task ContentLengthBody_OneByteOverMaxBodyBytes_Returns413_AndStoresNothing()
    {
        var response = await PostAsync(ExactBody(WebhookRequeuePolicy.MaxBodyBytes + 1));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        await using var context = _fixture.CreateContext();
        Assert.False(await context.WebhookEvents.AnyAsync(e => e.ProviderReference == PaymentId));
    }

    [Fact]
    public async Task NewDelivery_ForFailedEvent_LeavesItFailed()
    {
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody("payment.created"))).StatusCode);
        await using (var context = _fixture.CreateContext())
        {
            await context.WebhookEvents
                .Where(e => e.ProviderReference == PaymentId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.Status, WebhookEventStatus.Failed)
                    .SetProperty(e => e.LastError, "dead-lettered"));
        }

        var failed = await SingleEventAsync();
        var newBody = NextBody();
        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            var delivery = new WebhookEvent(Guid.NewGuid(), failed.Provider, PaymentId, newBody, DateTime.UtcNow, failed.StoreId);
            Assert.Equal(WebhookRequeueResult.NotEligible, await repository.RequeueOnNewDeliveryAsync(delivery));
        }

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody())).StatusCode);

        var stored = await SingleEventAsync();
        Assert.Equal(failed.Id, stored.Id);
        Assert.Equal(WebhookEventStatus.Failed, stored.Status);
        Assert.Equal(failed.RawPayload, stored.RawPayload);
        Assert.Equal("dead-lettered", stored.LastError);
    }

    [Fact]
    public async Task RefundAfterApprovalEventDeadLettered_DoesNotReviveIt_UntilManualRequeue()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        Assert.Equal(EcommerceOrderStatus.Paid, (await LoadAsync()).Order.Status);
        await using (var context = _fixture.CreateContext())
        {
            await context.WebhookEvents
                .Where(e => e.ProviderReference == PaymentId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(e => e.Status, WebhookEventStatus.Failed)
                    .SetProperty(e => e.LastError, "dead-lettered"));
        }

        _truth.Status = "refunded";
        _truth.Refunded = 55m;
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(NextBody())).StatusCode);
        await DrainAsync();

        var stored = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Failed, stored.Status);
        Assert.Equal("dead-lettered", stored.LastError);
        var (order, _) = await LoadAsync();
        Assert.Equal(EcommerceOrderStatus.Paid, order.Status);
        Assert.Null(order.StockRestoredAt);
        Assert.Equal(99m, await StockAsync());
        Assert.Empty(await RestoreMovementsAsync());

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            var failed = await repository.GetByIdForStoreAsync(stored.Id, StoreId);
            Assert.NotNull(failed);
            failed.Requeue();
            await repository.SaveAsync();
        }

        await DrainAsync();
        Assert.Equal(WebhookEventStatus.Processed, (await SingleEventAsync()).Status);
        Assert.Equal(EcommerceOrderStatus.Refunded, (await LoadAsync()).Order.Status);
        Assert.Equal(100m, await StockAsync());
        Assert.Single(await RestoreMovementsAsync());
    }

    [Fact]
    public async Task RequeueOnNewDelivery_IdenticalPayload_IsNotRequeued()
    {
        await DeliverAndDrainAsync("approved", 0m, "payment.created");
        var processed = await SingleEventAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            var replay = new WebhookEvent(Guid.NewGuid(), processed.Provider, PaymentId, processed.RawPayload, DateTime.UtcNow, processed.StoreId);
            Assert.Equal(WebhookRequeueResult.Duplicate, await repository.RequeueOnNewDeliveryAsync(replay));
        }

        var stored = await SingleEventAsync();
        Assert.Equal(WebhookEventStatus.Processed, stored.Status);
        Assert.Equal(processed.ProcessedAt, stored.ProcessedAt);
    }

    private async Task<string> DeliverAndDrainAsync(string status, decimal refunded, string action = "payment.updated")
    {
        _truth.Status = status;
        _truth.Refunded = refunded;
        var body = NextBody(action);
        await ExpireCooldownAsync();
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(body)).StatusCode);
        Assert.Equal(WebhookEventStatus.Pending, (await SingleEventAsync()).Status);
        await DrainAsync();
        Assert.Equal(WebhookEventStatus.Processed, (await SingleEventAsync()).Status);
        return body;
    }

    private async Task DrainAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            using (var scope = _factory.Services.CreateScope())
            {
                var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
                var processor = scope.ServiceProvider.GetRequiredService<IWebhookEventProcessor>();
                var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
                foreach (var claimed in await repository.ClaimPendingAsync(10, DateTime.UtcNow, TimeSpan.FromMinutes(5)))
                {
                    if (claimed.StoreId is Guid storeId)
                    {
                        using (tenant.RunAs(storeId, "test-webhook-process-event"))
                        {
                            var result = await processor.ProcessAsync(claimed);
                            Assert.True(result.Succeeded, claimed.LastError);
                        }
                    }
                    else
                    {
                        var result = await processor.ProcessAsync(claimed);
                        Assert.True(result.Succeeded, claimed.LastError);
                    }
                }
            }

            var stored = await SingleEventAsync();
            if (stored.Status is WebhookEventStatus.Processed or WebhookEventStatus.Failed)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Webhook event was not processed.");
    }

    private async Task SetRequeueCountAsync(int count)
    {
        await using var context = _fixture.CreateContext();
        await context.WebhookEvents
            .Where(e => e.ProviderReference == PaymentId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.RequeueCount, count));
    }

    private async Task<WebhookRequeueResult[]> ParallelRequeueAsync(int count)
    {
        var stored = await SingleEventAsync();
        var bodies = Enumerable.Range(0, count).Select(_ => NextBody()).ToArray();
        using var start = new ManualResetEventSlim(false);
        var tasks = bodies.Select(body => Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IWebhookEventRepository>();
            var delivery = new WebhookEvent(Guid.NewGuid(), stored.Provider, PaymentId, body, DateTime.UtcNow, stored.StoreId);
            start.Wait();
            return await repository.RequeueOnNewDeliveryAsync(delivery);
        })).ToArray();
        start.Set();
        return await Task.WhenAll(tasks);
    }

    private async Task ExpireCooldownAsync()
    {
        var aged = DateTime.UtcNow.Subtract(Defaults.CappedInterval).AddSeconds(-5);
        await using var context = _fixture.CreateContext();
        await context.WebhookEvents
            .Where(e => e.ProviderReference == PaymentId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.UpdatedAt, aged)
                .SetProperty(e => e.NextRetryAt, e => e.NextRetryAt == null ? null : aged));
    }

    private string NextBody(string action = "payment.updated")
    {
        var id = Interlocked.Increment(ref _notificationId);
        return $"{{\"id\":{id},\"topic\":\"payment\",\"action\":\"{action}\",\"data\":{{\"id\":\"{PaymentId}\"}}}}";
    }

    private string ExactBody(int totalBytes)
    {
        var body = NextBody("payment.created");
        var padding = totalBytes - Encoding.UTF8.GetByteCount(body);
        Assert.True(padding >= 0);
        var exactBody = body.Insert(1, new string(' ', padding));
        Assert.Equal(totalBytes, Encoding.UTF8.GetByteCount(exactBody));
        return exactBody;
    }

    private static HttpContent ChunkedContent(string body)
    {
        var content = new StreamContent(new UnseekableStream(Encoding.UTF8.GetBytes(body)));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        content.Headers.ContentLength = null;
        return content;
    }

    private sealed class UnseekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;
    }

    private Task<HttpResponseMessage> PostAsync(string body) =>
        PostAsync(new StringContent(body, Encoding.UTF8, "application/json"));

    private async Task<HttpResponseMessage> PostAsync(HttpContent content)
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var manifest = $"id:{PaymentId};request-id:req-e2e;ts:{ts};";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(WebhookSecret));
        var signature = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();

        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/webhooks/mercadopago?data.id={PaymentId}&cliente={StoreId}")
        {
            Content = content,
        };
        request.Headers.Add("x-signature", $"ts={ts},v1={signature}");
        request.Headers.Add("x-request-id", "req-e2e");
        return await _client.SendAsync(request);
    }

    private async Task<WebhookEvent> SingleEventAsync()
    {
        await using var context = _fixture.CreateContext();
        return await context.WebhookEvents.AsNoTracking().SingleAsync(e => e.ProviderReference == PaymentId);
    }

    private async Task<(EcommerceOrder Order, List<PaymentTransaction> Rows)> LoadAsync()
    {
        await using var context = _fixture.CreateContext();
        var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == OrderId);
        var rows = await context.PaymentTransactions.AsNoTracking().Where(t => t.EcommerceOrderId == OrderId).ToListAsync();
        return (order, rows);
    }

    private async Task<decimal> StockAsync()
    {
        await using var context = _fixture.CreateContext();
        return await context.StoreInventories.AsNoTracking()
            .Where(i => i.StoreId == StoreId && i.ProductId == ProductId).Select(i => i.Stock).SingleAsync();
    }

    private async Task<List<StockMovement>> RestoreMovementsAsync()
    {
        await using var context = _fixture.CreateContext();
        return await context.StockMovements.AsNoTracking()
            .Where(m => m.EcommerceOrderId == OrderId && m.Reason == StockMovementReason.OrderStockRestore)
            .ToListAsync();
    }

    private async Task SeedAsync()
    {
        var now = DateTime.UtcNow;
        await using var context = _fixture.CreateContext();
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();

        context.Stores.Add(new Store(StoreId, "Refund E2E Store", "823 Refund Ave", null, null, null, null, null, null, "refund-e2e", now));
        context.Categories.Add(new Category { Id = CategoryId, Name = "Refund E2E Category" });
        context.Products.Add(new Product(ProductId, "REFUNDE2E001", "Refund E2E Product", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        context.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 1, now));
        context.StoreProductPrices.Add(new StoreProductPrice { Id = Guid.NewGuid(), StoreId = StoreId, ProductId = ProductId, Price = 50m, UpdatedAt = now });

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: await protector.EncryptAsync(AccessToken),
            publicKey: "TEST_PUBLIC_KEY_E2E",
            webhookSecretEncrypted: await protector.EncryptAsync(WebhookSecret),
            mode: "sandbox",
            collectorId: CollectorId,
            userId: CollectorId,
            refreshTokenEncrypted: null);
        context.StoreSettings.Add(settings);

        context.EcommerceOrders.Add(new EcommerceOrder(OrderId, StoreId, Guid.Empty, null!, "Refund E2E Customer", "refund-e2e@test.com", null, FulfillmentMethod.Pickup, null, null, null, null, null, null, 50m, 5m, 55m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items = [new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Refund E2E Product", "", 50m, 1m, 0.10m, 50m, 5m, 55m)],
            PaymentTransactions = [new PaymentTransaction(Guid.NewGuid(), StoreId, "MercadoPago", 55m, PaymentStatus.Pending, now, null, null, null)],
        });

        await context.SaveChangesAsync();
    }

    private sealed class PaymentTruth
    {
        public volatile string Status = "approved";
        public decimal Refunded;
    }

    private sealed class TruthHttpClient(PaymentTruth truth) : MercadoPago.Http.IHttpClient
    {
        public Task<MercadoPago.Http.MercadoPagoResponse> SendAsync(
            MercadoPago.Http.MercadoPagoRequest request,
            MercadoPago.Http.IRetryStrategy retryStrategy,
            CancellationToken cancellationToken)
        {
            var body = JsonSerializer.Serialize(new
            {
                id = long.Parse(PaymentId),
                external_reference = OrderId.ToString(),
                status = truth.Status,
                transaction_amount = 55m,
                transaction_amount_refunded = truth.Refunded,
                currency_id = "ARS",
                collector_id = long.Parse(CollectorId),
            });
            return Task.FromResult(new MercadoPago.Http.MercadoPagoResponse(200, new Dictionary<string, string>(), body));
        }
    }

    private sealed class E2EFactory(string connectionString, PaymentTruth truth) : ProductionTenantTestFactory(connectionString)
    {
        public System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> Logs { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(_ => new MercadoPago.Client.Payment.PaymentClient(new TruthHttpClient(truth)));
                services.AddSingleton<ILoggerProvider>(new CapturingLoggerProvider(Logs));
            });
        }
    }

    private sealed class CapturingLoggerProvider(System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> logs) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(logs);

        public void Dispose()
        {
        }
    }

    private sealed class CapturingLogger(System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> logs) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            logs.Enqueue((logLevel, formatter(state, exception)));
    }
}
