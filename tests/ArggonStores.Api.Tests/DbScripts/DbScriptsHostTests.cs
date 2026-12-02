using ArggonStores.DbScripts;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Tests.DbScripts;

public class DbScriptsHostTests
{
    private const string UnreachableConnection =
        "Host=127.0.0.1;Port=1;Database=dbscripts_di_only;Username=none;Password=none";

    public static TheoryData<string> CommandNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in DbScriptsHost.Commands.Keys)
            data.Add(name);
        return data;
    }

    [Theory]
    [MemberData(nameof(CommandNames))]
    public void Host_Resolves_PosDbContext_WithCommandTenantScope(string name)
    {
        var command = DbScriptsHost.Commands[name];
        using var host = DbScriptsHost.Build([], UseConnection(UnreachableConnection));
        using var scope = host.Services.CreateScope();

        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        using (DbScriptsHost.EnterTenantScope(scope.ServiceProvider, command))
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();

            Assert.Same(tenant, dbContext.TenantContext);
            Assert.False(tenant.HasStore);
            Assert.Equal(command.PlatformReason is not null, tenant.IsPlatform);
        }

        Assert.False(tenant.IsPlatform);
        Assert.False(tenant.HasStore);
    }

    [Fact]
    public void Commands_TenantScopes_ArePinned()
    {
        Assert.Equal(
            ["backfill-payment-ids", "check-missing-store-prices", "list", "migrate", "verify"],
            DbScriptsHost.Commands.Keys.Order(StringComparer.Ordinal));
        Assert.Null(DbScriptsHost.Commands["backfill-payment-ids"].PlatformReason);
        Assert.All(["list", "migrate", "verify"], name => Assert.Null(DbScriptsHost.Commands[name].PlatformReason));
        Assert.Equal(
            DbScriptsHost.CheckMissingStorePricesPlatformReason,
            DbScriptsHost.Commands["check-missing-store-prices"].PlatformReason);
    }

    [Fact]
    public async Task RunAsync_WithoutCommand_ListsEveryCommandAndTheMigrationOptions()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DbScriptsHost.RunAsync([], output, error);

        Assert.Equal(0, exitCode);
        var usage = output.ToString();
        Assert.All(["backfill-payment-ids", "check-missing-store-prices", "list", "migrate", "verify"],
            name => Assert.Contains($"  {name}", usage, StringComparison.Ordinal));
        Assert.Contains(SchemaMigrations.Usage, usage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsync_MigrateWithoutExpectations_Returns2_WithoutBuildingHost()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DbScriptsHost.RunAsync(["migrate"], output, error, UseConnection(UnreachableConnection));

        Assert.Equal(2, exitCode);
        Assert.Contains("migrate requires --expect-pending", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("migrate requires --expect-last-applied", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--lock-timeout", "5minutes")]
    [InlineData("--command-timeout", "0")]
    [InlineData("--expect-pending", "not-a-migration")]
    [InlineData("--expect-last-applied", "'; DROP")]
    public async Task RunAsync_MigrateWithInvalidOptions_Returns2(string option, string value)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DbScriptsHost.RunAsync(["migrate", "--expect-pending", "none", "--expect-last-applied", "none", option, value], output, error, UseConnection(UnreachableConnection));

        Assert.Equal(2, exitCode);
        Assert.Contains($"{option} must be", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Host_Uses_TenantContext_PerScope()
    {
        using var host = DbScriptsHost.Build([], UseConnection(UnreachableConnection));
        using var first = host.Services.CreateScope();
        using var second = host.Services.CreateScope();

        Assert.IsType<ArggonStores.Infrastructure.Tenancy.TenantContext>(
            first.ServiceProvider.GetRequiredService<ITenantContext>());
        Assert.NotSame(
            first.ServiceProvider.GetRequiredService<ITenantContext>(),
            second.ServiceProvider.GetRequiredService<ITenantContext>());
    }

    [Fact]
    public async Task RunAsync_UnknownCommand_Returns2_WithoutBuildingHost()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DbScriptsHost.RunAsync(["no-such-command"], output, error);

        Assert.Equal(2, exitCode);
        Assert.Contains("Unknown command: no-such-command", error.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RunAsync_MissingOrEmptyConnectionString_Returns1_WithClearMessage(string? connectionString)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        var exitCode = await DbScriptsHost.RunAsync(
            ["check-missing-store-prices"],
            output,
            error,
            UseConnection(connectionString));

        Assert.Equal(1, exitCode);
        Assert.Equal(DbScriptsHost.MissingConnectionStringMessage + Environment.NewLine, error.ToString());
        Assert.Empty(output.ToString());
    }

    [Fact]
    public void Host_ForcesValidateOnBuild_EvenInProduction()
    {
        var plain = Host.CreateApplicationBuilder(["--environment=Production"]);
        plain.Services.AddSingleton<NeedsUnregisteredDependency>();
        using (var plainHost = plain.Build())
            Assert.Equal(Environments.Production, plainHost.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);

        var ex = Assert.Throws<AggregateException>(() => DbScriptsHost.Build(
            ["--environment=Production"],
            UseConnection(UnreachableConnection),
            services => services.AddSingleton<NeedsUnregisteredDependency>()));
        Assert.Contains(ex.InnerExceptions, e =>
            e.Message.Contains(nameof(NeedsUnregisteredDependency), StringComparison.Ordinal)
            && e.Message.Contains(nameof(IUnregisteredDependency), StringComparison.Ordinal));
    }

    [Fact]
    public void Host_ForcesValidateScopes_EvenInProduction()
    {
        using var host = DbScriptsHost.Build(["--environment=Production"], UseConnection(UnreachableConnection));
        Assert.Equal(Environments.Production, host.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        using var scope = host.Services.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<PosDbContext>());

        var ex = Assert.Throws<InvalidOperationException>(
            () => host.Services.GetRequiredService<PosDbContext>());
        Assert.Contains("from root provider", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    internal interface IUnregisteredDependency;

    internal sealed class NeedsUnregisteredDependency(IUnregisteredDependency dependency)
    {
        public IUnregisteredDependency Dependency { get; } = dependency;
    }

    internal static Action<IConfigurationBuilder> UseConnection(string? connectionString) =>
        configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString
        });
}
