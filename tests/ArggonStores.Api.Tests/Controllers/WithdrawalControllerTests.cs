using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Api.Controllers;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ArggonStores.Tests.Controllers;

public class WithdrawalControllerTests
{
    private readonly Mock<IWithdrawalService> _service = new();

    private WithdrawalController CreateController() => new(_service.Object);

    [Fact]
    public async Task Create_when_the_channel_is_enabled_returns_the_created_request()
    {
        var created = new WithdrawalRequestCreatedDto
        {
            ClaimCode = "ABCD2345",
            Status = "MerchantNotified",
            RequestedAt = DateTime.UtcNow,
            MerchantResponseDeadlineAt = DateTime.UtcNow.AddHours(72),
            StoreName = "Tienda Test"
        };
        _service.Setup(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(created);

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal(created, ok.Value);
    }

    [Fact]
    public async Task Create_maps_validation_errors_to_bad_request()
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Error.Validation("Withdrawal.OutOfWindow", "El plazo ya venció."));

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Create_maps_unknown_orders_to_not_found()
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<WithdrawalRequestCreateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Error.NotFound("Withdrawal.OrderNotFound", "No encontramos un pedido con esos datos."));

        var result = await CreateController().Create(new WithdrawalRequestCreateRequest(), CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }
}

public class WithdrawalControllerPostgreSqlTests : IClassFixture<PostgreSqlDatabaseFixture<WithdrawalControllerPostgreSqlTests>>, IAsyncLifetime
{
    private const string Route = "/api/storefront/withdrawal-requests";
    private static readonly Guid StoreId = Guid.Parse("D1A00001-0000-4000-8000-000000000001");
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly PostgreSqlDatabaseFixture<WithdrawalControllerPostgreSqlTests> _fixture;
    private readonly IntegrationTestFactory _factory;
    private HttpClient _client = null!;

    public WithdrawalControllerPostgreSqlTests(PostgreSqlDatabaseFixture<WithdrawalControllerPostgreSqlTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory(
            "default",
            () => new IntegrationTestFactory(
                fixture.ConnectionString,
                new Dictionary<string, string?>
                {
                    ["Storefront:WithdrawalRequestsEnabled"] = "true"
                }));
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Withdrawal Store", "123 Main St", "withdrawal-store")
            .SaveAsync(_fixture.ConnectionString);
    }

    public Task DisposeAsync()
    {
        _client.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Create_late_delivery_inside_window_returns_ok()
    {
        var now = DateTime.UtcNow;
        var orderId = await SeedOrderAsync(
            EcommerceOrderStatus.Fulfilled,
            createdAt: now.AddDays(-20),
            paidAt: now.AddDays(-20),
            updatedAt: now.AddDays(-3),
            fulfilledAt: now.AddDays(-3));

        using var response = await _client.PostAsJsonAsync(Route, new WithdrawalRequestCreateRequest
        {
            OrderId = orderId,
            Email = "buyer@test.com",
            Reason = "Arrived late"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<WithdrawalRequestCreatedDto>(JsonOptions);
        Assert.NotNull(payload);
        Assert.Equal("MerchantNotified", payload.Status);
    }

    [Fact]
    public async Task Create_late_delivery_past_window_returns_bad_request()
    {
        var now = DateTime.UtcNow;
        var orderId = await SeedOrderAsync(
            EcommerceOrderStatus.Fulfilled,
            createdAt: now.AddDays(-20),
            paidAt: now.AddDays(-20),
            updatedAt: now.AddDays(-11),
            fulfilledAt: now.AddDays(-11));

        using var response = await _client.PostAsJsonAsync(Route, new WithdrawalRequestCreateRequest
        {
            OrderId = orderId,
            Email = "buyer@test.com"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("plazo", body);
    }

    [Fact]
    public async Task Create_paid_and_never_fulfilled_after_ten_days_returns_ok()
    {
        var now = DateTime.UtcNow;
        var orderId = await SeedOrderAsync(
            EcommerceOrderStatus.Paid,
            createdAt: now.AddDays(-30),
            paidAt: now.AddDays(-30),
            updatedAt: now.AddDays(-30),
            fulfilledAt: null);

        using var response = await _client.PostAsJsonAsync(Route, new WithdrawalRequestCreateRequest
        {
            OrderId = orderId,
            Email = "buyer@test.com"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<WithdrawalRequestCreatedDto>(JsonOptions);
        Assert.NotNull(payload);
        Assert.Equal("MerchantNotified", payload.Status);
    }

    [Fact]
    public async Task Create_legacy_fulfilled_with_null_fulfilled_at_falls_back_to_updated_at()
    {
        var now = DateTime.UtcNow;
        var orderId = await SeedOrderAsync(
            EcommerceOrderStatus.Fulfilled,
            createdAt: now.AddDays(-20),
            paidAt: now.AddDays(-20),
            updatedAt: now.AddDays(-3),
            fulfilledAt: null);

        using var response = await _client.PostAsJsonAsync(Route, new WithdrawalRequestCreateRequest
        {
            OrderId = orderId,
            Email = "buyer@test.com"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<Guid> SeedOrderAsync(
        EcommerceOrderStatus status,
        DateTime createdAt,
        DateTime? paidAt,
        DateTime updatedAt,
        DateTime? fulfilledAt)
    {
        var orderId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<PosDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        await using var context = new PosDbContext(options);
        context.EcommerceOrders.Add(new EcommerceOrder(
            orderId,
            StoreId,
            Guid.NewGuid(),
            $"tok-{orderId:N}",
            "Buyer Test",
            "buyer@test.com",
            "555",
            FulfillmentMethod.Delivery,
            "Calle 1",
            null,
            "CABA",
            "CABA",
            "1000",
            null,
            100m,
            21m,
            121m,
            createdAt,
            status: status,
            paymentStatus: PaymentStatus.Paid,
            paidAt: paidAt,
            updatedAt: updatedAt,
            fulfilledAt: fulfilledAt));
        await context.SaveChangesAsync();
        return orderId;
    }
}
