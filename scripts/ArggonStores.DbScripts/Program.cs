using System.Text;
using ArggonStores.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArggonStores.DbScripts;

internal static class Program
{
    private static readonly Dictionary<string, Func<PosDbContext, Task<int>>> Commands = new()
    {
        ["check-missing-store-prices"] = CheckMissingStorePrices.RunAsync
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

        using var host = CreateHost(args);
        await host.StartAsync();
        using var scope = host.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        try
        {
            var exitCode = await run(dbContext);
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
