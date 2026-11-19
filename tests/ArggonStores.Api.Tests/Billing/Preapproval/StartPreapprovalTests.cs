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
using ArggonStores.Shared.Billing;
using ArggonStores.Tests.Billing.Sandbox;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Billing.Preapproval;

/// <summary>#973 Slice 3a T-mp-1/2/5 + Security/Reviewer follow-ups — hosted preapproval start against FakePlatformMercadoPagoClient.</summary>
public class StartPreapprovalTests : IClassFixture<PostgreSqlDatabaseFixture<StartPreapprovalTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("97330001-0000-4000-8000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("97330002-0000-4000-8000-000000000002");

    private readonly PostgreSqlDatabaseFixture<StartPreapprovalTests> _fixture;
    private WebApplicationFactory<Program> _factory = null!;
    private FakePlatformMercadoPagoClient _fakeMp = null!;

    public StartPreapprovalTests(PostgreSqlDatabaseFixture<StartPreapprovalTests> fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder()
            .WithStore(StoreId, "S3a Store", "1 Preapproval St", "s3a-973")
            .WithUser(ManagerId, "s3aMgr", "Test123!", "S3a Manager", UserRole.Manager, StoreId)
            .SaveAsync(_fixture.ConnectionString);

        await SeedB0PlanAsync();
        // #1269: every startable path now requires a complete receptor (same rules as the invoice
        // worker). Tests that exercise the refusal clear or corrupt it explicitly.
        await SeedCompleteReceptorAsync();
        _fakeMp = new FakePlatformMercadoPagoClient();

        _factory = new IntegrationTestFactory(
                _fixture.ConnectionString,
                extraConfig: DefaultConfig(),
                configureTestServices: services =>
                {
                    services.RemoveAll<IPlatformMercadoPagoClient>();
                    services.AddSingleton<IPlatformMercadoPagoClient>(_fakeMp);
                });
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private static Dictionary<string, string?> DefaultConfig() => new()
    {
        ["Billing:SubscriptionsEnabled"] = "true",
        ["PlatformMercadoPago:AccessToken"] = "APP_USR-test-platform-token",
        ["PlatformMercadoPago:WebhookSecret"] = "test-platform-webhook-secret",
        ["Cors:AllowAnyOrigin"] = "false",
        ["Cors:AllowedOrigins:0"] = "https://pos.example",
        // #1269: without a condition table nothing can be complete; the fixture seed stands in for
        // the contador-signed CondicionIVAReceptorId table (only ConfigSeed values, never ARCA IDs).
        ["Billing:Receptor:ConditionSeed:0:Key"] = ReceptorDocRules.ConsumidorFinal,
        ["Billing:Receptor:ConditionSeed:0:CondicionIvaReceptorId"] = "94",
    };

    [Fact]
    public async Task T_mp_1_ClientAmount_Rejected_And_ServerPlanAmount_Used()
    {
        // #1103: mid-trial start is blocked; this test targets the client-field/amount gate only.
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);

        using var client = AuthedClient();
        var bad = await client.PostAsJsonAsync("/api/billing/preapproval/start", new
        {
            returnUrl = "https://pos.example/billing",
            amount = 1m,
            planCode = "B9",
        });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using (var doc = JsonDocument.Parse(await bad.Content.ReadAsStringAsync()))
            Assert.Equal("client_amount_forbidden", doc.RootElement.GetProperty("code").GetString());

        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);

        var ok = await client.PostAsJsonAsync("/api/billing/preapproval/start", new
        {
            returnUrl = "https://pos.example/billing",
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(1, _fakeMp.CreatePreapprovalCalls);
        Assert.NotNull(_fakeMp.LastCreateRequest);
        Assert.Equal(19999.00m, _fakeMp.LastCreateRequest!.AmountArs);
        Assert.Equal("ARS", _fakeMp.LastCreateRequest.Currency);
        Assert.Equal($"store:{StoreId}", _fakeMp.LastCreateRequest.ExternalReference);
        Assert.Equal($"preapproval:store:{StoreId}", _fakeMp.LastCreateRequest.IdempotencyKey);
        Assert.Equal("https://pos.example/billing", _fakeMp.LastCreateRequest.BackUrl);
    }

    [Fact]
    public async Task T_mp_2_ReturnsInitPoint_And_PersistsMpPreapprovalId()
    {
        // #1103: mid-trial start is blocked; use a billing-capable non-trial status.
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { returnUrl = "https://pos.example/x" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<StartPreapprovalResponseDto>();
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body!.InitPoint));
        Assert.StartsWith("https://sandbox.mercadopago.com/", body.InitPoint, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(body.PreapprovalId));

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Equal(body.PreapprovalId, sub.MpPreapprovalId);
    }

    [Fact]
    public async Task T_mp_5_BillingCapable_Statuses_CanStart_ActiveWithLink_Conflicts()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();
        var first = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var again = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        using var doc = JsonDocument.Parse(await again.Content.ReadAsStringAsync());
        Assert.Equal("preapproval_already_linked", doc.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    // Protocol-relative / scheme tricks.
    [InlineData("//evil.com/x")]
    [InlineData("///evil.com")]
    [InlineData("https:evil.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    // Userinfo / authority confusion.
    [InlineData("https://pos.example@evil.com/x")]
    [InlineData("https://allowed@evil.com")]
    [InlineData("https://pos.example:443@evil.com/x")]
    [InlineData("https://evil.com\\@pos.example")]
    [InlineData("https://pos.example\\@evil.com")]
    // Lookalike / suffix / prefix hosts.
    [InlineData("https://pos.example.evil.com/x")]
    [InlineData("https://evil.com/pos.example")]
    [InlineData("https://pos.examp1e.com/x")]
    [InlineData("https://pos.example..evil.com/x")]
    // Trailing dot / mixed case trailing dot / non-default port / http.
    [InlineData("https://pos.example./billing")]
    [InlineData("https://POS.EXAMPLE./billing")]
    [InlineData("https://pos.example:8443/billing")]
    [InlineData("http://pos.example/billing")]
    // Encoded characters / whitespace.
    [InlineData("https://pos%2Eexample/billing")]
    [InlineData("https://pos.example%2F.evil.com")]
    [InlineData("https://pos.example /billing")]
    [InlineData(" https://pos.example.evil.com")]
    // Unparsable.
    [InlineData("not a url")]
    public async Task T_mp_12_Hostile_ReturnUrl_IsRejected(string returnUrl)
    {
        // #1104 Reviewer L1: hostile returnUrl inputs must be rejected with `return_url_forbidden`
        // before any MP call (the redirect target is an external boundary; never trust client Host).
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();

        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { returnUrl });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("return_url_forbidden", doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task T_mp_14_Missing_ReturnUrl_IsOmitted(string? returnUrl)
    {
        // No redirect target requested → no BackUrl sent to MP (not an error).
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();

        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { returnUrl });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(_fakeMp.LastCreateRequest);
        Assert.Null(_fakeMp.LastCreateRequest!.BackUrl);
    }

    [Theory]
    [InlineData("HTTPS://POS.EXAMPLE/billing", "https://pos.example/billing")]
    [InlineData("https://pos.example:443/billing", "https://pos.example/billing")]
    [InlineData("  https://pos.example/billing  ", "https://pos.example/billing")]
    [InlineData("https://pos.example/billing?x=1#frag", "https://pos.example/billing?x=1")]
    [InlineData("https://pos.example", "https://pos.example/")]
    public async Task T_mp_13_Safe_ReturnUrl_IsNormalized_NotEchoed(string returnUrl, string expectedBackUrl)
    {
        // Accepted inputs are canonicalized (scheme/host case, default port, trimmed, no fragment)
        // before being sent to MP as BackUrl; the raw client string is never echoed.
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        using var client = AuthedClient();

        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { returnUrl });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(_fakeMp.LastCreateRequest);
        Assert.Equal(expectedBackUrl, _fakeMp.LastCreateRequest!.BackUrl);
    }

    [Fact]
    public async Task ReturnUrl_NotInAllowlist_IsRejected()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new
        {
            returnUrl = "https://evil.example/phish",
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("return_url_forbidden", doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task Cancelled_Start_TransitionsToAwaitingBillingOnly()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Cancelled);
        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new
        {
            returnUrl = "https://pos.example/billing",
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, _fakeMp.CreatePreapprovalCalls);

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Equal(SubscriptionStatus.AwaitingPaymentMethod, sub.Status);
        Assert.Equal(SubscriptionAccessMode.BillingOnly, sub.AccessMode);
        Assert.False(string.IsNullOrEmpty(sub.MpPreapprovalId));
    }

    [Fact]
    public async Task FlagOff_Returns404()
    {
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        await using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "false",
            },
            configureTestServices: services =>
            {
                services.RemoveAll<IPlatformMercadoPagoClient>();
                services.AddSingleton<IPlatformMercadoPagoClient>(_fakeMp);
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task T_mp_9_MidTrial_Start_IsBlocked_WithClearError()
    {
        // #1103 Finance N1 (option B): a seller inside the free trial cannot start the hosted
        // preapproval; MP's auto_recurring.start_date is only honoured with end_date, so sending it
        // without end_date could charge immediately on authorization. The start is blocked instead.
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);
        DateTime trialEnd;
        await using (var db = _fixture.CreateContext())
            trialEnd = (await db.StoreSubscriptions.SingleAsync(x => x.StoreId == StoreId)).TrialEndsAt;

        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("trial_active", doc.RootElement.GetProperty("code").GetString());
        var detail = doc.RootElement.GetProperty("detail").GetString();
        Assert.Contains(trialEnd.ToString("yyyy-MM-dd"), detail, StringComparison.Ordinal);
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task T_mp_10_StaleTrial_Status_Start_IsAllowed()
    {
        // Status still Trial but the trial end is in the past (sweeper lag): starting is allowed.
        await SeedSubscriptionAsync(
            SubscriptionStatus.Trial, trialEndsAt: DateTime.UtcNow.AddMinutes(-5));

        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task T_mp_11_ResubscribeMidTrial_StartsImmediately()
    {
        // Finance C3 rule: only an ACTIVE trial blocks the start. A cancelled seller who resubscribes
        // mid-trial is not deferred to the former trial end (billing-only access must not last 3 months).
        await SeedSubscriptionAsync(
            SubscriptionStatus.Cancelled, trialEndsAt: DateTime.UtcNow.AddDays(30));

        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task Receptor_Missing_Start_Refused_NoMpPreapproval()
    {
        // #1269 flag-on blocker: the UI lock is not a substitute for the server check. A Manager who
        // POSTs directly without a saved receptor must be refused (409, stable code) with no MP
        // create — otherwise the platform could charge for a subscription the worker cannot invoice.
        await ClearReceptorProfileAsync();
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);

        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            Assert.Equal("receptor_incomplete", doc.RootElement.GetProperty("code").GetString());
            Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("detail").GetString()));
        }
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);

        await using var db = _fixture.CreateContext();
        var sub = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        Assert.Null(sub.MpPreapprovalId);
    }

    [Fact]
    public async Task Receptor_SavedConditionNoLongerOffered_Start_Refused_NoMpPreapproval()
    {
        // #1269 / AC-22: a saved profile is re-resolved against the current catalog at issue time.
        // A condition key the catalog no longer offers is incomplete → refuse before any MP call.
        await SeedNoLongerOfferedConditionAsync();
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);

        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            Assert.Equal("receptor_incomplete", doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task Receptor_CatalogEmpty_FailsClosed_NoMpPreapproval()
    {
        // #1269 + #1266-condition-seed-or-feparam: with the shipped empty ConditionSeed (no
        // contador-signed table yet) nothing resolves as complete, so flag-on still refuses every
        // start and never calls Mercado Pago. This is the default production shape.
        await SeedSubscriptionAsync(SubscriptionStatus.ReadOnly);
        await using var factory = new IntegrationTestFactory(
            _fixture.ConnectionString,
            extraConfig: new Dictionary<string, string?>
            {
                ["Billing:SubscriptionsEnabled"] = "true",
                ["PlatformMercadoPago:AccessToken"] = "APP_USR-test-platform-token",
                ["PlatformMercadoPago:WebhookSecret"] = "test-platform-webhook-secret",
                ["Cors:AllowAnyOrigin"] = "false",
                ["Cors:AllowedOrigins:0"] = "https://pos.example",
            },
            configureTestServices: services =>
            {
                services.RemoveAll<IPlatformMercadoPagoClient>();
                services.AddSingleton<IPlatformMercadoPagoClient>(_fakeMp);
            });

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            Assert.Equal("receptor_incomplete", doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

    [Fact]
    public async Task Receptor_Complete_ActiveTrial_StillBlockedByTrialGate()
    {
        // #1269: a complete receptor is not a start license — the existing #1103 trial gate still
        // wins for an active trial (409 trial_active, no MP call).
        await SeedSubscriptionAsync(SubscriptionStatus.Trial);

        using var client = AuthedClient();
        var response = await client.PostAsJsonAsync("/api/billing/preapproval/start", new { });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
            Assert.Equal("trial_active", doc.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, _fakeMp.CreatePreapprovalCalls);
    }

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

    /// <summary>
    /// #1269: the profile a Manager saves through <c>PUT /api/billing/receptor</c> with the fixture
    /// seed (Consumidor final → DNI 96, CondicionIVAReceptorId 94). Complete under the worker rules.
    /// </summary>
    private async Task SeedCompleteReceptorAsync()
    {
        await using var db = _fixture.CreateContext();
        var store = await db.Stores.SingleAsync(s => s.Id == StoreId);
        store.SetReceptorProfile(
            ReceptorDocRules.ConsumidorFinal,
            condicionIvaId: 94,
            docTipo: ReceptorDocRules.DocTipoDni,
            docNro: "12345678",
            name: "Ana Pérez",
            utcNow: DateTime.UtcNow);
        await db.SaveChangesAsync();
    }

    /// <summary>#1269: no saved receptor profile at all (columns null, version 0).</summary>
    private async Task ClearReceptorProfileAsync()
    {
        await using var db = _fixture.CreateContext();
        await db.Stores
            .Where(s => s.Id == StoreId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.ReceptorConditionKey, (string?)null)
                .SetProperty(s => s.ReceptorCondicionIvaId, (int?)null)
                .SetProperty(s => s.ReceptorDocTipo, (int?)null)
                .SetProperty(s => s.ReceptorDocNro, (string?)null)
                .SetProperty(s => s.ReceptorName, (string?)null)
                .SetProperty(s => s.ReceptorProfileVersion, 0));
    }

    /// <summary>#1269 / AC-22: saved key that the current catalog no longer offers.</summary>
    private async Task SeedNoLongerOfferedConditionAsync()
    {
        await using var db = _fixture.CreateContext();
        var store = await db.Stores.SingleAsync(s => s.Id == StoreId);
        store.SetReceptorProfile(
            "NoResponsable",
            condicionIvaId: 94,
            docTipo: ReceptorDocRules.DocTipoDni,
            docNro: "12345678",
            name: "Ana Pérez",
            utcNow: DateTime.UtcNow);
        await db.SaveChangesAsync();
    }

    private async Task SeedSubscriptionAsync(
        SubscriptionStatus status,
        SubscriptionAccessMode? accessMode = null,
        DateTime? trialEndsAt = null)
    {
        await using var db = _fixture.CreateContext();
        var existing = await db.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == StoreId);
        if (existing is not null)
            db.StoreSubscriptions.Remove(existing);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var sub = StoreSubscription.CreateTrial(StoreId, now, SubscriptionPlan.SeedIds.B0);
        SetProp(sub, nameof(StoreSubscription.Status), status);
        if (status == SubscriptionStatus.AwaitingPaymentMethod)
            SetProp(sub, nameof(StoreSubscription.AccessMode), accessMode ?? SubscriptionAccessMode.BillingOnly);
        else
            SetProp(sub, nameof(StoreSubscription.AccessMode), (SubscriptionAccessMode?)null);
        if (status is SubscriptionStatus.PastDue or SubscriptionStatus.AwaitingPaymentMethod)
            SetProp(sub, nameof(StoreSubscription.GraceStartedAt), now);
        if (trialEndsAt is not null)
            SetProp(sub, nameof(StoreSubscription.TrialEndsAt), trialEndsAt.Value);

        db.StoreSubscriptions.Add(sub);
        await db.SaveChangesAsync();

        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
    }

    private HttpClient AuthedClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken(StoreId, ManagerId, "Manager"));
        return client;
    }

    private static void SetProp(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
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
