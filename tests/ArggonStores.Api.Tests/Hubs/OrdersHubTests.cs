using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ArggonStores.Api.Hubs;
using ArggonStores.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ArggonStores.Tests.Hubs;

public class OrdersHubTests : IAsyncLifetime
{
    private readonly WebApplicationFactory<Program> _factory;

    private static readonly Guid StoreId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    public OrdersHubTests()
    {
        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Jwt:Secret"] = "ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired",
                        ["Jwt:Issuer"] = "ArggonStores",
                        ["Jwt:Audience"] = "ArggonStores",
                        ["Jwt:ExpiryHours"] = "8",
                        ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=test_unused;Username=test;Password=test"
                    });
                });

                builder.ConfigureServices(services =>
                {
                    var dbName = $"OrdersHubTestDb_{Guid.NewGuid()}";
                    services.AddDbContext<PosDbContext>(options =>
                        options.UseInMemoryDatabase(dbName));
                });
            });
    }

    public async Task InitializeAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PosDbContext>();
        await context.Database.EnsureCreatedAsync();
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

        await connection.StartAsync();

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

        await connection.StartAsync();

        var hubContext = _factory.Services.GetRequiredService<IHubContext<OrdersHub>>();
        await hubContext.Clients.Group($"store-{StoreId}").SendAsync("orderChanged", "cashier-hello");

        var payload = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("cashier-hello", payload);

        await connection.DisposeAsync();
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
