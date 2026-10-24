using ArggonStores.Shared.Store;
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
        Assert.Equal(StoreSubdomain.TooLongMessage, StoreSubdomain.Validate(Over64));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("ab")]
    public void Validate_TooShort_ReturnsTooShortMessage(string name) =>
        Assert.Equal(StoreSubdomain.TooShortMessage, StoreSubdomain.Validate(name));

    [Theory]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("a--b")]
    [InlineData("xn--abc")]
    [InlineData("under_score")]
    [InlineData("has space")]
    [InlineData("ABC")]
    public void Validate_InvalidCharacters_ReturnsInvalidCharactersMessage(string name) =>
        Assert.Equal(StoreSubdomain.InvalidCharactersMessage, StoreSubdomain.Validate(name));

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
    [InlineData("AutoDiscover")]
    [InlineData(" MTA-STS ")]
    [InlineData("Checkout")]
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

    [Theory]
    [InlineData("autodiscover")]
    [InlineData("autoconfig")]
    [InlineData("mta-sts")]
    [InlineData("billing")]
    [InlineData("payments")]
    [InlineData("checkout")]
    public void Validate_MailAndPaymentNames_AreReserved(string name) =>
        Assert.Equal(StoreSubdomain.ReservedMessage, StoreSubdomain.Validate(name));

    [Fact]
    public void Messages_AreVoseoAndSayHowToFix()
    {
        Assert.Equal("El subdominio tiene que tener al menos 3 caracteres. Probá con un nombre más largo.", StoreSubdomain.TooShortMessage);
        Assert.Equal("El subdominio puede tener hasta 63 caracteres. Probá con un nombre más corto.", StoreSubdomain.TooLongMessage);
        Assert.Equal("El subdominio solo puede tener letras minúsculas, números y guiones, sin guiones al principio, al final ni dobles. Corregilo y probá de nuevo.", StoreSubdomain.InvalidCharactersMessage);
        Assert.Equal("Ese nombre está reservado. Elegí otro.", StoreSubdomain.ReservedMessage);
    }

    // The read-only report (scripts/sql/766-noncompliant-subdomains.sql) inlines the reserved
    // list; keep it in sync and SELECT-only.
    [Fact]
    public void NoncompliantReport_MatchesReservedList_AndIsReadOnly()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var sql = File.ReadAllText(Path.Combine(dir!.FullName, "scripts", "sql", "766-noncompliant-subdomains.sql"));

        var listed = System.Text.RegularExpressions.Regex.Matches(sql, @"^\s+\('([^']+)'\)", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToHashSet();
        Assert.True(listed.SetEquals(StoreSubdomain.Reserved));
        Assert.Contains("BEGIN TRANSACTION READ ONLY;", sql);
        Assert.DoesNotMatch(@"(?im)^\s*(UPDATE|DELETE|INSERT|ALTER|DROP|TRUNCATE)\b", sql);
    }
}
