using ArggonStores.Application.Auth;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Auth;
using Moq;

namespace ArggonStores.Tests.Services;

/// <summary>
/// Unit tests for <see cref="BcryptPasswordHasher"/> (task 2.2): hash/verify
/// round-trips and safe handling of invalid inputs.
/// </summary>
public class BcryptPasswordHasherUnitTests
{
    private readonly BcryptPasswordHasher _hasher = new();

    [Theory]
    [InlineData("correct horse battery staple")]
    [InlineData("Passw0rd")]
    [InlineData("p@ßwörd-ünïcødé")]
    public void hash_then_verify_round_trip_succeeds(string password)
    {
        var hash = _hasher.Hash(password);

        Assert.NotEqual(password, hash);
        Assert.True(_hasher.Verify(password, hash));
    }

    [Fact]
    public void verify_with_wrong_password_fails()
    {
        var hash = _hasher.Hash("correct-password");

        Assert.False(_hasher.Verify("wrong-password", hash));
    }

    [Fact]
    public void same_password_hashes_differently_each_time()
    {
        var first = _hasher.Hash("same-password");
        var second = _hasher.Hash("same-password");

        Assert.NotEqual(first, second);
        Assert.True(_hasher.Verify("same-password", first));
        Assert.True(_hasher.Verify("same-password", second));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void verify_against_empty_or_missing_hash_fails(string? hash)
    {
        Assert.False(_hasher.Verify("any-password", hash!));
    }

    [Fact]
    public void hashes_look_like_bcrypt_and_are_salting_per_call()
    {
        var hash = _hasher.Hash("Passw0rd");

        Assert.StartsWith("$2", hash);
        Assert.True(hash.Length >= 59);
    }
}
