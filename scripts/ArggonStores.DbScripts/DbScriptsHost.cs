using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.DbScripts;

internal sealed record DbScriptCommand(
    Func<PosDbContext, string[], TextWriter, TextWriter, Task<int>> Run,
    string? PlatformReason);

internal static class DbScriptsHost
{
    internal const string CheckMissingStorePricesPlatformReason = "dbscripts-check-missing-store-prices";

    internal const string MissingConnectionStringMessage =
        "ConnectionStrings:DefaultConnection is not configured.";

    internal static readonly IReadOnlyDictionary<string, DbScriptCommand> Commands =
        new Dictionary<string, DbScriptCommand>(StringComparer.Ordinal)
        {
            ["check-missing-store-prices"] = new(
                (db, _, output, _) => CheckMissingStorePrices.RunAsync(db, output),
                CheckMissingStorePricesPlatformReason),
            ["backfill-payment-ids"] = new(BackfillPaymentIds.RunAsync, PlatformReason: null),
            ["list"] = new(SchemaMigrations.ListAsync, PlatformReason: null),
            ["migrate"] = new(SchemaMigrations.MigrateAsync, PlatformReason: null),
            ["verify"] = new(SchemaMigrations.VerifyAsync, PlatformReason: null)
        };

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
            output.WriteLine("  backfill-payment-ids");
            output.WriteLine("  check-missing-store-prices");
            output.WriteLine("  list    prints the applied and pending migrations");
            output.WriteLine("  migrate applies the pending migrations after checking what the database is expected to be missing");
            output.WriteLine("  verify  fails when a migration is pending or the last applied one is not the expected");
            output.WriteLine(SchemaMigrations.Usage);
            return Task.FromResult(0);
        }

        if (!Commands.TryGetValue(name, out var command))
        {
            error.WriteLine($"Unknown command: {name}");
            return Task.FromResult(2);
        }

        return RunCommandAsync(name, command, args.Skip(1).ToArray(), output, error, configure);
    }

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

        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        }));

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(MissingConnectionStringMessage);

        builder.Services.AddNpgsql<PosDbContext>(
            NpgsqlConnectionStrings.DisableGssEncryptionUnlessAsked(connectionString));
        builder.EnrichNpgsqlDbContext<PosDbContext>();
        builder.Services.AddTenantContext();
        configureServices?.Invoke(builder.Services);
        return builder.Build();
    }

    internal static IDisposable? EnterTenantScope(IServiceProvider services, DbScriptCommand command)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        return command.PlatformReason is { } reason ? tenant.RunAsPlatform(reason) : null;
    }
}
