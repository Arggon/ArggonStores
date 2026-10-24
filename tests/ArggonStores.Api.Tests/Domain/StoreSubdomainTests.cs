using ArggonStores.Domain.ValueObjects;

namespace ArggonStores.Tests.Domain;

/// <summary>#766: store subdomain rule (3-63 chars, single hyphens, reserved names).</summary>
public class StoreSubdomainTests
{
    private static readonly string Max63 = new string('a', 62) + "b";
    private static readonly string Over64 = new string('a', 64);

    [Theory]
    [InlineData("abc")]
    [InlineData("principal")]
    [InlineData("mi-tienda")]
    [InlineData("store-1")]
    [InlineData("a-b-c")]
    [InlineData("123")]
    public void Validate_ValidNames_ReturnsNull(string name) =>
        Assert.Null(StoreSubdomain.Validate(name));

    [Fact]
    public void Validate_63Chars_IsValid_64Chars_IsNot()
    {
        Assert.Null(StoreSubdomain.Validate(Max63));
        Assert.Equal(StoreSubdomain.InvalidFormatMessage, StoreSubdomain.Validate(Over64));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("ab")]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("a--b")]
    [InlineData("xn--abc")]
    [InlineData("under_score")]
    [InlineData("has space")]
    [InlineData("ABC")]
    public void Validate_InvalidFormat_ReturnsFormatMessage(string name) =>
        Assert.Equal(StoreSubdomain.InvalidFormatMessage, StoreSubdomain.Validate(name));

    public static TheoryData<string> ReservedNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in StoreSubdomain.Reserved.Where(n => n.Length >= StoreSubdomain.MinLength))
        {
            data.Add(name);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ReservedNames))]
    public void Validate_EachReservedName_ReturnsReservedMessage(string name) =>
        Assert.Equal(StoreSubdomain.ReservedMessage, StoreSubdomain.Validate(name));

    [Theory]
    [InlineData("ADMIN")]
    [InlineData("Admin")]
    [InlineData("  www  ")]
    [InlineData("Api")]
    public void NormalizeThenValidate_ReservedIsCaseInsensitive(string input) =>
        Assert.Equal(StoreSubdomain.ReservedMessage, StoreSubdomain.Validate(StoreSubdomain.Normalize(input)));

    [Fact]
    public void Reserved_ContainsRequiredNames()
    {
        string[] required =
        [
            "www", "api", "admin", "app", "mail", "ftp", "static", "cdn", "assets", "auth", "login",
            "status", "dashboard", "support", "help", "blog", "dev", "staging", "test",
        ];
        Assert.All(required, n => Assert.Contains(n, StoreSubdomain.Reserved));
    }
}
