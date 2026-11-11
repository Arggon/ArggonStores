using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Billing.Invoicing;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #974 / 2b: the DB-backed <see cref="IPlatformFiscalIssuerResolver"/> resolves the active
/// platform issuer per ARCA environment and fails closed on missing/corrupt config.
/// </summary>
public class PlatformFiscalIssuerResolverPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformFiscalIssuerResolverPostgreSqlTests>>,
        IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<PlatformFiscalIssuerResolverPostgreSqlTests> _fixture;

    public PlatformFiscalIssuerResolverPostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformFiscalIssuerResolverPostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var db = _fixture.CreateContext();
        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "homologacion-issuer",
            cuit: "20111111112",
            legalName: "Homologacion Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: Now,
            isActive: true));
        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "production-issuer",
            cuit: "20222222223",
            legalName: "Production Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 3,
            automatedRecePointOfSale: 4,
            environment: "Production",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: Now,
            isActive: false));
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GetActiveAsync_ReturnsActiveIssuerForEnvironment_AndNullOtherwise()
    {
        await using var db = _fixture.CreateContext();
        var resolver = new PlatformFiscalIssuerResolver(
            db, NullLogger<PlatformFiscalIssuerResolver>.Instance);

        var homologacion = await resolver.GetActiveAsync(PlatformFiscalEnvironment.Homologacion);
        Assert.NotNull(homologacion);
        Assert.Equal("homologacion-issuer", homologacion!.Code);
        Assert.Equal(PlatformIssuingMode.ManualComprobantesEnLinea, homologacion.IssuingMode);
        Assert.Equal(1, homologacion.ManualPointOfSale);
        Assert.Equal(2, homologacion.AutomatedRecePointOfSale);

        // The Production row exists but is not active → fail-closed null (no fallback).
        Assert.Null(await resolver.GetActiveAsync(PlatformFiscalEnvironment.Production));
    }

    [Fact]
    public async Task GetActiveAsync_CorruptIssuingMode_FailsClosed()
    {
        await using (var db = _fixture.CreateContext())
        {
            var homologacion = await db.PlatformFiscalIssuers
                .SingleAsync(i => i.Code == "homologacion-issuer");
            // Simulate a bad/manual DB edit: the enum name is not part of PlatformIssuingMode.
            typeof(PlatformFiscalIssuer)
                .GetProperty(nameof(PlatformFiscalIssuer.IssuingMode))!
                .SetValue(homologacion, "BogusMode");
            await db.SaveChangesAsync();
        }

        await using var readDb = _fixture.CreateContext();
        var resolver = new PlatformFiscalIssuerResolver(
            readDb, NullLogger<PlatformFiscalIssuerResolver>.Instance);
        Assert.Null(await resolver.GetActiveAsync(PlatformFiscalEnvironment.Homologacion));
    }
}
