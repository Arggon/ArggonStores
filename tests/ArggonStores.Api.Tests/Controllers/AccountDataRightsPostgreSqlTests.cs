using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Account;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

public class AccountDataRightsPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<AccountDataRightsPostgreSqlTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string StrongPassword = "Passw0rd1!";
    private const string ConsentIpAddress = "198.51.100.77";

    private static readonly DateTime AccountConsentedAt = new(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime OrderConsentedAt = new(2026, 12, 11, 12, 5, 0, DateTimeKind.Utc);

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly Guid StoreId = Guid.Parse("d0000000-0000-0000-0000-000000000001");
    private const string StoreSubdomain = "data-rights-store";
    private const string StoreName = "Data Rights Store";

    private readonly PostgreSqlDatabaseFixture<AccountDataRightsPostgreSqlTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private HttpClient _client = null!;

    public AccountDataRightsPostgreSqlTests(PostgreSqlDatabaseFixture<AccountDataRightsPostgreSqlTests> fixture)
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
                        ["RateLimiting:Login:PermitLimit"] = "100",
                        ["RateLimiting:Register:PermitLimit"] = "100"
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
    public async Task Export_IncludesAccountAddressesOrdersPaymentsCartsWithdrawalsAndSessions()
    {
        var email = $"export_{Guid.NewGuid():N}@test.com";
        var auth = await RegisterAsync(email);

        await using (var context = _fixture.CreateContext())
        {
            var customerId = await GetCustomerIdAsync(context, email);
            await SeedStoreAsync(context);
            await SeedAddressAsync(context, customerId);
            var order = await SeedPaidOrderAsync(context, customerId, email, EcommerceOrderStatus.Fulfilled);
            await SeedCartAsync(context, customerId, email);
            await SeedWithdrawalAsync(context, order.Id, email);
            await SeedRefreshTokenAsync(context, customerId, "device-export-active", revoked: false);
            await SeedRefreshTokenAsync(context, customerId, "device-export-revoked", revoked: true);
            SeedConsents(context, customerId, order.Id);
            await context.SaveChangesAsync();
        }

        var response = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/me/export", auth.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var export = await response.Content.ReadFromJsonAsync<CustomerDataExportDto>(JsonOptions);
        Assert.NotNull(export);
        Assert.Equal("arggonstores.customer-data-export.v3", export.SchemaVersion);
        Assert.Equal(email, export.Account.Email);
        Assert.Equal("Data Rights Customer", export.Account.FullName);

        var address = Assert.Single(export.Addresses);
        Assert.Equal("Calle Export 123", address.Line1);
        Assert.True(address.IsDefault);

        var orderRow = Assert.Single(export.Orders);
        Assert.Equal("Fulfilled", orderRow.Status);
        Assert.Equal("Calle Order 9", orderRow.ShippingAddressLine1);
        Assert.Equal("Timbre rojo", orderRow.Notes);
        var item = Assert.Single(orderRow.Items);
        Assert.Equal("Manzanas", item.ProductName);
        var payment = Assert.Single(orderRow.Payments);
        Assert.Equal("mercadopago", payment.Provider);
        Assert.Equal("Paid", payment.Status);
        Assert.Equal(11.3m, payment.Amount);

        var cart = Assert.Single(export.Carts);
        Assert.Equal(StoreName, cart.StoreName);
        var cartItem = Assert.Single(cart.Items);
        Assert.Equal("Yogur", cartItem.ProductName);
        Assert.Equal(2m, cartItem.Quantity);

        var withdrawal = Assert.Single(export.WithdrawalRequests);
        Assert.Equal(orderRow.OrderId, withdrawal.OrderId);
        Assert.Equal(email, withdrawal.BuyerEmail);
        Assert.Equal("Quiero devolver el producto", withdrawal.Reason);
        Assert.Equal(StoreName, withdrawal.StoreName);

        Assert.Contains(export.Sessions, s => s.DeviceFingerprint == "device-export-active");
        Assert.Contains(export.Sessions, s => s.DeviceFingerprint == "device-export-revoked" && s.RevokedAt is not null);

        Assert.Equal(2, export.DataTransferConsents.Count);
        var accountConsent = export.DataTransferConsents[0];
        Assert.Equal("Customer", accountConsent.SubjectKind);
        Assert.Null(accountConsent.OrderId);
        Assert.Equal(AccountConsentedAt, accountConsent.ConsentedAt);
        var orderConsent = export.DataTransferConsents[1];
        Assert.Equal("Order", orderConsent.SubjectKind);
        Assert.Equal(orderRow.OrderId, orderConsent.OrderId);
        Assert.Equal(OrderConsentedAt, orderConsent.ConsentedAt);
        Assert.All(export.DataTransferConsents, consent =>
        {
            Assert.Equal("2026-12-11", consent.TextVersion);
            Assert.Equal("Hostinger International Ltd.", consent.Provider);
            Assert.Equal("Brasil", consent.Country);
        });
        var rawExport = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ConsentIpAddress, rawExport, StringComparison.Ordinal);
        Assert.DoesNotContain("consent-export-agent", rawExport, StringComparison.Ordinal);
        Assert.DoesNotContain("TextSha256", rawExport, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_AnonymizesPersonalDataAcrossTables_AndForgetsSessions()
    {
        var email = $"delete_{Guid.NewGuid():N}@test.com";
        var auth = await RegisterAsync(email);
        Guid customerId;
        Guid orderId;
        Guid cartId;
        Guid withdrawalId;

        await using (var context = _fixture.CreateContext())
        {
            customerId = await GetCustomerIdAsync(context, email);
            await SeedStoreAsync(context);
            await SeedAddressAsync(context, customerId);
            var order = await SeedPaidOrderAsync(context, customerId, email, EcommerceOrderStatus.Fulfilled);
            orderId = order.Id;
            cartId = await SeedCartAsync(context, customerId, email);
            var withdrawal = await SeedWithdrawalAsync(context, order.Id, email);
            withdrawalId = withdrawal.Id;
            await SeedRefreshTokenAsync(context, customerId, "device-delete-active", revoked: false);
            await SeedRefreshTokenAsync(context, customerId, "device-delete-revoked", revoked: true);
            SeedConsents(context, customerId, orderId);
            await context.SaveChangesAsync();
        }

        await using (var context = _fixture.CreateContext())
        {
            Assert.Equal(3, await context.DataTransferConsents.AsNoTracking().CountAsync());
        }

        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/account/me")
        {
            Content = JsonContent.Create(new CustomerDeleteAccountRequest
            {
                Password = StrongPassword,
                Confirmation = email
            })
        };
        deleteRequest.Headers.Authorization = new("Bearer", auth.AccessToken);
        var deleteResponse = await SendWithFreshAntiforgeryTokenAsync(deleteRequest, auth.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        await using (var context = _fixture.CreateContext())
        {
            var customer = await context.Customers.AsNoTracking().SingleAsync(c => c.Id == customerId);
            Assert.False(customer.IsActive);
            Assert.StartsWith("deleted-", customer.Email);
            Assert.Equal("Cuenta eliminada", customer.FullName);
            Assert.Null(customer.Phone);
            Assert.Null(customer.PasswordResetTokenHash);

            Assert.False(await context.CustomerAddresses.AnyAsync(a => a.CustomerId == customerId));

            var order = await context.EcommerceOrders.AsNoTracking().SingleAsync(o => o.Id == orderId);
            Assert.Null(order.CustomerId);
            Assert.Equal("Cliente eliminado", order.CustomerName);
            Assert.StartsWith("deleted-", order.CustomerEmail);
            Assert.Null(order.CustomerPhone);
            Assert.Null(order.ShippingAddressLine1);
            Assert.Null(order.Notes);
            Assert.Null(order.OrderToken);

            var payment = await context.Set<PaymentTransaction>().AsNoTracking().SingleAsync(t => t.EcommerceOrderId == orderId);
            Assert.Equal(11.3m, payment.Amount);

            var cart = await context.EcommerceCarts.AsNoTracking().SingleAsync(c => c.Id == cartId);
            Assert.Null(cart.CustomerId);
            Assert.Null(cart.CustomerEmail);

            var withdrawal = await context.Set<OrderWithdrawalRequest>().AsNoTracking().SingleAsync(w => w.Id == withdrawalId);
            Assert.Equal("Cliente eliminado", withdrawal.BuyerName);
            Assert.StartsWith("deleted-", withdrawal.BuyerEmail);
            Assert.Null(withdrawal.Reason);
            Assert.NotEqual(email, withdrawal.BuyerEmail);
            Assert.Equal(WithdrawalRequestStatus.Requested, withdrawal.Status);

            var tokens = await context.Set<RefreshToken>().AsNoTracking().Where(t => t.CustomerId == customerId).ToListAsync();
            Assert.All(tokens, t => Assert.NotNull(t.RevokedAt));
            Assert.All(tokens, t => Assert.Null(t.DeviceFingerprint));

            Assert.False(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.CustomerId == customerId));
            Assert.False(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.OrderId == orderId));
            Assert.True(await context.DataTransferConsents.AsNoTracking().AnyAsync(c => c.CustomerId != customerId));
        }

        var blockedResponse = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/me", auth.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, blockedResponse.StatusCode);
    }

    [Fact]
    public async Task Delete_WithOrdersInFlight_IsBlocked_AndLeavesDataUntouched()
    {
        var email = $"block_{Guid.NewGuid():N}@test.com";
        var auth = await RegisterAsync(email);
        Guid customerId;
        Guid withdrawalId;

        await using (var context = _fixture.CreateContext())
        {
            customerId = await GetCustomerIdAsync(context, email);
            await SeedStoreAsync(context);
            var order = await SeedPaidOrderAsync(context, customerId, email, EcommerceOrderStatus.PendingPayment);
            var withdrawal = await SeedWithdrawalAsync(context, order.Id, email);
            withdrawalId = withdrawal.Id;
            SeedConsents(context, customerId, order.Id);
            await context.SaveChangesAsync();
        }

        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/account/me")
        {
            Content = JsonContent.Create(new CustomerDeleteAccountRequest
            {
                Password = StrongPassword,
                Confirmation = email
            })
        };
        deleteRequest.Headers.Authorization = new("Bearer", auth.AccessToken);
        var deleteResponse = await SendWithFreshAntiforgeryTokenAsync(deleteRequest, auth.AccessToken);

        Assert.Equal(HttpStatusCode.Conflict, deleteResponse.StatusCode);

        await using (var context = _fixture.CreateContext())
        {
            var customer = await context.Customers.AsNoTracking().SingleAsync(c => c.Id == customerId);
            Assert.True(customer.IsActive);
            Assert.Equal(email, customer.Email);

            var withdrawal = await context.Set<OrderWithdrawalRequest>().AsNoTracking().SingleAsync(w => w.Id == withdrawalId);
            Assert.Equal(email, withdrawal.BuyerEmail);

            Assert.Equal(2, await context.DataTransferConsents.AsNoTracking().CountAsync(c => c.CustomerId == customerId));
        }
    }

    [Fact]
    public async Task Delete_WrongPassword_IsRejected_AndLeavesDataUntouched()
    {
        var email = $"wrongpw_{Guid.NewGuid():N}@test.com";
        var auth = await RegisterAsync(email);

        await using (var context = _fixture.CreateContext())
        {
            var customerId = await GetCustomerIdAsync(context, email);
            await SeedStoreAsync(context);
            var order = await SeedPaidOrderAsync(context, customerId, email, EcommerceOrderStatus.Fulfilled);
            SeedConsents(context, customerId, order.Id);
            await context.SaveChangesAsync();
        }

        var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/api/account/me")
        {
            Content = JsonContent.Create(new CustomerDeleteAccountRequest
            {
                Password = "NotThePassword1",
                Confirmation = email
            })
        };
        deleteRequest.Headers.Authorization = new("Bearer", auth.AccessToken);
        var deleteResponse = await SendWithFreshAntiforgeryTokenAsync(deleteRequest, auth.AccessToken);

        Assert.Equal(HttpStatusCode.BadRequest, deleteResponse.StatusCode);

        await using (var context = _fixture.CreateContext())
        {
            var customer = await context.Customers.AsNoTracking().SingleAsync(c => c.Email == email);
            Assert.True(customer.IsActive);
            Assert.Equal(2, await context.DataTransferConsents.AsNoTracking().CountAsync(c => c.CustomerId == customer.Id));
        }

        var stillAuthorized = await SendAuthorizedAsync(HttpMethod.Get, "/api/account/me", auth.AccessToken);
        Assert.Equal(HttpStatusCode.OK, stillAuthorized.StatusCode);
    }

    private static async Task<Guid> GetCustomerIdAsync(PosDbContext context, string email)
    {
        return await context.Customers.AsNoTracking()
            .Where(c => c.Email == email)
            .Select(c => c.Id)
            .SingleAsync();
    }

    private static async Task SeedStoreAsync(PosDbContext context)
    {
        if (!await context.Stores.AnyAsync(s => s.Id == StoreId))
        {
            await context.Stores.AddAsync(new Store(
                StoreId, StoreName, "1 Data St", null, null, null, null, null, null, StoreSubdomain, DateTime.UtcNow));
            await context.SaveChangesAsync();
        }
    }

    private static async Task SeedAddressAsync(PosDbContext context, Guid customerId)
    {
        context.CustomerAddresses.Add(new CustomerAddress(
            Guid.NewGuid(), customerId, "Casa", "Calle Export 123", null, "CABA", "CABA", "1000", isDefault: true));
        await context.SaveChangesAsync();
    }

    private static async Task<EcommerceOrder> SeedPaidOrderAsync(
        PosDbContext context, Guid customerId, string email, EcommerceOrderStatus status)
    {
        var now = DateTime.UtcNow;
        var order = new EcommerceOrder(
            Guid.NewGuid(), StoreId, Guid.NewGuid(), "guest-token-value",
            "Data Rights Customer", email, "555-0100",
            FulfillmentMethod.Delivery, "Calle Order 9", null, "CABA", "CABA", "1000", "Timbre rojo",
            10m, 1.3m, 11.3m, now,
            status: status,
            paymentStatus: status is EcommerceOrderStatus.Paid or EcommerceOrderStatus.Fulfilled ? PaymentStatus.Paid : PaymentStatus.Pending);
        order.SetCustomer(customerId);
        order.Items.Add(new EcommerceOrderItem(
            Guid.NewGuid(), Guid.NewGuid(), "Manzanas", "7790001", 2.5m, 4m, 0.13m, 10m, 1.3m, 11.3m));
        await context.EcommerceOrders.AddAsync(order);

        context.Set<PaymentTransaction>().Add(new PaymentTransaction(
            Guid.NewGuid(), StoreId, order.Id, "mercadopago", 11.3m, PaymentStatus.Paid,
            now, providerReference: $"mp-{Guid.NewGuid():N}", completedAt: now));

        await context.SaveChangesAsync();
        return order;
    }

    private static async Task<Guid> SeedCartAsync(PosDbContext context, Guid customerId, string email)
    {
        var now = DateTime.UtcNow;
        var cart = new EcommerceCart(Guid.NewGuid(), StoreId, now, email, 10m, 1.3m, 11.3m, now);
        cart.Items.Add(new EcommerceCartItem(
            Guid.NewGuid(), Guid.NewGuid(), "Yogur", "7790002", 5m, 2m, 0.13m, 10m, 1.3m, 11.3m));
        cart.Customer = await context.Customers.SingleAsync(c => c.Id == customerId);
        await context.EcommerceCarts.AddAsync(cart);
        await context.SaveChangesAsync();
        return cart.Id;
    }

    private static async Task<OrderWithdrawalRequest> SeedWithdrawalAsync(
        PosDbContext context, Guid orderId, string email)
    {
        var withdrawal = new OrderWithdrawalRequest(
            Guid.NewGuid(), StoreId, orderId, "Data Rights Customer", email,
            $"W{Guid.NewGuid():N}".ToUpperInvariant()[..8], DateTime.UtcNow,
            TimeSpan.FromHours(48), "Quiero devolver el producto");
        await context.Set<OrderWithdrawalRequest>().AddAsync(withdrawal);
        await context.SaveChangesAsync();
        return withdrawal;
    }

    private static void SeedConsents(PosDbContext context, Guid customerId, Guid orderId)
    {
        var otherCustomer = new Customer(Guid.NewGuid(), $"other_{Guid.NewGuid():N}@test.com", "hash", "Other Shopper", null);
        context.Customers.Add(otherCustomer);
        context.DataTransferConsents.AddRange(
            DataTransferConsent.ForOrder(
                orderId, StoreId, customerId, "Hostinger International Ltd.", "Brasil", "2026-12-11",
                new string('b', 64), "es-AR", OrderConsentedAt, ConsentIpAddress, "consent-export-agent"),
            DataTransferConsent.ForCustomer(
                customerId, "Hostinger International Ltd.", "Brasil", "2026-12-11",
                new string('a', 64), "es-AR", AccountConsentedAt, ConsentIpAddress, "consent-export-agent"),
            DataTransferConsent.ForCustomer(
                otherCustomer.Id, "Hostinger International Ltd.", "Brasil", "2026-12-11",
                new string('c', 64), "es-AR", AccountConsentedAt, ConsentIpAddress, "consent-export-agent"));
    }

    private static async Task SeedRefreshTokenAsync(
        PosDbContext context, Guid customerId, string deviceFingerprint, bool revoked)
    {
        var now = DateTime.UtcNow;
        context.Set<RefreshToken>().Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            SubjectType = RefreshTokenSubjectType.Customer,
            TokenHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes($"{deviceFingerprint}-{Guid.NewGuid():N}"))),
            ExpiresAt = now.AddDays(7),
            CreatedAt = now,
            RevokedAt = revoked ? now : null,
            DeviceFingerprint = deviceFingerprint
        });
        await context.SaveChangesAsync();
    }

    private async Task<CustomerAuthResponse> RegisterAsync(string email)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
        {
            Content = JsonContent.Create(new CustomerRegisterRequest
            {
                Email = email,
                Password = StrongPassword,
                FullName = "Data Rights Customer"
            })
        };
        request.Headers.Authorization = new("Bearer", string.Empty);
        var response = await SendWithFreshAntiforgeryTokenAsync(request);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        return auth;
    }

    private async Task<HttpResponseMessage> SendWithFreshAntiforgeryTokenAsync(HttpRequestMessage request, string? bearerToken = null)
    {
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        if (!string.IsNullOrEmpty(bearerToken))
        {
            tokenRequest.Headers.Authorization = new("Bearer", bearerToken);
        }

        var tokenResponse = await _client.SendAsync(tokenRequest);
        tokenResponse.EnsureSuccessStatusCode();
        var tokenBody = await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>(JsonOptions);
        Assert.NotNull(tokenBody);

        request.Headers.Remove(AntiforgeryHeader);
        request.Headers.Add(AntiforgeryHeader, tokenBody.Token);
        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(HttpMethod method, string url, string bearerToken)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new("Bearer", bearerToken);
        return await _client.SendAsync(request);
    }
}
