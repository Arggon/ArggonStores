using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.DbScripts;

/// <summary>
/// One DbScripts command. <paramref name="PlatformReason"/> is the audited
/// <see cref="ITenantContext.RunAsPlatform"/> reason for commands that read
/// <see cref="ITenantScoped"/> sets across every store through EF; <c>null</c> keeps the
/// tenant unset, so any EF query on a tenant-scoped set throws (ADR-0008 fail closed).
/// A future command that works per store must create one DI scope per store and call
/// <see cref="ITenantContext.RunAs"/> with that store id; never reuse one
/// <see cref="PosDbContext"/> or <see cref="ITenantContext"/> across stores.
/// </summary>
internal sealed record DbScriptCommand(
    Func<PosDbContext, string[], TextWriter, TextWriter, Task<int>> Run,
    string? PlatformReason);

/// <summary>
/// Host for the DbScripts jobs. Kept apart from <see cref="Program.Main"/> so tests build
/// the same host and resolve <see cref="PosDbContext"/> for every command.
/// </summary>
internal static class DbScriptsHost
{
    /// <summary>Audited platform reason for the read-only cross-store price report.</summary>
    internal const string CheckMissingStorePricesPlatformReason = "dbscripts-check-missing-store-prices";

    /// <summary>Written to the error writer when the connection string is missing or empty.</summary>
    internal const string MissingConnectionStringMessage =
        "ConnectionStrings:DefaultConnection is not configured.";

    internal static readonly IReadOnlyDictionary<string, DbScriptCommand> Commands =
        new Dictionary<string, DbScriptCommand>(StringComparer.Ordinal)
        {
            // Read-only report over StoreProducts/StoreProductPrices (ITenantScoped) for all
            // stores, so it needs the platform scope; it never calls SaveChanges.
            ["check-missing-store-prices"] = new(
                (db, _, output, _) => CheckMissingStorePrices.RunAsync(db, output),
                CheckMissingStorePricesPlatformReason),
            // #759: raw Npgsql on the context's connection, global by design (one global unique
            // index over all PaymentTransactions). EF query filters never apply to it, so no
            // platform elevation: the tenant stays unset and fails closed if EF is ever used.
            ["backfill-payment-ids"] = new(BackfillPaymentIds.RunAsync, PlatformReason: null)
        };

    /// <summary>
    /// Runs <paramref name="args"/>[0] as a command. Command flags (--dry-run, --batch-size N, ...)
    /// are parsed by the command itself; only key=value pairs go to the host configuration.
    /// <paramref name="configure"/> is applied last (tests only).
    /// </summary>
    internal static Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        Action<IConfigurationBuilder>? configure = null)
    {
        var name = args.FirstOrDefault();
        if (name is null)
        {
            output.WriteLine("Usage: dotnet run -- <command>");
            output.WriteLine("Commands:");
            foreach (var key in Commands.Keys.OrderBy(n => n, StringComparer.Ordinal))
                output.WriteLine($"  {key}");
            return Task.FromResult(0);
        }

        if (!Commands.TryGetValue(name, out var command))
        {
            error.WriteLine($"Unknown command: {name}");
            return Task.FromResult(2);
        }

        return RunCommandAsync(name, command, args.Skip(1).ToArray(), output, error, configure);
    }

    /// <summary>
    /// Builds the host, enters <paramref name="command"/>'s tenant scope, and runs it.
    /// Tests use this to run a registered command with a different tenant scope.
    /// Today's commands use one DI scope for the process run. A future command that works
    /// per store must create one DI scope per store and call
    /// <see cref="ITenantContext.RunAs"/>; never reuse one context across stores.
    /// </summary>
    internal static async Task<int> RunCommandAsync(
        string name,
        DbScriptCommand command,
        string[] commandArgs,
        TextWriter output,
        TextWriter error,
        Action<IConfigurationBuilder>? configure = null)
    {
        IHost? host = null;
        try
        {
            host = Build(commandArgs.Where(a => a.Contains('=')).ToArray(), configure);
            await host.StartAsync();
            using var scope = host.Services.CreateScope();
            using var tenantScope = EnterTenantScope(scope.ServiceProvider, command);
            var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();
            return await command.Run(dbContext, commandArgs, output, error);
        }
        catch (InvalidOperationException ex) when (ex.Message == MissingConnectionStringMessage)
        {
            error.WriteLine(ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            error.WriteLine($"Command '{name}' failed: {ex.Message}");
            return 1;
        }
        finally
        {
            if (host is not null)
            {
                await host.StopAsync();
                host.Dispose();
            }
        }
    }

    internal static IHost Build(
        string[] args,
        Action<IConfigurationBuilder>? configure = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables();
        configure?.Invoke(builder.Configuration);

        // Fail at startup in every environment, not only Development (Host.CreateApplicationBuilder
        // only turns these on there). A missing ITenantContext must not reach a command.
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        }));

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(MissingConnectionStringMessage);

        builder.Services.AddNpgsql<PosDbContext>(connectionString);
        builder.EnrichAzureNpgsqlDbContext<PosDbContext>();
        // ADR-0008 / #1006: PosDbContext requires ITenantContext. Same AddTenantContext()
        // registration as the API host; it starts unset (no store, not platform).
        builder.Services.AddTenantContext();
        // Tests only: extra registrations, applied last so ValidateOnBuild covers them.
        configureServices?.Invoke(builder.Services);
        return builder.Build();
    }

    /// <summary>
    /// Enters the command's tenant scope on the scope's <see cref="ITenantContext"/>:
    /// <see cref="ITenantContext.RunAsPlatform"/> when the command declares a reason, otherwise
    /// nothing (unset tenant).
    /// </summary>
    internal static IDisposable? EnterTenantScope(IServiceProvider services, DbScriptCommand command)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        return command.PlatformReason is { } reason ? tenant.RunAsPlatform(reason) : null;
    }
}
