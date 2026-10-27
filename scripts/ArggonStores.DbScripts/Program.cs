using System.Text;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArggonStores.DbScripts;

internal static class Program
{
    private static readonly Dictionary<string, Func<PosDbContext, string[], Task<int>>> Commands = new()
    {
        ["check-missing-store-prices"] = (db, _) => CheckMissingStorePrices.RunAsync(db),
        ["backfill-payment-ids"] = BackfillPaymentIds.RunAsync
    };

    public static async Task<int> Main(string[] args)
    {
        var command = args.FirstOrDefault();
        if (command is null)
        {
            Console.WriteLine("Usage: dotnet run -- <command>");
            Console.WriteLine("Commands:");
            foreach (var name in Commands.Keys.OrderBy(n => n))
                Console.WriteLine($"  {name}");
            return 0;
        }

        if (!Commands.TryGetValue(command, out var run))
        {
            Console.Error.WriteLine($"Unknown command: {command}");
            return 2;
        }

        // Command flags (--dry-run, --batch-size N, ...) are parsed by the command itself;
        // only key=value pairs go to the host configuration.
        var commandArgs = args.Skip(1).ToArray();
        using var host = CreateHost(commandArgs.Where(a => a.Contains('=')).ToArray());
        await host.StartAsync();
        using var scope = host.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        try
        {
            var exitCode = await run(dbContext, commandArgs);
            await host.StopAsync();
            return exitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Command '{command}' failed: {ex.Message}");
            await host.StopAsync();
            return 1;
        }
    }

    private static IHost CreateHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables();

        var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

        builder.Services.AddNpgsql<PosDbContext>(connectionString);
        builder.EnrichAzureNpgsqlDbContext<PosDbContext>();
        return builder.Build();
    }
}

internal static class CheckMissingStorePrices
{
    public static async Task<int> RunAsync(PosDbContext dbContext)
    {
        var missing = await dbContext.StoreProducts
            .AsNoTracking()
            .Where(sp => sp.IsActive
                && !dbContext.StoreProductPrices.Any(spp => spp.StoreId == sp.StoreId && spp.ProductId == sp.ProductId))
            .Join(dbContext.Stores, sp => sp.StoreId, s => s.Id, (sp, s) => new { s.Subdomain, sp.ProductId })
            .Join(dbContext.Products, x => x.ProductId, p => p.Id, (x, p) => new { x.Subdomain, p.Name, p.Barcode })
            .OrderBy(x => x.Subdomain)
            .ToListAsync();

        if (missing.Count == 0)
        {
            Console.WriteLine("OK: all active StoreProduct links have a StoreProductPrice row.");
            return 0;
        }

        var details = new StringBuilder();
        foreach (var item in missing)
            details.AppendLine($"  {item.Subdomain}/{item.Name} ({item.Barcode})");

        Console.WriteLine($"WARNING: {missing.Count} active StoreProduct link(s) without a StoreProductPrice row. Sales for these products will be rejected (400) until a price is configured:");
        Console.Write(details);
        return 0;
    }
}

/// <summary>
/// #759: <c>dotnet run -- backfill-payment-ids [--dry-run] [--batch-size 5000]
/// [--lock-timeout 5s] [--skip-index]</c>. See <see cref="PaymentIdBackfill"/> and
/// docs/runbooks/backfill-payment-ids.md. Production runs need Gonzalo's OK (through Agent
/// Lead), a fresh restore point/pg_dump and the dry-run numbers first.
/// Exit codes: 0 OK, 3 duplicates found (nothing written), 1 other failure.
/// </summary>
internal static class BackfillPaymentIds
{
    public static async Task<int> RunAsync(PosDbContext dbContext, string[] args)
    {
        var options = new PaymentIdBackfillOptions
        {
            DryRun = args.Contains("--dry-run"),
            CreateUniqueIndex = !args.Contains("--skip-index"),
            BatchSize = ReadInt(args, "--batch-size") ?? 5000,
            LockTimeout = ReadString(args, "--lock-timeout") ?? "5s"
        };

        var connection = (NpgsqlConnection)dbContext.Database.GetDbConnection();
        try
        {
            var result = await PaymentIdBackfill.RunAsync(connection, options, Console.Out);
            if (options.DryRun)
            {
                Console.WriteLine($"DRY RUN: {result.Candidates} row(s) would be backfilled; {result.Duplicates.Count} duplicate group(s). Nothing was written.");
                return result.Duplicates.Count > 0 ? 3 : 0;
            }

            Console.WriteLine($"OK: backfilled {result.Updated} row(s) in {result.Batches} batch(es); unique index created: {result.IndexCreated}.");
            return 0;
        }
        catch (PaymentIdDuplicatesFoundException ex)
        {
            Console.Error.WriteLine($"FAILED: {ex.Message}");
            return 3;
        }
    }

    private static string? ReadString(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static int? ReadInt(string[] args, string name) =>
        int.TryParse(ReadString(args, name), out var value) ? value : null;
}
