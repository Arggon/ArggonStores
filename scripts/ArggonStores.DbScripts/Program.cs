using System.Text;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Data.Maintenance;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.DbScripts;

internal static class Program
{
    public static Task<int> Main(string[] args) => DbScriptsHost.RunAsync(args, Console.Out, Console.Error);
}

internal static class CheckMissingStorePrices
{
    public static async Task<int> RunAsync(PosDbContext dbContext, TextWriter output)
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
            output.WriteLine("OK: all active StoreProduct links have a StoreProductPrice row.");
            return 0;
        }

        var details = new StringBuilder();
        foreach (var item in missing)
            details.AppendLine($"  {item.Subdomain}/{item.Name} ({item.Barcode})");

        output.WriteLine($"WARNING: {missing.Count} active StoreProduct link(s) without a StoreProductPrice row. Sales for these products will be rejected (400) until a price is configured:");
        output.Write(details);
        return 0;
    }
}








internal static class BackfillPaymentIds
{
    public static async Task<int> RunAsync(PosDbContext dbContext, string[] args, TextWriter output, TextWriter error)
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
            var result = await PaymentIdBackfill.RunAsync(connection, options, output);
            if (options.DryRun)
            {
                output.WriteLine($"DRY RUN: {result.Candidates} row(s) would be backfilled; {result.Duplicates.Count} duplicate group(s). Nothing was written.");
                return result.Duplicates.Count > 0 ? 3 : 0;
            }

            output.WriteLine($"OK: backfilled {result.Updated} row(s) in {result.Batches} batch(es); unique index created: {result.IndexCreated}.");
            return 0;
        }
        catch (PaymentIdDuplicatesFoundException ex)
        {
            error.WriteLine($"FAILED: {ex.Message}");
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
