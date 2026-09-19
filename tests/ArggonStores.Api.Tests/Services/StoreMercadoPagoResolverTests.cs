using System.Linq.Expressions;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Configuration;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.MercadoPago;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for <see cref="StoreMercadoPagoResolver"/> (spec
/// store-mercadopago-credentials — "Runtime resolves the store's credentials per
/// request"). Given a <c>storeId</c> it reads the store's <c>StoreSettings</c>,
/// decrypts the secret columns in memory and returns per-store credentials; a store
/// without configured credentials resolves to <see langword="null"/> so callers treat
/// it exactly as MercadoPago disabled.
/// </summary>
public class StoreMercadoPagoResolverTests
{
    private static readonly Guid StoreA = Guid.Parse("aaaa0001-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid StoreB = Guid.Parse("bbbb0002-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static (StoreMercadoPagoResolver Resolver, PosDbContext Context, Mock<IStoreCredentialProtector> Protector) CreateResolver(
        IEnumerable<StoreSettings> settings,
        PosSettings? posSettings = null)
    {
        var protector = new Mock<IStoreCredentialProtector>();
        protector
            .Setup(p => p.DecryptAsync("ENC_TOKEN_A", It.IsAny<CancellationToken>()))
            .ReturnsAsync("STORE_A_ACCESS_TOKEN");
        protector
            .Setup(p => p.DecryptAsync("ENC_SECRET_A", It.IsAny<CancellationToken>()))
            .ReturnsAsync("STORE_A_WEBHOOK_SECRET");
        protector
            .Setup(p => p.DecryptAsync("ENC_TOKEN_B", It.IsAny<CancellationToken>()))
            .ReturnsAsync("STORE_B_ACCESS_TOKEN");

        var options = new DbContextOptionsBuilder<PosDbContext>().Options;
        var dbContext = new Mock<PosDbContext>(options);
        dbContext
            .Setup(c => c.Set<StoreSettings>())
            .Returns(DbSetMock.Create(settings).Object);

        var resolver = new StoreMercadoPagoResolver(
            dbContext.Object,
            protector.Object,
            Options.Create(posSettings ?? new PosSettings()));

        return (resolver, dbContext.Object, protector);
    }

    private static StoreSettings NewSettings(Guid storeId, bool? enabled, string? encryptedToken, string? publicKey, string? encryptedSecret)
    {
        var settings = new StoreSettings(Guid.NewGuid(), storeId);
        settings.UpdateMercadoPagoCredentials(
            enabled,
            encryptedToken,
            publicKey,
            encryptedSecret,
            mode: null,
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);
        return settings;
    }

    [Fact]
    public async Task Resolve_ConfiguredStore_ReturnsDecryptedCredentials()
    {
        var storeA = NewSettings(StoreA, enabled: true, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", "ENC_SECRET_A");
        var (resolver, _, protector) = CreateResolver(new[] { storeA });

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.NotNull(credentials);
        Assert.Equal("STORE_A_ACCESS_TOKEN", credentials.AccessToken);
        Assert.Equal("APP_USR-PUBLIC_KEY_A", credentials.PublicKey);
        Assert.Equal("STORE_A_WEBHOOK_SECRET", credentials.WebhookSecret);
        Assert.Equal("sandbox", credentials.Mode); // default when the store's mode is null
        protector.Verify(p => p.DecryptAsync("ENC_TOKEN_A", It.IsAny<CancellationToken>()), Times.Once);
        protector.Verify(p => p.DecryptAsync("ENC_SECRET_A", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Resolve_ModePreservedFromStore()
    {
        var storeA = NewSettings(StoreA, enabled: true, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", null);
        storeA.UpdateMercadoPagoCredentials(
            enabled: true,
            "ENC_TOKEN_A",
            "APP_USR-PUBLIC_KEY_A",
            null,
            mode: "prod",
            collectorId: null,
            userId: null,
            refreshTokenEncrypted: null);

        var (resolver, _, _) = CreateResolver(new[] { storeA });

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.NotNull(credentials);
        Assert.Equal("prod", credentials.Mode);
    }

    [Fact]
    public async Task Resolve_StoreWithoutSettings_ReturnsNullDisabled()
    {
        var (resolver, _, protector) = CreateResolver(Array.Empty<StoreSettings>());

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.Null(credentials);
        protector.Verify(p => p.DecryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_StoreSettingsWithEnabledFalse_ReturnsNullDisabled()
    {
        var storeA = NewSettings(StoreA, enabled: false, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", null);
        var (resolver, _, protector) = CreateResolver(new[] { storeA });

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.Null(credentials);
        protector.Verify(p => p.DecryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_StoreSettingsWithEnabledNull_ReturnsNullDisabled()
    {
        var storeA = NewSettings(StoreA, enabled: null, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", null);
        var (resolver, _, _) = CreateResolver(new[] { storeA });

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.Null(credentials);
    }

    [Fact]
    public async Task Resolve_StoreSettingsWithoutToken_ReturnsNullDisabled()
    {
        var storeA = NewSettings(StoreA, enabled: true, null, "APP_USR-PUBLIC_KEY_A", null);
        var (resolver, _, _) = CreateResolver(new[] { storeA });

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.Null(credentials);
    }

    [Fact]
    public async Task Resolve_StoresAreResolvedIndependently_PerStoreCredentials()
    {
        var storeA = NewSettings(StoreA, enabled: true, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", "ENC_SECRET_A");
        var storeB = NewSettings(StoreB, enabled: true, "ENC_TOKEN_B", "APP_USR-PUBLIC_KEY_B", null);
        var (resolver, _, _) = CreateResolver(new[] { storeA, storeB });

        var credentialsA = await resolver.ResolveAsync(StoreA);
        var credentialsB = await resolver.ResolveAsync(StoreB);

        Assert.NotNull(credentialsA);
        Assert.NotNull(credentialsB);
        Assert.Equal("STORE_A_ACCESS_TOKEN", credentialsA.AccessToken);
        Assert.Equal("STORE_B_ACCESS_TOKEN", credentialsB.AccessToken);
        Assert.NotEqual(credentialsA.AccessToken, credentialsB.AccessToken);
        Assert.NotEqual(credentialsA.PublicKey, credentialsB.PublicKey);
    }

    [Fact]
    public async Task Resolve_StoreWithoutCredentials_FallsBackToGlobalCredentials_WhenFallbackEnabled()
    {
        var posSettings = new PosSettings
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings
            {
                FallbackEnabled = true,
                Enabled = true,
                AccessToken = "GLOBAL_FALLBACK_TOKEN",
                PublicKey = "GLOBAL_FALLBACK_PUBLIC_KEY",
                WebhookSecret = "GLOBAL_FALLBACK_SECRET",
                Mode = "prod"
            }
#pragma warning restore CS0618 // Type or member is obsolete
        };

        var (resolver, _, protector) = CreateResolver(Array.Empty<StoreSettings>(), posSettings);

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.NotNull(credentials);
        Assert.Equal("GLOBAL_FALLBACK_TOKEN", credentials.AccessToken);
        Assert.Equal("GLOBAL_FALLBACK_PUBLIC_KEY", credentials.PublicKey);
        Assert.Equal("GLOBAL_FALLBACK_SECRET", credentials.WebhookSecret);
        Assert.Equal("prod", credentials.Mode);
        protector.Verify(p => p.DecryptAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_StoreWithoutWebhookSecret_FallsBackToGlobalWebhookSecret()
    {
        var storeA = NewSettings(StoreA, enabled: true, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", null);
        var posSettings = new PosSettings
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings
            {
                WebhookSecret = "GLOBAL_APP_SECRET"
            }
#pragma warning restore CS0618 // Type or member is obsolete
        };
        var (resolver, _, _) = CreateResolver(new[] { storeA }, posSettings);

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.NotNull(credentials);
        Assert.Equal("STORE_A_ACCESS_TOKEN", credentials.AccessToken);
        Assert.Equal("GLOBAL_APP_SECRET", credentials.WebhookSecret);
    }

    [Fact]
    public async Task Resolve_StoreWebhookSecret_TakesPrecedenceOverGlobalWebhookSecret()
    {
        var storeA = NewSettings(StoreA, enabled: true, "ENC_TOKEN_A", "APP_USR-PUBLIC_KEY_A", "ENC_SECRET_A");
        var posSettings = new PosSettings
        {
#pragma warning disable CS0618 // Type or member is obsolete (rollback fallback, design D6)
            MercadoPago = new PosSettings.MercadoPagoSettings
            {
                WebhookSecret = "GLOBAL_APP_SECRET"
            }
#pragma warning restore CS0618 // Type or member is obsolete
        };
        var (resolver, _, _) = CreateResolver(new[] { storeA }, posSettings);

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.NotNull(credentials);
        Assert.Equal("STORE_A_WEBHOOK_SECRET", credentials.WebhookSecret);
    }

    [Fact]
    public async Task Resolve_StoreWithoutCredentials_NoGlobalFallback_ReturnsNullDisabled()
    {
        var (resolver, _, _) = CreateResolver(Array.Empty<StoreSettings>());

        var credentials = await resolver.ResolveAsync(StoreA);

        Assert.Null(credentials);
    }

    // ── In-memory DbSet mock (EF Core async query provider over a List<T>) ────

    private static class DbSetMock
    {
        public static Mock<DbSet<T>> Create<T>(IEnumerable<T> data) where T : class
        {
            var queryable = data.AsQueryable();
            var dbSet = new Mock<DbSet<T>>();
            dbSet.As<IQueryable<T>>().Setup(m => m.Provider).Returns(new TestAsyncQueryProvider<T>(queryable.Provider));
            dbSet.As<IQueryable<T>>().Setup(m => m.Expression).Returns(queryable.Expression);
            dbSet.As<IQueryable<T>>().Setup(m => m.ElementType).Returns(queryable.ElementType);
            dbSet.As<IQueryable<T>>().Setup(m => m.GetEnumerator()).Returns(() => queryable.GetEnumerator());
            return dbSet;
        }
    }

    private sealed class TestAsyncQueryProvider<TEntity> : IAsyncQueryProvider
    {
        private readonly IQueryProvider _inner;

        public TestAsyncQueryProvider(IQueryProvider inner) => _inner = inner;

        public IQueryable CreateQuery(Expression expression) => new TestAsyncEnumerable<TEntity>(expression);

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new TestAsyncEnumerable<TElement>(expression);

        public object? Execute(Expression expression) => _inner.Execute(expression);

        public TResult Execute<TResult>(Expression expression) => _inner.Execute<TResult>(expression);

        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken cancellationToken = default)
        {
            if (typeof(TResult).IsGenericType && typeof(TResult).GetGenericTypeDefinition() == typeof(Task<>))
            {
                var resultType = typeof(TResult).GetGenericArguments()[0];
                var innerResult = _inner.Execute(expression);

                var fromResult = typeof(Task).GetMethod(nameof(Task.FromResult), System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!
                    .MakeGenericMethod(resultType);

                return (TResult)fromResult.Invoke(null, new[] { innerResult })!;
            }

            return _inner.Execute<TResult>(expression);
        }
    }

    private sealed class TestAsyncEnumerable<T> : EnumerableQuery<T>, IAsyncEnumerable<T>, IQueryable<T>
    {
        public TestAsyncEnumerable(IEnumerable<T> enumerable)
            : base(enumerable)
        {
        }

        public TestAsyncEnumerable(Expression expression)
            : base(expression)
        {
        }

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => new TestAsyncEnumerator<T>(this.AsEnumerable().GetEnumerator());

        IQueryProvider IQueryable.Provider => new TestAsyncQueryProvider<T>(this);
    }

    private sealed class TestAsyncEnumerator<T> : IAsyncEnumerator<T>
    {
        private readonly IEnumerator<T> _inner;

        public TestAsyncEnumerator(IEnumerator<T> inner) => _inner = inner;

        public T Current => _inner.Current;

        public ValueTask<bool> MoveNextAsync() => new(_inner.MoveNext());

        public ValueTask DisposeAsync()
        {
            _inner.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
