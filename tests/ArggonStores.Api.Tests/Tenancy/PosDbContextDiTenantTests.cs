using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Tests.Tenancy;

/// <summary>
/// Architect Major / Security P3 (#1019): API host DI must resolve
/// <see cref="PosDbContext"/> via the two-arg constructor so
/// <see cref="PosDbContext.TenantContext"/> is non-null (S2 fail-closed precondition).
/// Public ctor rejects a null tenant.
/// </summary>
public class PosDbContextDiTenantTests : IClassFixture<PostgreSqlDatabaseFixture<PosDbContextDiTenantTests>>
{
    private readonly PostgreSqlDatabaseFixture<PosDbContextDiTenantTests> _fixture;

    public PosDbContextDiTenantTests(PostgreSqlDatabaseFixture<PosDbContextDiTenantTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void PosDbContext_ResolvedFromApiHost_HasNonNullTenantContext()
    {
        using var factory = new IntegrationTestFactory(_fixture.ConnectionString);
        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<PosDbContext>();

        Assert.NotNull(db.TenantContext);
    }

    [Fact]
    public void PublicCtor_NullTenant_ThrowsArgumentNullException()
    {
        var options = new DbContextOptionsBuilder<PosDbContext>().Options;

        var ex = Assert.Throws<ArgumentNullException>(() => new PosDbContext(options, null!));

        Assert.Equal("tenant", ex.ParamName);
    }
}
