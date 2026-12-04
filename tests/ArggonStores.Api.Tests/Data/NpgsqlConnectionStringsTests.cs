using ArggonStores.Infrastructure.Data;
using Npgsql;

namespace ArggonStores.Tests.Data;

public class NpgsqlConnectionStringsTests
{
    [Theory]
    [InlineData("Host=postgres;Username=arggonstores_app;Password=secret")]
    [InlineData("Host=postgres;Username=arggonstores_app;Password=secret;GSS Encryption Mode=Disable")]
    public void DisablesGssEncryptionWhenNobodyAskedForIt(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(
            NpgsqlConnectionStrings.DisableGssEncryptionUnlessAsked(connectionString));

        Assert.Equal(GssEncryptionMode.Disable, builder.GssEncryptionMode);
        Assert.Equal("postgres", builder.Host);
        Assert.Equal("arggonstores_app", builder.Username);
        Assert.Equal("secret", builder.Password);
    }

    [Theory]
    [InlineData("GSS Encryption Mode=Prefer")]
    [InlineData("GSS Encryption Mode=Require")]
    public void KeepsTheModeTheConnectionStringAsksFor(string mode)
    {
        var asked = $"Host=postgres;Username=user;Password=secret;{mode}";

        var builder = new NpgsqlConnectionStringBuilder(NpgsqlConnectionStrings.DisableGssEncryptionUnlessAsked(asked));

        Assert.Equal(new NpgsqlConnectionStringBuilder(asked).GssEncryptionMode, builder.GssEncryptionMode);
        Assert.NotEqual(GssEncryptionMode.Disable, builder.GssEncryptionMode);
        Assert.Equal("user", builder.Username);
    }
}
