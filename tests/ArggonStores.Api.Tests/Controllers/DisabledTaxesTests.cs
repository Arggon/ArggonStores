using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArggonStores.Shared;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Sales;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace ArggonStores.Tests.Controllers;

/// <summary>
/// Tax kill-switch integration suite (task-flag-disable-taxes): with
/// <c>Features:Taxes:Enabled=false</c> (in-memory config override, the
/// DisabledMercadoPagoTests pattern) every NEW surface computes tax 0 — the POS
/// sale stamps item rate 0 (so the domain's CalculateTotals yields TaxTotal 0 and
/// Total == SubTotal), the storefront cart upsert zeros cart and line tax, the
/// order created from that cart carries no tax, and the receipt preview still
/// renders. Historic rows and stored snapshots are untouched by design; the
/// default-on regression is covered by the existing suites.
/// </summary>
public class DisabledTaxesTests : IClassFixture<PostgreSqlDatabaseFixture<DisabledTaxesTests>>, IAsyncLifetime
{
    private readonly PostgreSqlDatabaseFixture<DisabledTaxesTests> _fixture;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _anonymousClient;
    private HttpClient _client = null!;

    private static readonly Guid StoreId = Guid.Parse("51515151-5151-5151-5151-515151515151");
    private const string StoreSubdomain = "disabled-taxes-store";
    private static readonly Guid ProductId = Guid.Parse("52525252-5252-5252-5252-525252525252");
    private static readonly Guid CashierUserId = Guid.Parse("53535353-5353-5353-5353-535353535353");

    // The seeded product: price 10.00 with a NON-ZERO tax rate (21%), so a tax
    // computation that ignores the flag would produce visible IVA in every
    // assertion below.
    private const decimal ProductPrice = 10m;

    public DisabledTaxesTests(PostgreSqlDatabaseFixture<DisabledTaxesTests> fixture)
    {
        _fixture = fixture;
        _factory = fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Features:Taxes:Enabled"] = "false"
                    });
                });
            }));
        _anonymousClient = _factory.CreateClient();
        _anonymousClient.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
    }

    public async Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        _client.DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());

        await _fixture.ResetDatabaseAsync();
        await SeedTestDataAsync();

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
        _anonymousClient.Dispose();
        _client.Dispose();
    }

    [Fact]
    public async Task PosSale_WhenTaxesDisabled_SnapshotsZeroRateAndComputesZeroTax()
    {
        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            PaymentMethod = "card",
            Items =
            [
                new SaleItemRequest { ProductId = ProductId, Quantity = 2m }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var sale = await response.Content.ReadFromJsonAsync<SaleResponse>();
        Assert.NotNull(sale);
        Assert.Equal(20m, sale.SubTotal);
        Assert.Equal(0m, sale.TaxTotal);
        Assert.Equal(sale.SubTotal, sale.Total);

        var item = Assert.Single(sale.Items);
        Assert.Equal(0m, item.TaxRate);
    }

    [Fact]
    public async Task StorefrontCartUpsert_WhenTaxesDisabled_ComputesZeroCartAndLineTax()
    {
        var request = new CreateOrUpdateCartRequest
        {
            Items = [new CartLineRequest { ProductId = ProductId, Quantity = 3m }]
        };

        var response = await _anonymousClient.PostAsJsonAsync($"/api/storefront/carts?subdomain={StoreSubdomain}", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>();
        Assert.NotNull(cart);
        Assert.Equal(30m, cart.SubTotal);
        Assert.Equal(0m, cart.TaxTotal);
        Assert.Equal(cart.SubTotal, cart.Total);

        var line = Assert.Single(cart.Items);
        Assert.Equal(0m, line.TaxRate);
        Assert.Equal(0m, line.LineTaxTotal);
        Assert.Equal(line.LineSubTotal, line.LineTotal);
    }

    [Fact]
    public async Task OrderFromCart_WhenTaxesDisabled_CarriesZeroTax()
    {
        var cartResponse = await _anonymousClient.PostAsJsonAsync(
            $"/api/storefront/carts?subdomain={StoreSubdomain}",
            new CreateOrUpdateCartRequest
            {
                Items = [new CartLineRequest { ProductId = ProductId, Quantity = 2m }]
            });
        Assert.Equal(HttpStatusCode.Created, cartResponse.StatusCode);
        var cart = await cartResponse.Content.ReadFromJsonAsync<PublicCartDto>();
        Assert.NotNull(cart);

        var orderResponse = await _anonymousClient.PostAsJsonAsync(
            $"/api/storefront/orders?subdomain={StoreSubdomain}",
            new CreateOrderRequest
            {
                CartId = cart.Id,
                CustomerName = "Test Buyer",
                CustomerEmail = "buyer@test.example",
                FulfillmentMethod = "Pickup"
            });

        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);

        var order = await orderResponse.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>();
        Assert.NotNull(order);
        // The order copies the cart's zero-tax totals verbatim: Total == the cart's
        // SubTotal, with no IVA on top.
        Assert.Equal(20m, order.Total);
    }

    [Fact]
    public async Task ReceiptPreview_WhenTaxesDisabled_StillRendersPdf()
    {
        var request = new CreateSaleRequest
        {
            ExternalId = Guid.NewGuid(),
            PaymentMethod = "cash",
            CashTendered = 20m,
            Items =
            [
                new SaleItemRequest { ProductId = ProductId, Quantity = 2m }
            ]
        };

        var response = await _client.PostAsJsonAsync("/api/sales/receipt-preview", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);

        var pdf = await response.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(pdf);
    }

    private async Task SeedTestDataAsync()
    {
        var categoryId = Guid.NewGuid();

        var builder = new TestDataBuilder()
            .WithStore(StoreId, "Disabled Taxes Store", "1 Kill Switch St", StoreSubdomain)
            .WithCategory(categoryId, "Pantry")
            .WithProduct(ProductId, "7899999999999", "IVA Test Product", UnitType.Unit, 0.21m, categoryId)
            .WithInventory(StoreId, ProductId, 150m, 10)
            .WithPrice(StoreId, ProductId, ProductPrice)
            .WithUser(CashierUserId, "cashier1", "Test123!", "Cashier One", UserRole.Cashier, StoreId);

        await builder.SaveAsync(_fixture.ConnectionString);
    }
}
