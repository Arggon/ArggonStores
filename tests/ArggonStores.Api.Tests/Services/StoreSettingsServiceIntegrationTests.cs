using ArggonStores.Application.Stores;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Shared.Store;
using ArggonStores.Tests.Common;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Services;

public class StoreSettingsServiceIntegrationTests : IClassFixture<PostgreSqlDatabaseFixture<StoreSettingsServiceIntegrationTests>>
{
    private readonly PostgreSqlDatabaseFixture<StoreSettingsServiceIntegrationTests> _fixture;

    public StoreSettingsServiceIntegrationTests(PostgreSqlDatabaseFixture<StoreSettingsServiceIntegrationTests> fixture)
    {
        _fixture = fixture;
    }

    private static StoreSettingsService CreateService(PosDbContext context)
        => new(new StoreSettingsRepository(context), new UnitOfWork(context), new NpgsqlDbExceptionInspector(), new TestCredentialProtector(), NullLogger<StoreSettingsService>.Instance);

    private sealed class TestCredentialProtector : IStoreCredentialProtector
    {
        public Task<string> EncryptAsync(string plaintext, CancellationToken cancellationToken = default)
            => Task.FromResult(plaintext);

        public Task<string> DecryptAsync(string encryptedValue, CancellationToken cancellationToken = default)
            => Task.FromResult(encryptedValue);
    }

    [Fact]
    public async Task GetOrEnsure_WhenNoSettings_CreatesDefaults()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var storeId = Guid.NewGuid();
        context.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "testsub", DateTime.UtcNow));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.True(result.Value.RequireIndependentApprover);

        await using var verifyContext = _fixture.CreateContext();
        Assert.Equal(1, await verifyContext.StoreSettings.CountAsync(ss => ss.StoreId == storeId));
        var settings = await verifyContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);
        Assert.True(settings.RequireIndependentApprover);
        Assert.Null(settings.Timezone);
    }

    [Fact]
    public async Task GetOrEnsure_WhenSettingsExist_ReturnsExisting()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var storeId = Guid.NewGuid();
        context.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "testsub", DateTime.UtcNow));
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateRequireIndependentApprover(false);
        context.StoreSettings.Add(settings);
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var result = await service.GetOrEnsureAsync(storeId);

        Assert.False(result.IsError);
        Assert.False(result.Value.RequireIndependentApprover);

        await using var verifyContext = _fixture.CreateContext();
        Assert.Equal(1, await verifyContext.StoreSettings.CountAsync(ss => ss.StoreId == storeId));
    }

    [Fact]
    public async Task GetOrEnsure_ConcurrentCalls_ProduceSingleRow()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var storeId = Guid.NewGuid();
        context.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "testsub", DateTime.UtcNow));
        await context.SaveChangesAsync();

        var results = await Task.WhenAll(
            Task.Run(async () =>
            {
                await using var ctx1 = _fixture.CreateContext();
                return await CreateService(ctx1).GetOrEnsureAsync(storeId);
            }),
            Task.Run(async () =>
            {
                await using var ctx2 = _fixture.CreateContext();
                return await CreateService(ctx2).GetOrEnsureAsync(storeId);
            }));

        Assert.All(results, r => Assert.False(r.IsError));

        await using var verifyContext = _fixture.CreateContext();
        Assert.Equal(1, await verifyContext.StoreSettings.CountAsync(ss => ss.StoreId == storeId));
    }

    [Fact]
    public async Task GetOrEnsure_WhenStoreDoesNotExist_ReturnsNotFound()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var service = CreateService(context);
        var result = await service.GetOrEnsureAsync(Guid.NewGuid());

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Update_PersistsChange()
    {
        await _fixture.ResetDatabaseAsync();
        using var context = _fixture.CreateContext();

        var storeId = Guid.NewGuid();
        context.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "testsub", DateTime.UtcNow));
        await context.SaveChangesAsync();

        var service = CreateService(context);
        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = false });

        Assert.False(result.IsError);
        Assert.False(result.Value.RequireIndependentApprover);

        await using var verifyContext = _fixture.CreateContext();
        var settings = await verifyContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);
        Assert.False(settings.RequireIndependentApprover);
    }

    [Fact]
    public async Task Update_StaleRowVersion_ReturnsConflict_AndDoesNotModifyStoredValues()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = Guid.NewGuid();

        using (var seedContext = _fixture.CreateContext())
        {
            seedContext.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "testsub2", DateTime.UtcNow));
            var settings = new StoreSettings(Guid.NewGuid(), storeId);
            settings.UpdateRequireIndependentApprover(true);
            seedContext.StoreSettings.Add(settings);
            await seedContext.SaveChangesAsync();
        }

        // Load the row into a first (tracked) context — this captures the original RowVersion.
        using var staleContext = _fixture.CreateContext();
        var tracked = await staleContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);

        // A concurrent update wins and bumps the row's RowVersion out from under the first context.
        using (var winningContext = _fixture.CreateContext())
        {
            var winner = await winningContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);
            winner.UpdateRequireIndependentApprover(false);
            await winningContext.SaveChangesAsync();
        }

        var service = CreateService(staleContext);
        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest { RequireIndependentApprover = true });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Conflict, result.FirstError.Type);

        await using var verifyContext = _fixture.CreateContext();
        var stored = await verifyContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);
        Assert.False(stored.RequireIndependentApprover);
    }

    [Fact]
    public async Task Update_WithValidTimezone_PersistsStoredValue()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = Guid.NewGuid();

        using (var seedContext = _fixture.CreateContext())
        {
            seedContext.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "tzvalid", DateTime.UtcNow));
            seedContext.StoreSettings.Add(new StoreSettings(Guid.NewGuid(), storeId));
            await seedContext.SaveChangesAsync();
        }

        using var context = _fixture.CreateContext();
        var service = CreateService(context);
        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            Timezone = "America/Argentina/Buenos_Aires"
        });

        Assert.False(result.IsError);
        Assert.Equal("America/Argentina/Buenos_Aires", result.Value.Timezone);

        await using var verifyContext = _fixture.CreateContext();
        var stored = await verifyContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);
        Assert.Equal("America/Argentina/Buenos_Aires", stored.Timezone);
    }

    [Fact]
    public async Task Update_WithUnknownTimezone_ReturnsValidation_AndKeepsStoredValueUnchanged()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = Guid.NewGuid();

        using (var seedContext = _fixture.CreateContext())
        {
            seedContext.Stores.Add(new Store(storeId, "Test", "...", null, null, null, null, null, null, "tzinvalid", DateTime.UtcNow));
            var settings = new StoreSettings(Guid.NewGuid(), storeId);
            settings.UpdateTimezone("America/Argentina/Buenos_Aires");
            seedContext.StoreSettings.Add(settings);
            await seedContext.SaveChangesAsync();
        }

        using var context = _fixture.CreateContext();
        var service = CreateService(context);
        var result = await service.UpdateAsync(storeId, new UpdateStoreSettingsRequest
        {
            RequireIndependentApprover = true,
            Timezone = "Not/AZone"
        });

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);

        await using var verifyContext = _fixture.CreateContext();
        var stored = await verifyContext.StoreSettings.SingleAsync(ss => ss.StoreId == storeId);
        Assert.Equal("America/Argentina/Buenos_Aires", stored.Timezone);
    }
}
