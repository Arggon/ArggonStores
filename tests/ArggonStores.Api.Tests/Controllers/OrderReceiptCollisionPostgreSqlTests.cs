using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace ArggonStores.Tests.Controllers;









public class OrderReceiptCollisionPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<OrderReceiptCollisionPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000002");
    private static readonly Guid ManagerUserId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000003");
    private static readonly Guid ProductId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000004");
    private const string StoreSubdomain = "order-receipt-collision-store";

    private readonly PostgreSqlDatabaseFixture<OrderReceiptCollisionPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OrderReceiptCollisionPostgreSqlTests(PostgreSqlDatabaseFixture<OrderReceiptCollisionPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = new TestingPlatformTenantTestFactory(fixture.ConnectionString);
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await SeedTestDataAsync(context);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }



    [Fact]
    public async Task UpdateOrderStatus_ToPaid_ReceiptNumberAlreadyTaken_RetriesWithBumpedNumberAndSucceeds()
    {



        var collidingReceipt = $"T001-{DateTime.UtcNow:yyyyMMdd}-0001";
        await SeedSaleWithReceiptAsync(collidingReceipt);

        var orderId = await SeedPendingOrderAsync();

        SetAuthorization(ManagerUserId);
        var response = await _client.PutAsJsonAsync(
            $"/api/storefront/orders/{orderId}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        try
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var updatedOrder = await response.Content.ReadFromJsonAsync<EcommerceOrderDto>(JsonOptions);
            Assert.NotNull(updatedOrder);
            Assert.Equal("Paid", updatedOrder.Status);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();



            var receipts = await db.Sales.Select(s => s.ReceiptNumber).OrderBy(r => r).ToListAsync();
            Assert.Equal(2, receipts.Count);
            Assert.Equal(receipts.Distinct().Count(), receipts.Count);
            Assert.Contains(collidingReceipt, receipts);
            Assert.Contains(receipts, r => r.EndsWith("-0002"));

            var sale = await db.Sales.SingleAsync(s => s.ExternalId == orderId);
            Assert.NotEqual(collidingReceipt, sale.ReceiptNumber);


            var inventory = await db.StoreInventories.SingleAsync(si => si.StoreId == StoreId && si.ProductId == ProductId);
            Assert.Equal(9m, inventory.Stock);
        }
        finally
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task UpdateOrderStatus_ExhaustedReceiptRetries_Returns409Not500()
    {




        var factory = new ConflictOrderServiceTestFactory(_fixture.ConnectionString);
        using var client = factory.CreateClient();
        var token = GenerateTestToken(ManagerUserId, "Manager", StoreId);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PutAsJsonAsync(
            $"/api/storefront/orders/{Guid.NewGuid()}/status",
            new UpdateOrderStatusRequest { Status = "Paid" });

        try
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        }
        finally
        {
            await factory.DisposeAsync();
        }
    }



    private sealed class ConflictOrderServiceTestFactory : IntegrationTestFactory
    {
        public ConflictOrderServiceTestFactory(string connectionString) : base(connectionString)
        {
        }

        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                var orderService = new Mock<IOrderService>();
                orderService
                    .Setup(s => s.UpdateOrderStatusAsync(
                        It.IsAny<Guid>(),
                        It.IsAny<string>(),
                        It.IsAny<string?>(),
                        It.IsAny<Guid?>(),
                        It.IsAny<CancellationToken>()))
                    .ThrowsAsync(new ReceiptNumberConflictException(
                        "No se pudo asignar un número de recibo único después de varios intentos. Reintentá la operación."));

                services.RemoveAll<IOrderService>();
                services.AddSingleton<IOrderService>(orderService.Object);
            });
        }
    }

    private async Task SeedSaleWithReceiptAsync(string receiptNumber)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        var sale = new Sale(
            Guid.NewGuid(),
            Guid.NewGuid(),
            StoreId,
            receiptNumber,
            ManagerUserId,
            "Order Receipt Collision Manager",
            3.99m,
            0m,
            3.99m,
            0m,
            0m,
            SaleStatus.Completed,
            DateTime.UtcNow);
        sale.Complete(PaymentMethod.Card, 0m);

        await context.Sales.AddAsync(sale);
        await context.SaveChangesAsync();
    }

    private async Task<Guid> SeedPendingOrderAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        var now = DateTime.UtcNow;
        var orderId = Guid.NewGuid();

        var order = new EcommerceOrder(
            orderId, StoreId, Guid.Empty, null!, "Jane Doe", "jane@example.com", null,
            FulfillmentMethod.Pickup, null, null, null, null, null, null,
            3.99m, 0m, 3.99m, now, EcommerceOrderStatus.PendingPayment, PaymentStatus.Pending, null, now)
        {
            Items =
            [
                new EcommerceOrderItem(Guid.NewGuid(), ProductId, "Empanada", "7891234567901", 3.99m, 1m, 0.10m, 3.99m, 0m, 3.99m)
            ]
        };

        await context.EcommerceOrders.AddAsync(order);
        await context.SaveChangesAsync();

        return orderId;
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

        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials));
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var builder = new TestDataBuilder()
            .WithCategory(CategoryId, "Test Category")
            .WithStore(StoreId, "Order Receipt Collision Store", "789 Collision Ave", StoreSubdomain)
            .WithProduct(ProductId, "7891234567901", "Empanada", UnitType.Unit, 0.10m, CategoryId)
            .WithUser(ManagerUserId, $"order-collision-manager{Guid.NewGuid():N}"[..20], "Manager123!", "Order Receipt Collision Manager", UserRole.Manager, StoreId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 10m, 1)
            .WithPrice(StoreId, ProductId, 3.99m);

        await builder.SaveAsync(context);
    }
}
