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
        => new(new StoreSettingsRepository(context), new UnitOfWork(context), new NpgsqlDbExceptionInspector(), NullLogger<StoreSettingsService>.Instance);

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
}
