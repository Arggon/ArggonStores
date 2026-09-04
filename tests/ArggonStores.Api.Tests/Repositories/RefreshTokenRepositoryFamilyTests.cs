using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using System.Linq.Expressions;
using Moq;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// Unit tests for the rotation-chain walk in
/// <see cref="RefreshTokenRepository.RevokeAllForCustomerExceptFamilyAsync"/>
/// (openspec add-customer-checkout-profile, change-password family-except
/// revocation). A family is the chain linked by <c>ReplacedByTokenHash</c>:
/// the kept token's descendants are found walking forward, its ancestors
/// backward. Sibling chains of the same customer must be revoked, other
/// customers untouched, and corrupt chain data (cycles) must not hang.
/// The repository is exercised over an in-memory async query provider so the
/// LINQ-to-objects walk runs without a database.
/// </summary>
public class RefreshTokenRepositoryFamilyTests
{
    private const string KeepRaw = "keep-token";
    private static string HashOf(string raw) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));

    private static readonly Guid CustomerId = Guid.Parse("c0000001-0000-0000-0000-000000000001");
    private static readonly Guid OtherCustomerId = Guid.Parse("c0000002-0000-0000-0000-000000000002");

    private static RefreshToken Token(string hash, Guid? customerId, string? replacedBy = null, DateTime? revokedAt = null) => new()
    {
        Id = Guid.NewGuid(),
        CustomerId = customerId,
        SubjectType = RefreshTokenSubjectType.Customer,
        TokenHash = hash,
        ExpiresAt = DateTime.UtcNow.AddDays(7),
        CreatedAt = DateTime.UtcNow.AddMinutes(-5),
        RevokedAt = revokedAt,
        ReplacedByTokenHash = replacedBy
    };

    private static RefreshTokenRepository CreateRepository(IList<RefreshToken> tokens, out List<RefreshToken> backing)
    {
        backing = tokens.ToList();
        var options = new DbContextOptionsBuilder<PosDbContext>().Options;
        var dbContext = new Mock<PosDbContext>(options);
        dbContext
            .Setup(c => c.Set<RefreshToken>())
            .Returns(DbSetMock.Create(backing).Object);
        return new RefreshTokenRepository(dbContext.Object);
    }

    [Fact]
    public async Task MultiGenerationChain_Survives_AndSiblingChainIsRevoked()
    {
        // Kept chain: grandparent → parent → keep → child (two generations each way).
        var grandparent = Token("gp-hash", CustomerId, replacedBy: "parent-hash");
        var parent = Token("parent-hash", CustomerId, replacedBy: HashOf(KeepRaw));
        var keep = Token(HashOf(KeepRaw), CustomerId, replacedBy: "child-hash");
        var child = Token("child-hash", CustomerId, replacedBy: "grandchild-hash");
        var grandchild = Token("grandchild-hash", CustomerId);

        // Sibling chain for the same customer: another logged-in device/session.
        var siblingRoot = Token("sib-hash", CustomerId, replacedBy: "sib2-hash");
        var siblingChild = Token("sib2-hash", CustomerId);

        var repository = CreateRepository(
            new[] { grandparent, parent, keep, child, grandchild, siblingRoot, siblingChild },
            out var backing);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, HashOf(KeepRaw));

        // The whole kept chain — ancestors and descendants — stays alive.
        Assert.All(new[] { grandparent, parent, keep, child, grandchild }, t => Assert.Null(t.RevokedAt));
        // The sibling family is fully revoked.
        Assert.All(new[] { siblingRoot, siblingChild }, t => Assert.NotNull(t.RevokedAt));
        Assert.Equal(5, backing.Count(t => t.RevokedAt is null));
    }

    [Fact]
    public async Task DisjointFamily_WithNoBackLink_IsRevoked()
    {
        // A rotated-then-abandoned chain that never re-links into the kept chain
        // (e.g. the browser lost its cookie mid-rotation) must be revoked even
        // though it shares the customer.
        var keep = Token(HashOf(KeepRaw), CustomerId, replacedBy: "keep-child-hash");
        var keepChild = Token("keep-child-hash", CustomerId);
        var orphanRoot = Token("orphan-hash", CustomerId, replacedBy: "orphan2-hash");
        var orphanChild = Token("orphan2-hash", CustomerId);

        var repository = CreateRepository(new[] { keep, keepChild, orphanRoot, orphanChild }, out _);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, HashOf(KeepRaw));

        Assert.Null(keep.RevokedAt);
        Assert.Null(keepChild.RevokedAt);
        Assert.NotNull(orphanRoot.RevokedAt);
        Assert.NotNull(orphanChild.RevokedAt);
    }

    [Fact]
    public async Task OtherCustomersTokens_AreNeverTouched()
    {
        var keep = Token(HashOf(KeepRaw), CustomerId);
        var otherActive = Token("other-hash", OtherCustomerId);

        var repository = CreateRepository(new[] { keep, otherActive }, out _);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, HashOf(KeepRaw));

        Assert.Null(keep.RevokedAt);
        Assert.Null(otherActive.RevokedAt);
    }

    [Fact]
    public async Task AlreadyRevokedTokens_StayRevoked_AndKeepChainUnaffected()
    {
        var keep = Token(HashOf(KeepRaw), CustomerId);
        var revokedSibling = Token("revoked-hash", CustomerId, revokedAt: DateTime.UtcNow.AddHours(-1));

        var repository = CreateRepository(new[] { keep, revokedSibling }, out _);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, HashOf(KeepRaw));

        Assert.Null(keep.RevokedAt);
        Assert.NotNull(revokedSibling.RevokedAt);
    }

    [Fact]
    public async Task CycleInChain_DoesNotLoopForever()
    {
        // Corrupt data: the kept token's rotation points back to itself through a
        // two-node cycle. The forward walk's visited-set and the backward fixpoint
        // loop must both terminate, keeping the cycle members alive (they are part
        // of the kept family) and not throwing.
        var keep = Token(HashOf(KeepRaw), CustomerId, replacedBy: "cycle-a-hash");
        var cycleA = Token("cycle-a-hash", CustomerId, replacedBy: "cycle-b-hash");
        var cycleB = Token("cycle-b-hash", CustomerId, replacedBy: HashOf(KeepRaw));
        var outsider = Token("outsider-hash", CustomerId);

        var repository = CreateRepository(new[] { keep, cycleA, cycleB, outsider }, out _);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, HashOf(KeepRaw));

        Assert.All(new[] { keep, cycleA, cycleB }, t => Assert.Null(t.RevokedAt));
        Assert.NotNull(outsider.RevokedAt);
    }

    [Fact]
    public async Task UnknownKeepHash_RevokesEverything_ForThatCustomer()
    {
        // Defensive: a keep hash that matches nothing revokes the customer's
        // active tokens instead of silently keeping them all.
        var keep = Token(HashOf(KeepRaw), CustomerId);
        var other = Token("other-hash", CustomerId);

        var repository = CreateRepository(new[] { keep, other }, out _);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, "hash-that-matches-nothing");

        Assert.All(new[] { keep, other }, t => Assert.NotNull(t.RevokedAt));
    }

    [Fact]
    public async Task AncestorsAreKept_EvenWhenChainIsInterleavedInStorage()
    {
        // The backward walk must resolve ancestors regardless of the order rows
        // come back from the database (they arrive newest-first here).
        var parent = Token("parent-hash", CustomerId, replacedBy: HashOf(KeepRaw));
        var keep = Token(HashOf(KeepRaw), CustomerId, replacedBy: "child-hash");
        var child = Token("child-hash", CustomerId);

        var repository = CreateRepository(new[] { child, keep, parent }, out _);

        await repository.RevokeAllForCustomerExceptFamilyAsync(CustomerId, HashOf(KeepRaw));

        Assert.All(new[] { parent, keep, child }, t => Assert.Null(t.RevokedAt));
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
        public TestAsyncEnumerable(IEnumerable<T> enumerable) : base(enumerable) { }
        public TestAsyncEnumerable(Expression expression) : base(expression) { }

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
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
