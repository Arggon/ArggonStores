using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ArggonStores.Application.Billing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Shared.Products;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Billing;

/// <summary>#973 Slice 2 HTTP gate (T-gate-*). Flag on via custom factory.</summary>
public class StoreAccessGateTests : IClassFixture<PostgreSqlDatabaseFixture<StoreAccessGateTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("97320001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("97320002-0000-4000-8000-000000000002");
    private static readonly Guid CategoryId = Guid.Parse("97320003-0000-4000-8000-000000000003");
    private static readonly Guid ProductId = Guid.Parse("97320004-0000-4000-8000-000000000004");

    private readonly PostgreSqlDatabaseFixture<StoreAccessGateTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;

    public StoreAccessGateTests(PostgreSqlDatabaseFixture<StoreAccessGateTests> fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "Gate Store", "1 Gate St", "gate-973-s2")
            .WithUser(ManagerId, "gateMgr", "Test123!", "Gate Manager", UserRole.Manager, StoreId)
            .WithCategory(CategoryId, "Gate Cat", ownerStoreId: StoreId)
            .WithProduct(ProductId, "GATE-001", "Gate Product", UnitType.Unit, 0.21m, CategoryId, ownerStoreId: StoreId)
            .WithStoreProduct(StoreId, ProductId)
            .WithInventory(StoreId, ProductId, 10)
            .WithPrice(StoreId, ProductId, 100m)
            .SaveAsync(_fixture.ConnectionString);

        await SeedB0PlanAsync();

        _factory = _fixture.GetOrCreateFactory("default", () => new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Billing:SubscriptionsEnabled"] = "true",
                    });
                });
            }));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task T_gate_2_ReadOnly_PutProduct_403()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();
        var response = await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertStoreAccessDeniedAsync(response);
    }

    [Fact]
    public async Task T_gate_3_ReadOnly_GetProduct_And_Reports_200()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/products/{ProductId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/reports?from=2026-01-01&to=2026-01-31")).StatusCode);
    }

    [Fact]
    public async Task T_gate_3b_Finance_BillingPost_Succeeds_On_ReadOnly()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();
        var response = await client.PostAsync("/api/billing/resubscribe-stub", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_3b_BillingPost_Succeeds_On_Suspended()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        var response = await client.PostAsync("/api/billing/resubscribe-stub", content: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(SubscriptionStatus.ReadOnly, null)]
    [InlineData(SubscriptionStatus.Suspended, null)]
    [InlineData(SubscriptionStatus.AwaitingPaymentMethod, SubscriptionAccessMode.BillingOnly)]
    public async Task T_gate_3c_BillingGetSubscription_Succeeds_On_Restricted(
        SubscriptionStatus status, SubscriptionAccessMode? accessMode)
    {
        // #1020 Mi suscripción page must not be a dead end under restricted access.
        await SeedSubscriptionAsync(status, accessMode);
        using var client = AuthedClient();
        var response = await client.GetAsync("/api/billing/subscription");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_4_BillingOnly_PutProduct_403_GetReports_And_StoreMeta_200()
    {
        await SeedSubscriptionAsync(
            SubscriptionStatus.AwaitingPaymentMethod,
            SubscriptionAccessMode.BillingOnly);
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/reports?from=2026-01-01&to=2026-01-31")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/stores/{StoreId}")).StatusCode);
    }

    [Fact]
    public async Task T_gate_5_Awaiting_BillingOnly_DenyMutate_NullAccessModeCoveredByUnitTest()
    {
        // DB CHECK forbids AccessMode null while Awaiting; null/unknown fail-closed is T_eval_4/5.
        await SeedSubscriptionAsync(
            SubscriptionStatus.AwaitingPaymentMethod,
            SubscriptionAccessMode.BillingOnly);
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
    }

    [Fact]
    public async Task T_gate_6_Suspended_Mutate_403_Export_200()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/reports?from=2026-01-01&to=2026-01-31")).StatusCode);
    }

    [Fact]
    public async Task T_gate_6b_Suspended_MerchantDataExport_200()
    {
        // #1023 Export stays available under Suspended (BillingSupportExportOnly).
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_6c_BillingOnly_MerchantDataExport_200()
    {
        await SeedSubscriptionAsync(
            SubscriptionStatus.AwaitingPaymentMethod,
            SubscriptionAccessMode.BillingOnly);
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
        var response = await client.GetAsync("/api/export/merchant?format=json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_7_Trial_Mutate_200()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        using var client = AuthedClient();
        // PUT may still 400 on body validation; must not be 403 store_access_denied.
        var response = await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody());
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        if (response.StatusCode == HttpStatusCode.Forbidden)
            await AssertStoreAccessDeniedAsync(response);
    }

    [Fact]
    public async Task T_gate_9_Anonymous_Storefront_Ungated()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = _factory.CreateClient();
        var response = await client.GetAsync($"/api/storefront/products?storeId={StoreId}");
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_11_MissingSubscription_DenyMutate()
    {
        // No StoreSubscriptions row for StoreId.
        using var client = AuthedClient();
        var response = await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertStoreAccessDeniedAsync(response);
    }

    [Fact]
    public async Task T_gate_10_CacheInvalidate_SeesNewCaps()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        using var scope = _factory.Services.CreateScope();
        var cache = scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>();
        var before = await cache.GetAsync(StoreId);
        Assert.NotNull(before);
        Assert.Equal(SubscriptionStatus.Trial, before!.Status);

        // Mutate DB without Invalidate so the cache stays stale.
        await using var dbScope = _factory.Services.CreateAsyncScope();
        var db = dbScope.ServiceProvider.GetRequiredService<PosDbContext>();
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE "StoreSubscriptions" SET "Status" = {(int)SubscriptionStatus.ReadOnly}, "UpdatedAt" = {DateTime.UtcNow} WHERE "StoreId" = {StoreId}""");
        Assert.Equal(1, rows);

        var stale = await cache.GetAsync(StoreId);
        Assert.Equal(SubscriptionStatus.Trial, stale!.Status);
        cache.Invalidate(StoreId);
        var fresh = await cache.GetAsync(StoreId);
        Assert.Equal(SubscriptionStatus.ReadOnly, fresh!.Status);
    }


    [Fact]
    public async Task T_gate_1_FlagOff_ReadOnly_PutStillSucceeds()
    {
        // Separate factory with flag off.
        await using var factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Billing:SubscriptionsEnabled"] = "false",
                    });
                });
            });
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        var response = await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody());
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_M1_PublicStore_WithManagerToken_200()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        var response = await client.GetAsync("/api/public/stores/gate-973-s2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_M2_MarketplaceGetProductStores_WithManagerToken_200()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        var response = await client.GetAsync($"/api/marketplace/products/{ProductId}/stores");
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_M3_Suspended_WebhookRequeue_NotStoreAccessDenied()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        // Unknown id → 404 from controller after gate allows Support.
        var response = await client.PostAsync($"/api/webhooks/events/{Guid.NewGuid()}/requeue", content: null);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("store_access_denied", body);
        }
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_L5_Suspended_AgreementAcceptance_403_CatalogMutate()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync(
            $"/api/stores/{StoreId}/agreement-acceptance",
            new { acceptTerms = true, acceptDpa = true });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertStoreAccessDeniedAsync(response);
    }

    [Fact]
    public async Task T_auth_2_StaffWithoutStoreId_403()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestTokenWithoutStore(ManagerId, "Manager"));
        var response = await client.GetAsync($"/api/products/{ProductId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task T_gate_Suspended_GetProduct_403()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Suspended);
        using var client = AuthedClient();
        var response = await client.GetAsync($"/api/products/{ProductId}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertStoreAccessDeniedAsync(response);
    }

    /// <summary>
    /// #1067 / Security P2 on #1077: when Billing:SubscriptionsEnabled is off, the
    /// Mi suscripción surface returns 404 even if a StoreSubscription row exists.
    /// GET /api/billing/access stays OK so the client can hide nav.
    /// </summary>
    [Theory]
    [InlineData("GET", "/api/billing/subscription", false)]
    [InlineData("POST", "/api/billing/resubscribe-stub", false)]
    [InlineData("POST", "/api/billing/subscription/baja", true)]
    [InlineData("POST", "/api/billing/subscription/arrepentimiento", true)]
    public async Task T_1067_FlagOff_SeededSubscription_BillingSurface_404(
        string method, string path, bool withBody)
    {
        await using var factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Billing:SubscriptionsEnabled"] = "false",
                    });
                });
            });
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));

        HttpResponseMessage response;
        if (method == "GET")
        {
            response = await client.GetAsync(path);
        }
        else if (withBody)
        {
            response = await client.PostAsJsonAsync(path, new { reason = "Baja", note = "" });
        }
        else
        {
            response = await client.PostAsync(path, content: null);
        }

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task T_1067_FlagOff_GetAccess_StillReturnsSubscriptionsDisabled()
    {
        await using var factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Billing:SubscriptionsEnabled"] = "false",
                    });
                });
            });
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));

        var response = await client.GetAsync("/api/billing/access");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(doc.RootElement.GetProperty("subscriptionsEnabled").GetBoolean());
    }


    // --- #973 PD3: PastDue path through existing Slice 2 gate ---

    [Fact]
    public async Task T_pd3_1_PastDue_InsideReadOnlyFromDay_PutProduct_Not403()
    {
        // Full access until day 15 (Option B). GraceStartedAt = now.
        await SeedSubscriptionAsync(
            SubscriptionStatus.PastDue,
            graceKind: SubscriptionGraceKind.PastDue);
        using var client = AuthedClient();
        var response = await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody());
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task T_pd3_2_PastDue_PastReadOnlyFromDay_PutProduct_403_BillingOk()
    {
        await SeedSubscriptionAsync(
            SubscriptionStatus.PastDue,
            graceKind: SubscriptionGraceKind.PastDue,
            graceStartedAt: DateTime.UtcNow.AddDays(-15));
        using var client = AuthedClient();
        var put = await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody());
        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        await AssertStoreAccessDeniedAsync(put);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/billing/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/billing/resubscribe-stub", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/products/{ProductId}")).StatusCode);
    }

    [Fact]
    public async Task T_pd3_3_PastDue_PastSuspendFromDay_SoftSuspended_CatalogGet403_BillingOk()
    {
        // Soft-enforce Suspended caps while Status still PastDue (gap-job lag).
        await SeedSubscriptionAsync(
            SubscriptionStatus.PastDue,
            graceKind: SubscriptionGraceKind.PastDue,
            graceStartedAt: DateTime.UtcNow.AddDays(-30));
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/products/{ProductId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/billing/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/billing/access")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
    }

    [Fact]
    public async Task T_pd3_4_ReadOnly_FromPastDue_BillingAndExportReachable()
    {
        await SeedSubscriptionAsync(
            SubscriptionStatus.ReadOnly,
            graceKind: SubscriptionGraceKind.PastDue,
            graceStartedAt: DateTime.UtcNow.AddDays(-16));
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/billing/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/billing/resubscribe-stub", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/products/{ProductId}")).StatusCode);
    }

    [Fact]
    public async Task T_pd3_5_Suspended_BlocksCatalog_AllowsBillingSupportExport()
    {
        await SeedSubscriptionAsync(
            SubscriptionStatus.Suspended,
            graceKind: SubscriptionGraceKind.PastDue,
            graceStartedAt: DateTime.UtcNow.AddDays(-40));
        using var client = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/products/{ProductId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/billing/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/billing/resubscribe-stub", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/export/merchant?format=json")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/reports?from=2026-01-01&to=2026-01-31")).StatusCode);
    }

    [Fact]
    public async Task T_pd3_6_StoreIsolation_SuspendedStoreA_DoesNotBlockActiveStoreB()
    {
        var storeB = Guid.Parse("97320011-0000-4000-8000-000000000011");
        var managerB = Guid.Parse("97320012-0000-4000-8000-000000000012");
        var categoryB = Guid.Parse("97320013-0000-4000-8000-000000000013");
        var productB = Guid.Parse("97320014-0000-4000-8000-000000000014");

        await new TestDataBuilder()
            .WithStore(storeB, "Gate Store B", "2 Gate St", "gate-973-pd3-b")
            .WithUser(managerB, "gateMgrB", "Test123!", "Gate Manager B", UserRole.Manager, storeB)
            .WithCategory(categoryB, "Gate Cat B", ownerStoreId: storeB)
            .WithProduct(productB, "GATE-B-001", "Gate Product B", UnitType.Unit, 0.21m, categoryB, ownerStoreId: storeB)
            .WithStoreProduct(storeB, productB)
            .WithInventory(storeB, productB, 10)
            .WithPrice(storeB, productB, 100m)
            .SaveAsync(_fixture.ConnectionString);

        await SeedSubscriptionAsync(
            SubscriptionStatus.Suspended,
            graceKind: SubscriptionGraceKind.PastDue,
            graceStartedAt: DateTime.UtcNow.AddDays(-40));
        await SeedSubscriptionForStoreAsync(
            storeB,
            SubscriptionStatus.Active);

        using var clientA = AuthedClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await clientA.PutAsJsonAsync($"/api/products/{ProductId}", UpdateBody())).StatusCode);

        using var clientB = _factory.CreateClient();
        clientB.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(storeB, managerB, "Manager"));
        var putB = await clientB.PutAsJsonAsync($"/api/products/{productB}", new UpdateProductRequest
        {
            Barcode = "GATE-B-001",
            Name = "Gate Product B Updated",
            CategoryId = categoryB,
            UnitType = "Unit",
            TaxRate = 0.21m,
            Price = 100m,
        });
        Assert.NotEqual(HttpStatusCode.Forbidden, putB.StatusCode);

        // Tenant isolation: store A token must not read store B's product as own catalog.
        var cross = await clientA.GetAsync($"/api/products/{productB}");
        Assert.True(
            cross.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden,
            $"expected 404/403 for cross-tenant product, got {cross.StatusCode}");
    }

    private static string GenerateTestTokenWithoutStore(Guid userId, string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"user-{userId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private HttpClient AuthedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        return client;
    }

    private static UpdateProductRequest UpdateBody() => new()
    {
        Barcode = "GATE-001",
        Name = "Gate Product Updated",
        CategoryId = CategoryId,
        UnitType = "Unit",
        TaxRate = 0.21m,
        Price = 100m,
    };

    private async Task SeedB0PlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private Task SeedSubscriptionAsync(
        SubscriptionStatus status,
        SubscriptionAccessMode? accessMode = null,
        SubscriptionGraceKind? graceKind = null,
        DateTime? graceStartedAt = null) =>
        SeedSubscriptionForStoreAsync(StoreId, status, accessMode, graceKind, graceStartedAt);

    private async Task SeedSubscriptionForStoreAsync(
        Guid storeId,
        SubscriptionStatus status,
        SubscriptionAccessMode? accessMode = null,
        SubscriptionGraceKind? graceKind = null,
        DateTime? graceStartedAt = null)
    {
        // Options-only fixture context (no ITenantContext) — StoreSubscription is
        // ITenantScoped; do not seed via the fail-closed factory PosDbContext.
        await using var db = _fixture.CreateContext();
        var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == storeId);
        if (existing is not null)
            db.StoreSubscriptions.Remove(existing);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var sub = StoreSubscription.CreateTrial(storeId, now, SubscriptionPlan.SeedIds.B0);
        SetProp(sub, nameof(StoreSubscription.Status), status);
        // AccessMode CHECK: only when AwaitingPaymentMethod.
        if (status == SubscriptionStatus.AwaitingPaymentMethod)
            SetProp(sub, nameof(StoreSubscription.AccessMode), accessMode ?? SubscriptionAccessMode.BillingOnly);
        else
            SetProp(sub, nameof(StoreSubscription.AccessMode), (SubscriptionAccessMode?)null);

        if (graceStartedAt is not null
            || status is SubscriptionStatus.PastDue or SubscriptionStatus.AwaitingPaymentMethod or SubscriptionStatus.ReadOnly or SubscriptionStatus.Suspended)
            SetProp(sub, nameof(StoreSubscription.GraceStartedAt), graceStartedAt ?? now);

        if (graceKind is not null)
            SetProp(sub, nameof(StoreSubscription.GraceKind), graceKind);

        db.StoreSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        if (_factory is not null)
        {
            using var scope = _factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(storeId);
        }
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private static async Task AssertStoreAccessDeniedAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("store_access_denied", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal("store_access_denied", doc.RootElement.GetProperty("code").GetString());
    }

    private static string GenerateTestToken(Guid storeId, Guid userId, string role)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("StoreId", storeId.ToString()),
            new("UserId", userId.ToString()),
            new("Username", $"user-{userId:N}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"user-{userId:N}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        var token = new JwtSecurityToken(
            issuer: "ArggonStores",
            audience: "ArggonStores",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
