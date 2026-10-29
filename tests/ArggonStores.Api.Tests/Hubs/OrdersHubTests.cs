using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ArggonStores.Api.Hubs;
using ArggonStores.Application.Billing;
using ArggonStores.Application.Orders;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ArggonStores.Tests.Common;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Hubs;

public class OrdersHubTests : IClassFixture<PostgreSqlDatabaseFixture<OrdersHubTests>>, IAsyncLifetime
{
    private WebApplicationFactory<Program> _factory = null!;

    private static readonly Guid StoreId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private readonly PostgreSqlDatabaseFixture<OrdersHubTests> _fixture;

    public OrdersHubTests(PostgreSqlDatabaseFixture<OrdersHubTests> fixture)
    {
        _fixture = fixture;
    }

    // #928: staff tokens are only honoured while their store exists and is active.
    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await new TestDataBuilder().WithStore(StoreId, "Hub Store", "Addr", "orders-hub-store").SaveAsync(_fixture.ConnectionString);
        await SeedB0AndTrialAsync();
        _factory = new IntegrationTestFactory(_fixture.ConnectionString)
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Billing:SubscriptionsEnabled"] = "true",
                    });
                });
            });
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Connect_WithoutToken_HandshakeFails()
    {
        var connection = BuildConnection(accessToken: null);

        await Assert.ThrowsAsync<HttpRequestException>(() => connection.StartAsync());

        await connection.DisposeAsync();
    }

    [Fact]
    public async Task Connect_WithValidManagerToken_JoinsStoreGroup()
    {
        var token = GenerateTestToken("Manager", StoreId);
        var connection = BuildConnection(accessToken: token);

        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string>("orderChanged", payload => received.TrySetResult(payload));

        // Issue #260: wait for the server-side group join ack before sending to the group,
        // otherwise the send can race the join and be silently dropped.
        var storeJoined = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<object?>("storeJoined", payload => storeJoined.TrySetResult(payload));

        await connection.StartAsync();
        await storeJoined.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var hubContext = _factory.Services.GetRequiredService<IHubContext<OrdersHub>>();
        await hubContext.Clients.Group($"store-{StoreId}").SendAsync("orderChanged", "hello-from-server");

        var payload = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("hello-from-server", payload);

        await connection.DisposeAsync();
    }

    [Fact]
    public async Task Connect_WithCashierToken_JoinsStoreGroup()
    {
        var token = GenerateTestToken("Cashier", StoreId);
        var connection = BuildConnection(accessToken: token);

        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string>("orderChanged", payload => received.TrySetResult(payload));

        // Issue #260: wait for the server-side group join ack before sending to the group,
        // otherwise the send can race the join and be silently dropped.
        var storeJoined = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<object?>("storeJoined", payload => storeJoined.TrySetResult(payload));

        await connection.StartAsync();
        await storeJoined.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var hubContext = _factory.Services.GetRequiredService<IHubContext<OrdersHub>>();
        await hubContext.Clients.Group($"store-{StoreId}").SendAsync("orderChanged", "cashier-hello");

        var payload = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("cashier-hello", payload);

        await connection.DisposeAsync();
    }


    [Fact]
    public async Task Connect_WhenSuspended_AbortsConnection()
    {
        await SetSubscriptionStatusAsync(SubscriptionStatus.Suspended);
        var token = GenerateTestToken("Manager", StoreId);
        var connection = BuildConnection(accessToken: token);

        var storeJoined = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<object?>("storeJoined", payload => storeJoined.TrySetResult(payload));

        try
        {
            await connection.StartAsync();
        }
        catch (Exception)
        {
            // Abort may surface as a failed handshake or a closed connection.
        }

        // Must not stay connected with a completed group join.
        var joined = await Task.WhenAny(storeJoined.Task, Task.Delay(TimeSpan.FromSeconds(2)));
        Assert.NotSame(storeJoined.Task, joined);
        Assert.NotEqual(HubConnectionState.Connected, connection.State);
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task Publish_AfterCapsDrop_DoesNotDeliverOrderChanged()
    {
        await SetSubscriptionStatusAsync(SubscriptionStatus.Trial);
        var token = GenerateTestToken("Manager", StoreId);
        var connection = BuildConnection(accessToken: token);

        var received = new TaskCompletionSource<(Guid, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<Guid, string>("OrderChanged", (id, status) => received.TrySetResult((id, status)));
        var storeJoined = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<object?>("storeJoined", payload => storeJoined.TrySetResult(payload));

        await connection.StartAsync();
        await storeJoined.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Drop caps while connection stays open (Security P2).
        await SetSubscriptionStatusAsync(SubscriptionStatus.Suspended);

        var publisher = _factory.Services.GetRequiredService<IOrderChangedPublisher>();
        await publisher.PublishAsync(StoreId, Guid.NewGuid(), "PendingPayment");

        var completed = await Task.WhenAny(received.Task, Task.Delay(TimeSpan.FromSeconds(2)));
        Assert.NotSame(received.Task, completed);
        Assert.False(received.Task.IsCompletedSuccessfully);

        await connection.DisposeAsync();
    }

    private async Task SeedB0AndTrialAsync()
    {
        await using var context = _fixture.CreateContext();
        if (!await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            context.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m,
                isSelfServe: true, DateTime.UtcNow));
            await context.SaveChangesAsync();
        }
        await SetSubscriptionStatusAsync(SubscriptionStatus.Trial, context);
    }

    private async Task SetSubscriptionStatusAsync(SubscriptionStatus status, PosDbContext? existing = null)
    {
        await using var owned = existing is null ? _fixture.CreateContext() : null;
        var context = existing ?? owned!;
        var row = await context.StoreSubscriptions.SingleOrDefaultAsync(s => s.StoreId == StoreId);
        if (row is not null)
            context.StoreSubscriptions.Remove(row);
        await context.SaveChangesAsync();
        var sub = StoreSubscription.CreateTrial(StoreId, DateTime.UtcNow, SubscriptionPlan.SeedIds.B0);
        typeof(StoreSubscription).GetProperty(nameof(StoreSubscription.Status))!.SetValue(sub, status);
        context.StoreSubscriptions.Add(sub);
        await context.SaveChangesAsync();
        if (_factory is not null)
        {
            using var scope = _factory.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IStoreSubscriptionAccessCache>().Invalidate(StoreId);
        }
    }

    private HubConnection BuildConnection(string? accessToken)
    {
        var url = new Uri(_factory.Server.BaseAddress, "/hubs/orders");

        return new HubConnectionBuilder()
            .WithUrl(url, options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;

                if (accessToken is not null)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
    }

    private static string GenerateTestToken(string role, Guid? storeId = null)
    {
        var secret = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired";
        var issuer = "ArggonStores";
        var audience = "ArggonStores";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("UserId", Guid.NewGuid().ToString()),
            new("Username", $"test{role.ToLower()}"),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Sub, $"test{role.ToLower()}"),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (storeId.HasValue)
            claims.Add(new Claim("StoreId", storeId.Value.ToString()));

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
