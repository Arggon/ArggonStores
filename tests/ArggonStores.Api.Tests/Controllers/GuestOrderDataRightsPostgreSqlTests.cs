using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class GuestOrderDataRightsPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<GuestOrderDataRightsPostgreSqlTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string ExportRoute = "/api/storefront/orders/guest/export";
    private const string AnonymizeRoute = "/api/storefront/orders/guest/anonymize";
    private const string ConsentIpAddress = "198.51.100.77";

    private static readonly DateTime OrderConsentedAt = new(2026, 12, 11, 12, 5, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Guid StoreId = Guid.Parse("d1000000-0000-0000-0000-000000000001");
    private const string StoreSubdomain = "guest-data-rights-store";
    private const string StoreName = "Guest Data Rights Store";

    private readonly PostgreSqlDatabaseFixture<GuestOrderDataRightsPostgreSqlTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    public GuestOrderDataRightsPostgreSqlTests(PostgreSqlDatabaseFixture<GuestOrderDataRightsPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest",
                        ["RateLimiting:GuestDataRights:PermitLimit"] = "100",
                        ["RateLimiting:GuestDataRights:WindowMinutes"] = "1"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Export_VerifiedGuestOrder_ReturnsJsonDownloadWithOrderWithdrawalsAndConsents()
    {
        var email = $"guest_export_{Guid.NewGuid():N}@test.com";
        Guid orderId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoreAsync(context);
            var order = await SeedGuestOrderAsync(context, email, EcommerceOrderStatus.Fulfilled);
            orderId = order.Id;
            await SeedWithdrawalAsync(context, orderId, email);
            SeedOrderConsent(context, orderId, customerId: null);
            await context.SaveChangesAsync();
        }

        var response = await PostWithFreshAntiforgeryTokenAsync(ExportRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = $"  {email.ToUpperInvariant()}  "
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"arggonstores-pedido-{orderId:N}.json", response.Content.Headers.ContentDisposition?.FileName);
        Assert.True(response.Headers.TryGetValues("Cache-Control", out var cacheControl));
        Assert.Contains("no-store", cacheControl!.First());

        var rawExport = await response.Content.ReadAsStringAsync();
        var export = JsonSerializer.Deserialize<GuestOrderDataExportDto>(rawExport, JsonOptions);
        Assert.NotNull(export);
        Assert.Equal("arggonstores.guest-order-data-export.v1", export!.SchemaVersion);
        Assert.Equal("Guest Buyer", export.Buyer.FullName);
        Assert.Equal(email, export.Buyer.Email);
        Assert.Equal("555-0200", export.Buyer.Phone);

        var orderRow = Assert.Single(export.Orders);
        Assert.Equal(orderId, orderRow.OrderId);
        Assert.Equal(StoreName, orderRow.StoreName);
        Assert.Equal("Fulfilled", orderRow.Status);
        Assert.Equal(10m, orderRow.SubTotal);
        Assert.Equal(1.3m, orderRow.TaxTotal);
        Assert.Equal(11.3m, orderRow.Total);
        Assert.Equal("Calle Guest 9", orderRow.ShippingAddressLine1);
        Assert.Equal("Depto B", orderRow.Notes);
        var item = Assert.Single(orderRow.Items);
        Assert.Equal("Peras", item.ProductName);
        var payment = Assert.Single(orderRow.Payments);
        Assert.Equal("mercadopago", payment.Provider);
        Assert.Equal(11.3m, payment.Amount);

        var withdrawal = Assert.Single(export.WithdrawalRequests);
        Assert.Equal(orderId, withdrawal.OrderId);
        Assert.Equal(email, withdrawal.BuyerEmail);

        var consent = Assert.Single(export.DataTransferConsents);
        Assert.Equal("Order", consent.SubjectKind);
        Assert.Equal(orderId, consent.OrderId);
        Assert.Equal("2026-12-11", consent.TextVersion);
        Assert.Equal("Hostinger International Ltd.", consent.Provider);
        Assert.Equal("Brasil", consent.Country);

        Assert.DoesNotContain(ConsentIpAddress, rawExport, StringComparison.Ordinal);
        Assert.DoesNotContain("consent-guest-agent", rawExport, StringComparison.Ordinal);
        Assert.DoesNotContain("TextSha256", rawExport, StringComparison.Ordinal);
        Assert.DoesNotContain("guest-token-value", rawExport, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymize_FulfilledGuestOrder_AnonymizesPiiRetainsFiscalRecordsAndRemovesConsents()
    {
        var email = $"guest_anon_{Guid.NewGuid():N}@test.com";
        Guid orderId;
        Guid otherOrderId;
        Guid withdrawalId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoreAsync(context);
            var order = await SeedGuestOrderAsync(context, email, EcommerceOrderStatus.Fulfilled);
            orderId = order.Id;
            var otherOrder = await SeedGuestOrderAsync(context, $"other_{Guid.NewGuid():N}@test.com", EcommerceOrderStatus.Fulfilled);
            otherOrderId = otherOrder.Id;
            var withdrawal = await SeedWithdrawalAsync(context, orderId, email);
            withdrawalId = withdrawal.Id;
            SeedOrderConsent(context, orderId, customerId: null);
            SeedOrderConsent(context, otherOrderId, customerId: null);
            await context.SaveChangesAsync();
        }

        var response = await PostWithFreshAntiforgeryTokenAsync(AnonymizeRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = $" {email.ToUpperInvariant()} "
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        string syntheticEmail;
        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders
                .AsNoTracking()
                .Include(o => o.Items)
                .Include(o => o.PaymentTransactions)
                .SingleAsync(o => o.Id == orderId);

            Assert.Null(order.CustomerId);
            Assert.Equal("Cliente eliminado", order.CustomerName);
            Assert.StartsWith("deleted-", order.CustomerEmail);
            Assert.EndsWith("@deleted.arggonstores.invalid", order.CustomerEmail);
            Assert.Null(order.CustomerPhone);
            Assert.Null(order.ShippingAddressLine1);
            Assert.Null(order.ShippingAddressLine2);
            Assert.Null(order.City);
            Assert.Null(order.StateOrProvince);
            Assert.Null(order.PostalCode);
            Assert.Null(order.Notes);
            Assert.Null(order.OrderToken);
            syntheticEmail = order.CustomerEmail;

            Assert.Equal(EcommerceOrderStatus.Fulfilled, order.Status);
            Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
            Assert.Equal(10m, order.SubTotal);
            Assert.Equal(1.3m, order.TaxTotal);
            Assert.Equal(11.3m, order.Total);
            Assert.NotNull(order.PaidAt);
            Assert.NotNull(order.FulfilledAt);
            Assert.Single(order.Items);
            var payment = Assert.Single(order.PaymentTransactions);
            Assert.Equal(11.3m, payment.Amount);

            var withdrawal = await context.Set<OrderWithdrawalRequest>().AsNoTracking().SingleAsync(w => w.Id == withdrawalId);
            Assert.Equal("Cliente eliminado", withdrawal.BuyerName);
            Assert.StartsWith("deleted-", withdrawal.BuyerEmail);
            Assert.Null(withdrawal.Reason);
            Assert.Equal(WithdrawalRequestStatus.Requested, withdrawal.Status);

            Assert.False(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.OrderId == orderId));
            Assert.True(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.OrderId == otherOrderId));
        }

        var postAnonymizeExport = await PostWithFreshAntiforgeryTokenAsync(ExportRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = email
        });
        Assert.Equal(HttpStatusCode.NotFound, postAnonymizeExport.StatusCode);

        var postAnonymizeSyntheticExport = await PostWithFreshAntiforgeryTokenAsync(ExportRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = syntheticEmail
        });
        Assert.Equal(HttpStatusCode.NotFound, postAnonymizeSyntheticExport.StatusCode);

        var secondAnonymize = await PostWithFreshAntiforgeryTokenAsync(AnonymizeRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = email
        });
        Assert.Equal(HttpStatusCode.NotFound, secondAnonymize.StatusCode);
    }

    [Fact]
    public async Task Anonymize_CancelledGuestOrder_Succeeds_AndRetainsFiscalFields()
    {
        var email = $"guest_cancel_{Guid.NewGuid():N}@test.com";
        Guid orderId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoreAsync(context);
            var order = await SeedGuestOrderAsync(context, email, EcommerceOrderStatus.Cancelled);
            orderId = order.Id;
            await context.SaveChangesAsync();
        }

        var response = await PostWithFreshAntiforgeryTokenAsync(AnonymizeRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = email
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            Assert.Equal("Cliente eliminado", order.CustomerName);
            Assert.Equal(EcommerceOrderStatus.Cancelled, order.Status);
            Assert.Equal(11.3m, order.Total);
        }
    }

    [Theory]
    [InlineData(EcommerceOrderStatus.PendingPayment)]
    [InlineData(EcommerceOrderStatus.Paid)]
    public async Task Anonymize_OrderInProgress_Returns409Conflict_AndLeavesDataUntouched(EcommerceOrderStatus status)
    {
        var email = $"guest_active_{Guid.NewGuid():N}@test.com";
        Guid orderId;
        Guid withdrawalId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoreAsync(context);
            var order = await SeedGuestOrderAsync(context, email, status);
            orderId = order.Id;
            var withdrawal = await SeedWithdrawalAsync(context, orderId, email);
            withdrawalId = withdrawal.Id;
            SeedOrderConsent(context, orderId, customerId: null);
            await context.SaveChangesAsync();
        }

        var response = await PostWithFreshAntiforgeryTokenAsync(AnonymizeRoute, new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = email
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            Assert.Equal(email, order.CustomerEmail);
            Assert.Equal("Guest Buyer", order.CustomerName);
            Assert.NotNull(order.OrderToken);

            var withdrawal = await context.Set<OrderWithdrawalRequest>().AsNoTracking().SingleAsync(w => w.Id == withdrawalId);
            Assert.Equal(email, withdrawal.BuyerEmail);

            Assert.True(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.OrderId == orderId));
        }
    }

    [Fact]
    public async Task ExportAndAnonymize_UnknownOrderWrongEmailOrAccountOwnedOrder_ReturnUniform404()
    {
        var guestEmail = $"guest_uni_{Guid.NewGuid():N}@test.com";
        var accountEmail = $"acct_uni_{Guid.NewGuid():N}@test.com";
        Guid guestOrderId;
        Guid accountOrderId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoreAsync(context);
            var customer = new Customer(Guid.NewGuid(), accountEmail, "hash", "Account Buyer", null);
            context.Customers.Add(customer);
            await context.SaveChangesAsync();

            var guestOrder = await SeedGuestOrderAsync(context, guestEmail, EcommerceOrderStatus.Fulfilled);
            guestOrderId = guestOrder.Id;

            var accountOrder = await SeedGuestOrderAsync(context, accountEmail, EcommerceOrderStatus.Fulfilled);
            accountOrder.SetCustomer(customer.Id);
            accountOrderId = accountOrder.Id;
            SeedOrderConsent(context, accountOrderId, customer.Id);
            await context.SaveChangesAsync();
        }

        GuestOrderDataRequest[] probeRequests =
        [
            new() { OrderId = Guid.NewGuid(), Email = guestEmail },
            new() { OrderId = guestOrderId, Email = "wrong@test.com" },
            new() { OrderId = guestOrderId, Email = string.Empty },
            new() { OrderId = accountOrderId, Email = accountEmail }
        ];

        string? expectedBody = null;
        foreach (var probe in probeRequests)
        {
            foreach (var route in new[] { ExportRoute, AnonymizeRoute })
            {
                var response = await PostWithFreshAntiforgeryTokenAsync(route, probe);
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                var body = await response.Content.ReadAsStringAsync();
                expectedBody ??= body;
                Assert.Equal(expectedBody, body);
            }
        }

        await using (var context = _fixture.CreateContext())
        {
            var guestOrder = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == guestOrderId);
            Assert.Equal(guestEmail, guestOrder.CustomerEmail);
            var accountOrder = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == accountOrderId);
            Assert.Equal(accountEmail, accountOrder.CustomerEmail);
            Assert.NotNull(accountOrder.CustomerId);
            Assert.True(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.OrderId == accountOrderId));
        }
    }

    [Fact]
    public async Task ExportAndAnonymize_WithoutAntiforgeryToken_Return400_AndLeaveOrderUntouched()
    {
        var email = $"guest_no_csrf_{Guid.NewGuid():N}@test.com";
        Guid orderId;
        Guid withdrawalId;

        await using (var context = _fixture.CreateContext())
        {
            await SeedStoreAsync(context);
            var order = await SeedGuestOrderAsync(context, email, EcommerceOrderStatus.Fulfilled);
            orderId = order.Id;
            var withdrawal = await SeedWithdrawalAsync(context, orderId, email);
            withdrawalId = withdrawal.Id;
            SeedOrderConsent(context, orderId, customerId: null);
            await context.SaveChangesAsync();
        }

        var payload = new GuestOrderDataRequest
        {
            OrderId = orderId,
            Email = email
        };

        var exportResponse = await _client.PostAsJsonAsync(ExportRoute, payload);
        Assert.Equal(HttpStatusCode.BadRequest, exportResponse.StatusCode);
        var exportBody = await exportResponse.Content.ReadAsStringAsync();
        Assert.Contains("Missing or invalid antiforgery token.", exportBody, StringComparison.Ordinal);

        var anonymizeResponse = await _client.PostAsJsonAsync(AnonymizeRoute, payload);
        Assert.Equal(HttpStatusCode.BadRequest, anonymizeResponse.StatusCode);
        var anonymizeBody = await anonymizeResponse.Content.ReadAsStringAsync();
        Assert.Contains("Missing or invalid antiforgery token.", anonymizeBody, StringComparison.Ordinal);

        await using (var context = _fixture.CreateContext())
        {
            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            Assert.Equal(email, order.CustomerEmail);
            Assert.Equal("Guest Buyer", order.CustomerName);
            Assert.NotNull(order.OrderToken);

            var withdrawal = await context.Set<OrderWithdrawalRequest>().AsNoTracking().SingleAsync(w => w.Id == withdrawalId);
            Assert.Equal(email, withdrawal.BuyerEmail);

            Assert.True(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.OrderId == orderId));
        }
    }

    private async Task<HttpResponseMessage> PostWithFreshAntiforgeryTokenAsync<T>(string route, T payload)
    {
        using var tokenResponse = await _client.GetAsync("/api/account/antiforgery/token");
        tokenResponse.EnsureSuccessStatusCode();
        var tokenBody = await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>(JsonOptions);
        Assert.NotNull(tokenBody);

        using var request = new HttpRequestMessage(HttpMethod.Post, route)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add(AntiforgeryHeader, tokenBody.Token);
        return await _client.SendAsync(request);
    }

    private static async Task SeedStoreAsync(PosDbContext context)
    {
        if (!await context.Stores.AnyAsync(s => s.Id == StoreId))
        {
            await context.Stores.AddAsync(new Store(
                StoreId, StoreName, "1 Guest St", null, null, null, null, null, null, StoreSubdomain, DateTime.UtcNow));
            await context.SaveChangesAsync();
        }
    }

    private static async Task<EcommerceOrder> SeedGuestOrderAsync(
        PosDbContext context, string email, EcommerceOrderStatus status)
    {
        var now = DateTime.UtcNow;
        var isPaid = status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled;
        var order = new EcommerceOrder(
            Guid.NewGuid(), StoreId, Guid.NewGuid(), $"guest-token-value-{Guid.NewGuid():N}",
            "Guest Buyer", email, "555-0200",
            FulfillmentMethod.Delivery, "Calle Guest 9", "Piso 1", "CABA", "CABA", "1000", "Depto B",
            10m, 1.3m, 11.3m, now,
            status: status,
            paymentStatus: isPaid ? PaymentStatus.Paid : PaymentStatus.Pending,
            paidAt: isPaid ? now : null,
            fulfilledAt: status == EcommerceOrderStatus.Fulfilled ? now : null);
        order.Items.Add(new EcommerceOrderItem(
            Guid.NewGuid(), Guid.NewGuid(), "Peras", "7790005", 5m, 2m, 0.13m, 10m, 1.3m, 11.3m));
        await context.EcommerceOrders.AddAsync(order);

        context.Set<PaymentTransaction>().Add(new PaymentTransaction(
            Guid.NewGuid(), StoreId, order.Id, "mercadopago", 11.3m,
            isPaid ? PaymentStatus.Paid : PaymentStatus.Pending,
            now, providerReference: $"mp-{Guid.NewGuid():N}", completedAt: isPaid ? now : null));

        await context.SaveChangesAsync();
        return order;
    }

    private static async Task<OrderWithdrawalRequest> SeedWithdrawalAsync(
        PosDbContext context, Guid orderId, string email)
    {
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), StoreId, orderId, "Guest Buyer", email,
            $"G{Guid.NewGuid():N}".ToUpperInvariant()[..8], DateTime.UtcNow,
            TimeSpan.FromHours(48), "Arrepentimiento invitado");
        await context.Set<OrderWithdrawalRequest>().AddAsync(withdrawal);
        await context.SaveChangesAsync();
        return withdrawal;
    }

    private static void SeedOrderConsent(PosDbContext context, Guid orderId, Guid? customerId)
    {
        context.DataTransferConsents.Add(DataTransferConsent.ForOrder(
            orderId, StoreId, customerId, "Hostinger International Ltd.", "Brasil", "2026-12-11",
            new string('b', 64), "es-AR", OrderConsentedAt, ConsentIpAddress, "consent-guest-agent"));
    }
}

public class GuestOrderDataRightsRateLimitPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<GuestOrderDataRightsRateLimitPostgreSqlTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string ExportRoute = "/api/storefront/orders/guest/export";
    private const string AnonymizeRoute = "/api/storefront/orders/guest/anonymize";
    private const int ConfiguredPermitLimit = 2;
    private const int DefaultPermitLimit = 5;

    private readonly PostgreSqlDatabaseFixture<GuestOrderDataRightsRateLimitPostgreSqlTests> _fixture;
    private readonly WebApplicationFactory<Program> _configuredFactory;
    private readonly WebApplicationFactory<Program> _defaultFactory;
    private HttpClient _configuredClient = null!;
    private HttpClient _defaultClient = null!;

    public GuestOrderDataRightsRateLimitPostgreSqlTests(
        PostgreSqlDatabaseFixture<GuestOrderDataRightsRateLimitPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _configuredFactory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest",
                        ["RateLimiting:GuestDataRights:PermitLimit"] = ConfiguredPermitLimit.ToString(),
                        ["RateLimiting:GuestDataRights:WindowSeconds"] = "60"
                    });
                });
            });
        _defaultFactory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest"
                    });
                });
            });
    }

    public async Task InitializeAsync()
    {
        _configuredClient = _configuredFactory.CreateClient();
        _defaultClient = _defaultFactory.CreateClient();
        await _fixture.ResetDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        _configuredClient.Dispose();
        _defaultClient.Dispose();
        await _configuredFactory.DisposeAsync();
        await _defaultFactory.DisposeAsync();
    }

    [Fact]
    public async Task GuestEndpoints_ConfiguredLimit_Returns429WithRetryAfter_AndSharesBudgetAcrossExportAndAnonymize()
    {
        var probe = new GuestOrderDataRequest
        {
            OrderId = Guid.NewGuid(),
            Email = "probe@test.com"
        };

        for (var i = 0; i < ConfiguredPermitLimit; i++)
        {
            var response = await PostWithFreshAntiforgeryTokenAsync(_configuredClient, ExportRoute, probe);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        var blockedExport = await PostWithFreshAntiforgeryTokenAsync(_configuredClient, ExportRoute, probe);
        await RateLimitAssertions.AssertTooManyRequestsAsync(blockedExport, assertErrorField: true);

        var blockedAnonymize = await PostWithFreshAntiforgeryTokenAsync(_configuredClient, AnonymizeRoute, probe);
        await RateLimitAssertions.AssertTooManyRequestsAsync(blockedAnonymize, assertErrorField: true);
    }

    [Fact]
    public async Task GuestEndpoints_WithoutAntiforgeryToken_Return400_AndDoNotBypassRateLimit()
    {
        using var client = _configuredFactory.CreateClient();
        var probe = new GuestOrderDataRequest
        {
            OrderId = Guid.NewGuid(),
            Email = "probe-no-csrf@test.com"
        };

        for (var i = 0; i < ConfiguredPermitLimit; i++)
        {
            var response = await client.PostAsJsonAsync(i % 2 == 0 ? ExportRoute : AnonymizeRoute, probe);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        var blockedWithToken = await PostWithFreshAntiforgeryTokenAsync(client, ExportRoute, probe);
        await RateLimitAssertions.AssertTooManyRequestsAsync(blockedWithToken, assertErrorField: true);

        var blockedWithoutToken = await client.PostAsJsonAsync(AnonymizeRoute, probe);
        await RateLimitAssertions.AssertTooManyRequestsAsync(blockedWithoutToken, assertErrorField: true);
    }

    [Fact]
    public async Task GuestEndpoints_DefaultStrictPolicy_EnforcesFiveRequestLimit()
    {
        var probe = new GuestOrderDataRequest
        {
            OrderId = Guid.NewGuid(),
            Email = "probe-default@test.com"
        };

        for (var i = 0; i < DefaultPermitLimit; i++)
        {
            var response = await PostWithFreshAntiforgeryTokenAsync(_defaultClient, ExportRoute, probe);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        var limited = await PostWithFreshAntiforgeryTokenAsync(_defaultClient, AnonymizeRoute, probe);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.Contains("Retry-After"));
    }

    private static async Task<HttpResponseMessage> PostWithFreshAntiforgeryTokenAsync<T>(
        HttpClient client, string route, T payload)
    {
        using var tokenResponse = await client.GetAsync("/api/account/antiforgery/token");
        tokenResponse.EnsureSuccessStatusCode();
        var tokenBody = await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>();
        Assert.NotNull(tokenBody);

        using var request = new HttpRequestMessage(HttpMethod.Post, route)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add(AntiforgeryHeader, tokenBody.Token);
        return await client.SendAsync(request);
    }
}
