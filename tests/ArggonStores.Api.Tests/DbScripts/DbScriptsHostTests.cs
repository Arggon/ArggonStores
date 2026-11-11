using ArggonStores.DbScripts;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.Tests.DbScripts;

/// <summary>
/// DbScripts host DI (no database). Regression for the dev ba2bb761 startup crash:
/// "Unable to resolve service for type ITenantContext while attempting to activate
/// PosDbContext". Builds the real <see cref="DbScriptsHost.Build"/> host and resolves
/// <see cref="PosDbContext"/> the way <see cref="DbScriptsHost.RunAsync"/> does, for every
/// registered command. Resolving the context opens no connection.
/// </summary>
public class DbScriptsHostTests
{
    // Never reached: DI resolution does not connect.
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

        // The platform scope does not outlive the command.
        Assert.False(tenant.IsPlatform);
        Assert.False(tenant.HasStore);
    }

    [Fact]
    public void Commands_TenantScopes_ArePinned()
    {
        // Security: only the read-only cross-store report elevates; the backfill is raw SQL
        // and stays unset so any EF query on a tenant-scoped set fails closed.
        Assert.Equal(
            ["backfill-payment-ids", "check-missing-store-prices"],
            DbScriptsHost.Commands.Keys.Order(StringComparer.Ordinal));
        Assert.Null(DbScriptsHost.Commands["backfill-payment-ids"].PlatformReason);
        Assert.Equal(
            DbScriptsHost.CheckMissingStorePricesPlatformReason,
            DbScriptsHost.Commands["check-missing-store-prices"].PlatformReason);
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
        // Control: the default Production host does NOT validate on build, so the same
        // unresolvable singleton builds fine there. That keeps the assertion below meaningful.
        var plain = Host.CreateApplicationBuilder(["--environment=Production"]);
        plain.Services.AddSingleton<NeedsUnregisteredDependency>();
        using (var plainHost = plain.Build())
            Assert.Equal(Environments.Production, plainHost.Services.GetRequiredService<IHostEnvironment>().EnvironmentName);

        // The real DbScripts builder path rejects it at Build: ValidateOnBuild is on in Production.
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
