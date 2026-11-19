using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Stores;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.CashShift;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// PostgreSQL-backed tests for cash pickup orders (task-pickup-cash-payment):
/// creation with PaymentMethod=Cash (no MercadoPago transaction), the
/// cash+delivery validation error, the Card default for bodies without the
/// field, the payment-preference refusal for Cash orders, and the POS mark-paid
/// path — the Sale carries the order's PaymentMethod and a Cash collection
/// requires an open shift and records into it (exactly like a POS cash sale).
/// The stock deduction inside the Paid transition needs real PostgreSQL (same
/// reason as OrderPaidBehaviorPostgreSqlTests).
/// </summary>
public class OrderCashPaymentPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderCashPaymentPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000002");
    private static readonly Guid ManagerUserId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000003");
    private static readonly Guid ProductMilkId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000004");
    private static readonly Guid CartWithItemsId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000006");
    private const string StoreSubdomain = "cash-order-test-store";
    private const decimal OpeningBalance = 100m;

    private readonly PostgreSqlDatabaseFixture<OrderCashPaymentPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OrderCashPaymentPostgreSqlTests(PostgreSqlDatabaseFixture<OrderCashPaymentPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new TestingPlatformTenantTestFactory(fixture.ConnectionString));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
    }

    // ── Creation ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateOrder_CashPickup_PersistsCashMethod_WithoutPaymentTransaction()
    {
        var order = await CreateOrderViaApiAsync("Cash", "Pickup");
        Assert.NotNull(order);

        // The anonymous wire payload must carry the method: the storefront client
        // deserializes THIS response into EcommerceOrderDto, and a missing field
        // falls back to "Card" — which made the confirmation offer "Pagar ahora"
        // for cash orders (bug-cash-confirmation-anonymous-dto).
        Assert.Equal("Cash", order!.PaymentMethod);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var stored = await db.EcommerceOrders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == order!.Id);

        Assert.Equal(PaymentMethod.Cash, stored.PaymentMethod);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, stored.Status);
        // The order has NO MercadoPago transaction: nothing to pay online, the
        // cash is collected at the counter.
        Assert.Empty(stored.PaymentTransactions);
    }

    [Fact]
    public async Task CreateOrder_CashDelivery_Returns400()
    {
        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Cash Delivery",
            CustomerEmail = "cash-delivery@test.com",
            FulfillmentMethod = "Delivery",
            PaymentMethod = "Cash"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        Assert.Equal(0, await db.EcommerceOrders.CountAsync());
    }

    [Fact]
    public async Task CreateOrder_InvalidPaymentMethod_Returns400()
    {
        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Invalid Method",
            CustomerEmail = "invalid@test.com",
            FulfillmentMethod = "Pickup",
            PaymentMethod = "Crypto"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreateOrder_WithoutPaymentMethod_DefaultsCard_WithMercadoPagoTransaction()
    {
        // Regression: bodies without the new field behave byte-identically to
        // before — Card order with a pending MercadoPago transaction. The
        // payload deliberately omits paymentMethod entirely (the shared record's
        // "Card" default would mask the server-side default otherwise).
        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new
        {
            cartId = CartWithItemsId,
            customerName = "Legacy Body",
            customerEmail = "legacy@test.com",
            fulfillmentMethod = "Pickup"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var stored = await db.EcommerceOrders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == order!.Id);

        Assert.Equal(PaymentMethod.Card, stored.PaymentMethod);
        var transaction = Assert.Single(stored.PaymentTransactions);
        Assert.Equal("MercadoPago", transaction.Provider);
        Assert.Equal(PaymentStatus.Pending, transaction.Status);
    }

    // ── Payment preference ───────────────────────────────────────────────────

    [Fact]
    public async Task CreatePaymentPreference_CashOrder_Returns400()
    {
        var order = await CreateOrderViaApiAsync("Cash", "Pickup");
        Assert.NotNull(order);

        using var request = new HttpRequestMessage(
            HttpMethod.Post, $"/api/storefront/orders/{order!.Id}/payment-preference");
        request.Headers.Add("X-Order-Token", order.OrderToken);

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ── POS mark-paid (cash collection) ──────────────────────────────────────

    [Fact]
    public async Task UpdateOrderStatus_CashOrder_WithOpenShift_CreatesCashSale_AndRecordsShift()
    {
        var order = await CreateOrderViaApiAsync("Cash", "Pickup");
        Assert.NotNull(order);
        await StartShiftAsync();

        SetAuthorization(ManagerUserId);
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var sale = await db.Sales.Include(s => s.Items).SingleAsync(s => s.ExternalId == order.Id);
        Assert.Equal(PaymentMethod.Cash, sale.PaymentMethod);
        Assert.Equal("Ecommerce", sale.Source);

        // The collected cash lands in the open shift: a Sale-type cash
        // transaction referencing the sale, and the expected balance bumped.
        var shift = await db.CashShifts.SingleAsync(cs => cs.CashierId == ManagerUserId);
        var cashTransaction = Assert.Single(await db.CashTransactions
            .Where(ct => ct.CashShiftId == shift.Id && ct.Type == CashTransactionType.Sale)
            .ToListAsync());
        Assert.Equal(sale.Id, cashTransaction.ReferenceId);
        Assert.Equal(sale.Total, cashTransaction.Amount);
        Assert.Equal(OpeningBalance + sale.Total, shift.ExpectedBalance);
    }

    [Fact]
    public async Task UpdateOrderStatus_CashOrder_WithoutOpenShift_Returns400_OrderUnchanged()
    {
        var order = await CreateOrderViaApiAsync("Cash", "Pickup");
        Assert.NotNull(order);

        SetAuthorization(ManagerUserId);
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.BadRequest, updateResponse.StatusCode);
        var body = await updateResponse.Content.ReadAsStringAsync();
        Assert.Contains("Abrí la caja", body);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var stored = await db.EcommerceOrders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(EcommerceOrderStatus.PendingPayment, stored.Status);
        Assert.Equal(PaymentStatus.Pending, stored.PaymentStatus);
        Assert.Equal(0, await db.Sales.CountAsync());
        // Only the placement reservation movement (task-storefront-stock-reservation).
        Assert.Equal(0, await db.StockMovements.CountAsync(sm => sm.Notes == null || !sm.Notes.EndsWith(" reserved")));
    }

    [Fact]
    public async Task UpdateOrderStatus_CardOrder_CreatesCardSale_WithoutTouchingOpenShift()
    {
        // Regression: a Card order keeps the pre-cash behavior — the sale is
        // Card and the open shift is NOT charged (online payments never were).
        var order = await CreateOrderViaApiAsync("Card", "Pickup");
        Assert.NotNull(order);
        await StartShiftAsync();

        SetAuthorization(ManagerUserId);
        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{order!.Id}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var sale = await db.Sales.SingleAsync(s => s.ExternalId == order.Id);
        Assert.Equal(PaymentMethod.Card, sale.PaymentMethod);

        var shift = await db.CashShifts.SingleAsync(cs => cs.CashierId == ManagerUserId);
        Assert.Equal(OpeningBalance, shift.ExpectedBalance);
        Assert.Equal(0, await db.CashTransactions
            .CountAsync(ct => ct.CashShiftId == shift.Id && ct.Type == CashTransactionType.Sale));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<AnonymousOrderResponseDto?> CreateOrderViaApiAsync(string paymentMethod, string fulfillmentMethod)
    {
        var response = await _client.PostAsJsonAsync($"/api/storefront/orders?subdomain={StoreSubdomain}", new CreateOrderRequest
        {
            CartId = CartWithItemsId,
            CustomerName = "Cash Test",
            CustomerEmail = "cash@test.com",
            FulfillmentMethod = fulfillmentMethod,
            PaymentMethod = paymentMethod
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
    }

    private async Task StartShiftAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var cashShiftService = scope.ServiceProvider.GetRequiredService<ICashShiftService>();
        var result = await cashShiftService.StartShiftAsync(
            StoreId, ManagerUserId, new StartShiftRequest { OpeningBalance = OpeningBalance });
        Assert.False(result.IsError, $"shift start failed: {string.Join(',', result.Errors.Select(e => e.Description))}");
    }

    private void SetAuthorization(Guid userId)
    {
        var token = GenerateTestToken(userId, "Manager", StoreId);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static string GenerateTestToken(Guid userId, string role, Guid storeId)
    {
        const string secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        const string issuer = "ArggonStores";
        const string audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new("StoreId", storeId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var builder = new TestDataBuilder()
            .WithCategory(CategoryId, "Test Category")
            .WithStore(StoreId, "Cash Order Test Store", "123 Test Ave", StoreSubdomain)
            .WithProduct(ProductMilkId, "7891234567890", "Whole Milk 1L", UnitType.Unit, 0.10m, CategoryId)
            .WithUser(ManagerUserId, $"cash-order-manager{Guid.NewGuid():N}"[..20], "Manager123!", "Cash Order Manager", UserRole.Manager, StoreId)
            .WithStoreProduct(StoreId, ProductMilkId)
            .WithInventory(StoreId, ProductMilkId, 100m, 10)
            .WithPrice(StoreId, ProductMilkId, 3.99m);
        await builder.SaveAsync(context);

        await context.EcommerceCarts.AddAsync(new EcommerceCart(CartWithItemsId, StoreId, now, "cash@test.com", 3.99m, 0.40m, 4.39m, now)
        {
            Items =
            [
                new EcommerceCartItem(Guid.NewGuid(), ProductMilkId, "Whole Milk 1L", "7891234567890", 3.99m, 1m, 0.10m, 3.99m, 0.40m, 4.39m)
            ]
        });

        await context.SaveChangesAsync();
    }
}
