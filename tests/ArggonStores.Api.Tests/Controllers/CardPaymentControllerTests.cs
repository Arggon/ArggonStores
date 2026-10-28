using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArggonStores.Application.Payments;
using ArggonStores.Application.Sales;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Payment;
using ArggonStores.Shared.Sales;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class CardPaymentControllerTests : IClassFixture<PostgreSqlDatabaseFixture<CardPaymentControllerTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<CardPaymentControllerTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly StubMercadoPagoGateway _gateway = new();
    private readonly StubSaleService _saleService = new();
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly Guid ProductId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CashierUserId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    public CardPaymentControllerTests(PostgreSqlDatabaseFixture<CardPaymentControllerTests> fixture)
    {
        _fixture = fixture;
        _factory = new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["PosSettings:MercadoPago:Enabled"] = "true",
                        ["PosSettings:MercadoPago:AccessToken"] = "TEST_ACCESS_TOKEN",
                        ["PosSettings:MercadoPago:PublicKey"] = "TEST_PUBLIC_KEY"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    services.AddScoped<IMercadoPagoGateway>(_ => _gateway);
                    services.AddScoped<ISaleService>(_ => _saleService);
                });
            });
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();

        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedTestDataAsync(context);
        await SeedStoreCredentialsAsync(context);

        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Username = "cashier1",
            Password = "Test123!"
        });

        loginResponse.EnsureSuccessStatusCode();

        var login = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task CardPayment_GatewayRejected_Returns422WithProblemDetailsAndExtensions()
    {
        _gateway.CardPaymentResult = new MercadoPagoCardPaymentResult
        {
            Success = false,
            PaymentId = 987654321L,
            StatusDetail = "cc_rejected_other_reason",
            ErrorMessage = "Payment rejected by gateway."
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", ValidRequest());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(422, root.GetProperty("status").GetInt32());
        Assert.Equal("Unprocessable Entity", root.GetProperty("title").GetString());
        Assert.Equal("about:blank", root.GetProperty("type").GetString());
        Assert.Equal("Payment rejected by gateway.", root.GetProperty("detail").GetString());
        Assert.Equal(987654321L, root.GetProperty("paymentId").GetInt64());
        Assert.Equal("cc_rejected_other_reason", root.GetProperty("statusDetail").GetString());
    }

    [Fact]
    public async Task CardPayment_GatewayRejected_OmitsNullExtensions()
    {
        _gateway.CardPaymentResult = new MercadoPagoCardPaymentResult
        {
            Success = false,
            PaymentId = null,
            StatusDetail = null,
            ErrorMessage = "Payment rejected by gateway."
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", ValidRequest());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal("Payment rejected by gateway.", root.GetProperty("detail").GetString());
        Assert.False(root.TryGetProperty("paymentId", out _));
        Assert.False(root.TryGetProperty("statusDetail", out _));
    }

    [Fact]
    public async Task CardPayment_SaleCreationReturnsNull_Returns422()
    {
        _gateway.CardPaymentResult = new MercadoPagoCardPaymentResult
        {
            Success = true,
            PaymentId = 12345678L,
            StatusDetail = "accredited"
        };
        _saleService.CreateSale = () => null;

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", ValidRequest());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(422, root.GetProperty("status").GetInt32());
        Assert.Equal("Could not create sale.", root.GetProperty("detail").GetString());
        Assert.Equal(12345678L, root.GetProperty("paymentId").GetInt64());
        Assert.Equal("accredited", root.GetProperty("statusDetail").GetString());
    }

    [Fact]
    public async Task CardPayment_InsufficientStock_Returns400WithDescriptiveMessage()
    {
        _gateway.CardPaymentResult = new MercadoPagoCardPaymentResult
        {
            Success = true,
            PaymentId = 12345678L,
            StatusDetail = "accredited"
        };
        _saleService.CreateSale = () => throw new InsufficientStockException("Insufficient stock for product Yerba Mate.");

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", ValidRequest());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Insufficient stock for product Yerba Mate.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CardPayment_InsufficientStockWithDifferentMessage_Returns400()
    {
        _gateway.CardPaymentResult = new MercadoPagoCardPaymentResult
        {
            Success = true,
            PaymentId = 12345678L,
            StatusDetail = "accredited"
        };
        _saleService.CreateSale = () => throw new InsufficientStockException("No hay stock suficiente para completar la venta.");

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", ValidRequest());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CardPayment_OtherSaleValidationError_Returns422ProblemDetails()
    {
        _gateway.CardPaymentResult = new MercadoPagoCardPaymentResult
        {
            Success = true,
            PaymentId = 12345678L,
            StatusDetail = "accredited"
        };
        _saleService.CreateSale = () => throw new DomainValidationException("Product not found.");

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", ValidRequest());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(422, root.GetProperty("status").GetInt32());
        Assert.Equal("Product not found.", root.GetProperty("detail").GetString());
        Assert.Equal(12345678L, root.GetProperty("paymentId").GetInt64());
    }

    [Fact]
    public async Task CardPayment_MissingToken_Returns400WithModelStateError()
    {
        var request = new CardPaymentRequest
        {
            Token = "",
            PaymentMethodId = "visa",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("token", out _), "ModelState errors must mention the Token field");
    }

    [Fact]
    public async Task CardPayment_WhitespaceToken_Returns400WithModelStateError()
    {
        var request = new CardPaymentRequest
        {
            Token = "   ",
            PaymentMethodId = "visa",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("token", out _), "ModelState errors must mention the Token field");
    }

    [Fact]
    public async Task CardPayment_MissingPaymentMethodId_Returns400WithModelStateError()
    {
        var request = new CardPaymentRequest
        {
            Token = "card_token_123",
            PaymentMethodId = "",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("paymentMethodId", out _), "ModelState errors must mention the PaymentMethodId field");
    }

    [Fact]
    public async Task CardPayment_AmountBelowRange_Returns400WithModelStateError()
    {
        var request = new CardPaymentRequest
        {
            Token = "card_token_123",
            PaymentMethodId = "visa",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 0m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/card-payment", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.True(root.TryGetProperty("errors", out var errors));
        Assert.True(errors.TryGetProperty("amount", out _), "ModelState errors must mention the Amount field");
    }

    private static CardPaymentRequest ValidRequest()
    {
        return new CardPaymentRequest
        {
            Token = "card_token_123",
            PaymentMethodId = "visa",
            Installments = 1,
            PayerEmail = "cliente@test.com",
            Amount = 3.99m,
            ExternalId = Guid.NewGuid(),
            Items =
            [
                new SaleItemRequest
                {
                    ProductId = ProductId,
                    Quantity = 1m
                }
            ]
        };
    }

    private static async Task SeedTestDataAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;

        var store = new Store(StoreId, "Card Payment Controller Test Store", "123 Controller St", null, null, null, null, null, null, "card-controller-test", now);
        await context.Stores.AddAsync(store);

        var cashier = new User
        {
            Id = CashierUserId,
            Username = "cashier1",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
            FullName = "Cashier One",
            Role = UserRole.Cashier,
            StoreId = StoreId,
            IsActive = true,
            CreatedAt = now
        };
        await context.Users.AddAsync(cashier);

        await context.SaveChangesAsync();
    }

    private async Task SeedStoreCredentialsAsync(PosDbContext context)
    {
        using var scope = _factory.Services.CreateScope();
        var protector = scope.ServiceProvider.GetRequiredService<IStoreCredentialProtector>();
        var encryptedToken = await protector.EncryptAsync("TEST_ACCESS_TOKEN");

        var settings = new StoreSettings(Guid.NewGuid(), StoreId);
        settings.UpdateMercadoPagoCredentials(
            enabled: true,
            accessTokenEncrypted: encryptedToken,
            publicKey: "TEST_PUBLIC_KEY",
            webhookSecretEncrypted: null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null,
            authorizedAt: DateTime.UtcNow);

        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();
    }

    private sealed class StubMercadoPagoGateway : IMercadoPagoGateway
    {
        public MercadoPagoCardPaymentResult? CardPaymentResult { get; set; }

        public string GetPublicKey() => "TEST_PUBLIC_KEY";

        public Task<MercadoPagoPreferenceResult> CreatePreferenceAsync(Guid storeId, MercadoPagoPreferenceRequest request, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<MercadoPagoPreferenceResult?> GetPreferenceAsync(Guid storeId, string preferenceId, CancellationToken cancellationToken = default)
            => Task.FromResult<MercadoPagoPreferenceResult?>(null);

        public Task<MercadoPagoCardPaymentResult> ProcessCardPaymentAsync(Guid storeId, MercadoPagoCardPaymentRequest request, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(CardPaymentResult ?? throw new InvalidOperationException("CardPaymentResult is not configured for this test."));
        }
    }

    private sealed class StubSaleService : ISaleService
    {
        public Func<CreateSaleResult?> CreateSale { get; set; } = () => null;

        public Task<CreateSaleResult?> CreateSaleAsync(Guid storeId, CreateSaleRequest request, Guid cashierId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(CreateSale());
        }

        public Task<SaleResponse> VoidSaleAsync(Guid saleId, Guid userId, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<PaginatedResponse<SaleResponse>> GetSalesAsync(string? search, int page, int pageSize, DateTime? fromDate, DateTime? toDate, Guid? storeId = null, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<SalesStatsResponse> GetSalesStatsAsync(Guid? storeId = null, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<SaleResponse?> GetSaleByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<SaleResponse?> GetSaleByExternalIdAsync(Guid externalId, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }

        public Task<SaleResponse> CreateSaleFromOrderAsync(EcommerceOrder order, string? processedByUserId, bool stockMovementAlreadyRecorded, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException();
        }
    }
}
