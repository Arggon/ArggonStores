using Microsoft.EntityFrameworkCore;
using ArggonStores.Infrastructure.Data;

namespace ArggonStores.Tests.Common;

/// <summary>
/// Reviewer L5: raw INSERT for Stores when seeding against a pre-LegalHold schema
/// (migration tests that stop before #1003a). Prefer EF Store entity
/// once the database is at head.
/// </summary>
public static class LegacyStoreSql
{
    public static Task InsertAsync(
        PosDbContext context,
        Guid id,
        string name,
        string address,
        string subdomain,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        return context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Stores" ("Id", "Name", "Address", "Subdomain", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {name}, {address}, {subdomain}, TRUE, {now}, {now})
            """);
    }
}
