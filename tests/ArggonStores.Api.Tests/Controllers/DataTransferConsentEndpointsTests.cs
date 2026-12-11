using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Privacy;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Account;
using ArggonStores.Shared.Auth;
using ArggonStores.Shared.Cart;
using ArggonStores.Shared.Privacy;
using ArggonStores.Shared.Products;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Controllers;

public class DataTransferConsentEndpointsTests
    : IClassFixture<PostgreSqlDatabaseFixture<DataTransferConsentEndpointsTests>>, IAsyncLifetime
{
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const string StrongPassword = "Passw0rd1!";
    private const string UserAgent = "consent-test-agent/1.0";
    private const string ShopperIp = "203.0.113.20";

    private static readonly Guid StoreId = Guid.Parse("c3000000-0000-0000-0000-000000000001");
    private const string StoreSubdomain = "consent-store";
    private static readonly Guid ProductId = Guid.Parse("c3000000-0000-0000-0000-000000000003");
    private static readonly Guid CategoryId = Guid.Parse("c3000000-0000-0000-0000-000000000004");

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly PostgreSqlDatabaseFixture<DataTransferConsentEndpointsTests> _fixture;

    public DataTransferConsentEndpointsTests(PostgreSqlDatabaseFixture<DataTransferConsentEndpointsTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var context = _fixture.CreateContext();
        await SeedCatalogAsync(context);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Features_PublishTheEnabledConsent_WithTheFinalText()
    {
        using var factory = CreateFactory(enabled: true);
        using var client = NewClient(factory);

        var consent = await ReadConsentAsync(client);

        Assert.True(consent.Enabled);
        Assert.Equal("Hostinger International Ltd.", consent.Provider);
        Assert.Equal("Brasil", consent.Country);
        Assert.Equal("2026-12-11", consent.TextVersion);
        Assert.Equal(
            "Consiento expresamente que mis datos personales se transfieran a Hostinger International Ltd., "
            + "que aloja ArggonStores en Brasil, para que el servicio pueda funcionar (Ley 25.326, art. 12). "
            + "Podés leer más en la Política de privacidad.",
            consent.Text);
    }

    [Fact]
    public async Task Features_PublishTheConsentAsDisabled_WhenTheOptionIsOff()
    {
        using var factory = CreateFactory(enabled: false);
        using var client = NewClient(factory);

        var consent = await ReadConsentAsync(client);

        Assert.False(consent.Enabled);
        Assert.Equal("2026-12-11", consent.TextVersion);
        Assert.Contains("Hostinger International Ltd.", consent.Text);
    }

    [Theory]
    [InlineData(null, "Tenés que consentir")]
    [InlineData("2026-11-30", "El texto del consentimiento")]
    public async Task Register_WithoutAValidConsentVersion_Answers400_AndWritesNothing(string? version, string expectedError)
    {
        using var factory = CreateFactory(enabled: true, ShopperIp);
        using var client = NewClient(factory);

        var response = await RegisterAsync(client, $"rejected_{Guid.NewGuid():N}@test.com", version);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.StartsWith(expectedError, body.RootElement.GetProperty("error").GetString());
        Assert.Empty(await RowsAsync());
        await using (var context = _fixture.CreateContext())
        {
            Assert.False(await context.Customers.AsNoTracking().AnyAsync(c => c.Email.StartsWith("rejected_")));
        }
    }

    [Fact]
    public async Task Register_WithTheCurrentVersion_WritesTheAccountConsent()
    {
        using var factory = CreateFactory(enabled: true, ShopperIp);
        using var client = NewClient(factory);
        var consent = await ReadConsentAsync(client);

        var response = await RegisterAsync(client, $"account_{Guid.NewGuid():N}@test.com", consent.TextVersion);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>(JsonOptions);
        Assert.NotNull(auth);

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(DataTransferConsentSubjectKind.Customer, row.SubjectKind);
        Assert.Equal(auth.Customer.Id, row.CustomerId);
        Assert.Null(row.OrderId);
        Assert.Null(row.StoreId);
        Assert.Equal("Hostinger International Ltd.", row.Provider);
        Assert.Equal("Brasil", row.Country);
        Assert.Equal("2026-12-11", row.TextVersion);
        Assert.Equal(Sha256Of(consent.Text), row.TextSha256);
        Assert.Equal("es-AR", row.Locale);
        Assert.Equal(ShopperIp, row.IpAddress);
        Assert.Equal(UserAgent, row.UserAgent);
        Assert.True(row.ConsentedAtUtc <= DateTime.UtcNow && row.ConsentedAtUtc > DateTime.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task Order_WithoutAValidConsentVersion_Answers400WithTheCode_AndKeepsTheCart()
    {
        using var factory = CreateFactory(enabled: true);
        using var client = NewClient(factory);
        var cartId = await CreateCartAsync(client);

        var missing = await PostOrderAsync(client, cartId, dataTransferConsentVersion: null);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(DataTransferConsentErrorCodes.Missing, await ReadCodeAsync(missing));
        Assert.Equal(InternationalTransferConsentService.MissingConsentMessage, await ReadDetailAsync(missing));

        var outdated = await PostOrderAsync(client, cartId, dataTransferConsentVersion: "2026-11-30");
        Assert.Equal(HttpStatusCode.BadRequest, outdated.StatusCode);
        Assert.Equal(DataTransferConsentErrorCodes.Outdated, await ReadCodeAsync(outdated));
        Assert.Equal(InternationalTransferConsentService.OutdatedConsentMessage, await ReadDetailAsync(outdated));

        Assert.Empty(await RowsAsync());
        await using (var context = _fixture.CreateContext())
        {
            Assert.False(await context.EcommerceOrders.AsNoTracking().AnyAsync());
        }
    }

    [Fact]
    public async Task Order_AsGuest_WithTheCurrentVersion_WritesOneOrderConsent()
    {
        using var factory = CreateFactory(enabled: true, ShopperIp);
        using var client = NewClient(factory);
        var consent = await ReadConsentAsync(client);
        var cartId = await CreateCartAsync(client);

        var response = await PostOrderAsync(client, cartId, consent.TextVersion);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<AnonymousOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(DataTransferConsentSubjectKind.Order, row.SubjectKind);
        Assert.Equal(order.Id, row.OrderId);
        Assert.Equal(StoreId, row.StoreId);
        Assert.Null(row.CustomerId);
        Assert.Equal("2026-12-11", row.TextVersion);
        Assert.Equal(Sha256Of(consent.Text), row.TextSha256);
        Assert.Equal(ShopperIp, row.IpAddress);
        Assert.Equal(UserAgent, row.UserAgent);
    }

    [Fact]
    public async Task Order_AsSignedInShopper_WritesTheOrderConsentWithTheCustomer_AndTheAccountConsent()
    {
        using var factory = CreateFactory(enabled: true);
        using var client = NewClient(factory);
        var consent = await ReadConsentAsync(client);
        var auth = await RegisterAccountAsync(client, $"shopper_{Guid.NewGuid():N}@test.com", consent.TextVersion);
        var cartId = await CreateCartAsync(client);

        var response = await PostOrderAsync(client, cartId, consent.TextVersion, auth.AccessToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var rows = await RowsAsync();
        var accountConsent = Assert.Single(rows, r => r.SubjectKind == DataTransferConsentSubjectKind.Customer);
        Assert.Equal(auth.Customer.Id, accountConsent.CustomerId);
        var orderConsent = Assert.Single(rows, r => r.SubjectKind == DataTransferConsentSubjectKind.Order);
        Assert.Equal(auth.Customer.Id, orderConsent.CustomerId);
        Assert.Equal(StoreId, orderConsent.StoreId);
        Assert.NotNull(orderConsent.OrderId);
    }

    [Theory]
    [InlineData(null, DataTransferConsentErrorCodes.Missing)]
    [InlineData("2026-11-30", DataTransferConsentErrorCodes.Outdated)]
    public async Task StoreRegister_WithoutAValidConsentVersion_Answers400WithTheCode_AndWritesNothing(
        string? version, string expectedCode)
    {
        using var factory = CreateFactory(enabled: true);
        using var client = NewClient(factory);
        int storesBefore;
        int usersBefore;
        await using (var context = _fixture.CreateContext())
        {
            storesBefore = await context.Stores.CountAsync();
            usersBefore = await context.Users.CountAsync();
        }

        var response = await client.PostAsJsonAsync("/api/stores/register", StoreRequest("consentreject", version));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(expectedCode, await ReadCodeAsync(response));
        Assert.Equal(
            version is null
                ? InternationalTransferConsentService.MissingConsentMessage
                : InternationalTransferConsentService.OutdatedConsentMessage,
            await ReadDetailAsync(response));
        Assert.Equal(
            version is null
                ? InternationalTransferConsentService.MissingConsentDetailEn
                : InternationalTransferConsentService.OutdatedConsentDetailEn,
            await ReadPropertyAsync(response, MerchantAgreementErrorCodes.DetailEnKey));
        Assert.Empty(await RowsAsync());
        await using (var context = _fixture.CreateContext())
        {
            Assert.Equal(storesBefore, await context.Stores.CountAsync());
            Assert.Equal(usersBefore, await context.Users.CountAsync());
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2026-11-30")]
    public async Task StoreRegister_WithTheConsentOnButTheSignUpGateClosed_AnswersTheGateFirst_AndWritesNothing(string? version)
    {
        using var factory = CreateFactory(enabled: true, signUpOpen: false);
        using var client = NewClient(factory);
        Assert.True((await ReadConsentAsync(client)).Enabled);

        var response = await client.PostAsJsonAsync("/api/stores/register", StoreRequest("consentgate", version));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(MerchantAgreementErrorCodes.SelfSignupClosed, await ReadCodeAsync(response));
        Assert.Equal(
            MerchantAgreementErrorCodes.SelfSignupClosedDetailEn,
            await ReadPropertyAsync(response, MerchantAgreementErrorCodes.DetailEnKey));
        Assert.Empty(await RowsAsync());
        await using (var context = _fixture.CreateContext())
        {
            Assert.False(await context.Stores.AnyAsync(s => s.Subdomain == "consentgate"));
            Assert.False(await context.Users.AnyAsync(u => u.Username == "owner_consentgate"));
        }
    }

    [Fact]
    public async Task StoreRegister_WithTheCurrentVersion_WritesTheStoreConsent()
    {
        using var factory = CreateFactory(enabled: true, ShopperIp);
        using var client = NewClient(factory);
        var consent = await ReadConsentAsync(client);

        var response = await client.PostAsJsonAsync("/api/stores/register", StoreRequest("consentok", consent.TextVersion));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<RegisterStoreResponseDto>(JsonOptions);
        Assert.NotNull(created);

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(DataTransferConsentSubjectKind.Store, row.SubjectKind);
        Assert.Equal(created.StoreId, row.StoreId);
        Assert.Null(row.CustomerId);
        Assert.Null(row.OrderId);
        Assert.Equal("2026-12-11", row.TextVersion);
        Assert.Equal(Sha256Of(consent.Text), row.TextSha256);
        Assert.Equal(ShopperIp, row.IpAddress);
        Assert.Equal(UserAgent, row.UserAgent);
    }

    [Fact]
    public async Task Disabled_TheThreeEndpoints_WorkWithoutTheField_AndWriteNothing()
    {
        using var factory = CreateFactory(enabled: false);
        using var client = NewClient(factory);
        Assert.False((await ReadConsentAsync(client)).Enabled);

        var auth = await RegisterAccountAsync(client, $"legacy_{Guid.NewGuid():N}@test.com", dataTransferConsentVersion: "ignored-when-disabled");
        var cartId = await CreateCartAsync(client);
        var order = await PostOrderAsync(client, cartId, dataTransferConsentVersion: null);
        var store = await client.PostAsJsonAsync("/api/stores/register", StoreRequest("consentoff", null));

        Assert.Equal(HttpStatusCode.Created, order.StatusCode);
        Assert.Equal(HttpStatusCode.Created, store.StatusCode);
        Assert.NotEqual(Guid.Empty, auth.Customer.Id);
        Assert.Empty(await RowsAsync());
    }

    private WebApplicationFactory<Program> CreateFactory(bool enabled, string? connectionIp = null, bool signUpOpen = true)
    {
        var factory = new IntegrationTestFactory(_fixture.ConnectionString, new Dictionary<string, string?>
        {
            ["Privacy:InternationalTransfer:Enabled"] = enabled ? "true" : "false",
            ["MerchantAgreement:Published"] = signUpOpen ? "true" : "false",
            ["Antiforgery:CookieSecurePolicy"] = "SameAsRequest",
            ["RateLimiting:Register:PermitLimit"] = "100"
        });
        if (connectionIp is null)
        {
            return factory;
        }

        return factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddSingleton<IStartupFilter>(new SetConnectionRemoteIpAddressFilter(connectionIp))));
    }

    private static CreateStoreDto StoreRequest(string subdomain, string? dataTransferConsentVersion) => new()
    {
        Name = "Consent Test Store",
        Address = "Test St 123",
        Subdomain = subdomain,
        Email = "store@example.com",
        Phone = "+54 11 5555-1234",
        OwnerUsername = $"owner_{subdomain}",
        OwnerPassword = "RegisterPass123!",
        Cuit = "20-12345678-6",
        AcceptTerms = true,
        AcceptDpa = true,
        DataTransferConsentVersion = dataTransferConsentVersion
    };

    private static async Task<InternationalTransferConsentConfig> ReadConsentAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/config/features");
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync());
        return document.RootElement.GetProperty("internationalTransferConsent").Deserialize<InternationalTransferConsentConfig>(JsonOptions)!;
    }

    private async Task<CustomerAuthResponse> RegisterAccountAsync(HttpClient client, string email, string? dataTransferConsentVersion)
    {
        var response = await RegisterAsync(client, email, dataTransferConsentVersion);
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<CustomerAuthResponse>(JsonOptions);
        Assert.NotNull(auth);
        return auth;
    }

    private static async Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string? dataTransferConsentVersion)
    {
        using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/antiforgery/token");
        using var tokenResponse = await client.SendAsync(tokenRequest);
        tokenResponse.EnsureSuccessStatusCode();
        var token = await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>(JsonOptions);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/register")
        {
            Content = JsonContent.Create(new CustomerRegisterRequest
            {
                Email = email,
                Password = StrongPassword,
                FullName = "Consent Shopper",
                DataTransferConsentVersion = dataTransferConsentVersion
            })
        };
        request.Headers.Add(AntiforgeryHeader, token!.Token);
        return await client.SendAsync(request);
    }

    private static async Task<Guid> CreateCartAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync(
            $"/api/storefront/carts?subdomain={StoreSubdomain}",
            new CreateOrUpdateCartRequest
            {
                Items = [new CartLineRequest { ProductId = ProductId, Quantity = 1m }]
            });
        response.EnsureSuccessStatusCode();
        var cart = await response.Content.ReadFromJsonAsync<PublicCartDto>(JsonOptions);
        return cart!.Id;
    }

    private static Task<HttpResponseMessage> PostOrderAsync(
        HttpClient client, Guid cartId, string? dataTransferConsentVersion, string? bearerToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/storefront/orders?subdomain={StoreSubdomain}")
        {
            Content = JsonContent.Create(new CreateOrderRequest
            {
                CartId = cartId,
                CustomerName = "Consent Shopper",
                CustomerEmail = $"order_{Guid.NewGuid():N}@test.com",
                FulfillmentMethod = "Pickup",
                DataTransferConsentVersion = dataTransferConsentVersion
            })
        };
        if (bearerToken is not null)
        {
            request.Headers.Authorization = new("Bearer", bearerToken);
        }

        return client.SendAsync(request);
    }

    private async Task<List<DataTransferConsent>> RowsAsync()
    {
        await using var context = _fixture.CreateContext();
        return await context.DataTransferConsents.AsNoTracking().ToListAsync();
    }

    private static string Sha256Of(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static HttpClient NewClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    private static async Task<string?> ReadCodeAsync(HttpResponseMessage response) =>
        await ReadPropertyAsync(response, "code");

    private static async Task<string?> ReadDetailAsync(HttpResponseMessage response) =>
        await ReadPropertyAsync(response, "detail");

    private static async Task<string?> ReadPropertyAsync(HttpResponseMessage response, string property)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.TryGetProperty(property, out var value) ? value.GetString() : null;
    }

    private static async Task SeedCatalogAsync(PosDbContext context)
    {
        var now = DateTime.UtcNow;
        await context.Stores.AddAsync(new Store(StoreId, "Consent Store", "1 Main St", null, null, null, null, null, null, StoreSubdomain, now));
        await context.Categories.AddAsync(new Category { Id = CategoryId, Name = "Dairy" });
        await context.Products.AddAsync(new Product(ProductId, "7891234567890", "Whole Milk 1L", null, UnitType.Unit, 0.10m, CategoryId, now, true));
        await context.StoreProducts.AddAsync(new StoreProduct
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            AddedAt = now,
            IsActive = true
        });
        await context.StoreInventories.AddAsync(new StoreInventory(Guid.NewGuid(), StoreId, ProductId, 100m, 10, now));
        await context.StoreProductPrices.AddAsync(new StoreProductPrice
        {
            Id = Guid.NewGuid(),
            StoreId = StoreId,
            ProductId = ProductId,
            Price = 3.99m,
            UpdatedAt = now
        });
        await context.SaveChangesAsync();
    }
}
