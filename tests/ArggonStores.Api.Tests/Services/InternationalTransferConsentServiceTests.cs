using ArggonStores.Application.Privacy;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Shared.Privacy;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Services;

public class InternationalTransferConsentServiceTests
{
    private static readonly DateTimeOffset ConsentedAt = new(2026, 12, 11, 13, 0, 0, TimeSpan.Zero);

    private static InternationalTransferConsentService Create(
        bool enabled = true,
        string textVersion = "2026-12-11",
        string provider = "Hostinger International Ltd.",
        string country = "Brasil",
        FakeTimeProvider? clock = null) =>
        new(
            Options.Create(new InternationalTransferOptions
            {
                Enabled = enabled,
                Provider = provider,
                Country = country,
                TextVersion = textVersion
            }),
            clock);

    [Fact]
    public void Current_WithTheDefaultValues_PublishesTheFinalTextWithItsVersionProviderAndCountry()
    {
        var consent = Create();

        Assert.True(consent.Current.Enabled);
        Assert.Equal("Hostinger International Ltd.", consent.Current.Provider);
        Assert.Equal("Brasil", consent.Current.Country);
        Assert.Equal("2026-12-11", consent.Current.TextVersion);
        Assert.Equal(
            "Consiento expresamente que mis datos personales se transfieran a Hostinger International Ltd., "
            + "que aloja ArggonStores en Brasil, para que el servicio pueda funcionar (Ley 25.326, art. 12). "
            + "Podés leer más en la Política de privacidad.",
            consent.Current.Text);
    }

    [Fact]
    public void Current_TrimsTheConfiguredValues()
    {
        var consent = Create(textVersion: " 2027-01-01 ", provider: " Acme Hosting S.A. ", country: " Chile ");

        Assert.Equal("2027-01-01", consent.Current.TextVersion);
        Assert.Equal("Acme Hosting S.A.", consent.Current.Provider);
        Assert.Equal("Chile", consent.Current.Country);
        Assert.StartsWith("Consiento expresamente que mis datos personales se transfieran a Acme Hosting S.A., ", consent.Current.Text);
        Assert.Contains("que aloja ArggonStores en Chile, para que el servicio pueda funcionar", consent.Current.Text);
    }

    [Fact]
    public void Current_WhenDisabled_StillPublishesTheValuesButTheFlagIsOff()
    {
        var current = Create(enabled: false).Current;

        Assert.False(current.Enabled);
        Assert.Equal(InternationalTransferConsentText.DefaultTextVersion, current.TextVersion);
        Assert.Equal(InternationalTransferConsentText.Template, current.Text.Replace(current.Provider, "{Provider}").Replace(current.Country, "{Country}"));
    }

    [Fact]
    public void Build_FillsBothPlaceholders_Once()
    {
        var text = InternationalTransferConsentText.Build("Proveedor", "País");

        Assert.Equal(1, CountOf(text, "Proveedor"));
        Assert.Equal(1, CountOf(text, "País"));
        Assert.DoesNotContain("{", text, StringComparison.Ordinal);
        Assert.DoesNotContain("}", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{Country}", "Brasil")]
    [InlineData("Hostinger", "{Provider}")]
    [InlineData(" ", "Brasil")]
    [InlineData("Hostinger", "")]
    public void Build_RejectsAPlaceholderOrABlankInsideAValue(string provider, string country)
    {
        Assert.ThrowsAny<ArgumentException>(() => InternationalTransferConsentText.Build(provider, country));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-12-11")]
    [InlineData("anything else")]
    public void Reject_WhenDisabled_NeverRejects(string? consentedTextVersion)
    {
        Assert.Null(Create(enabled: false).Reject(consentedTextVersion));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reject_WithoutAVersion_AsksForTheConsent(string? consentedTextVersion)
    {
        var rejection = Create().Reject(consentedTextVersion);

        Assert.Equal(DataTransferConsentErrorCodes.Missing, rejection?.Code);
        Assert.Equal(InternationalTransferConsentService.MissingConsentMessage, rejection?.Message);
        Assert.Equal(InternationalTransferConsentService.MissingConsentDetailEn, rejection?.DetailEn);
    }

    [Theory]
    [InlineData("2026-11-30")]
    [InlineData("2026-12-10")]
    [InlineData("2026-12-11 x")]
    [InlineData("2026-12-1")]
    [InlineData("2026-12-11-rc1")]
    public void Reject_WithAnotherVersion_SaysTheTextChanged(string consentedTextVersion)
    {
        var rejection = Create().Reject(consentedTextVersion);

        Assert.Equal(DataTransferConsentErrorCodes.Outdated, rejection?.Code);
        Assert.Equal(InternationalTransferConsentService.OutdatedConsentMessage, rejection?.Message);
        Assert.Equal(InternationalTransferConsentService.OutdatedConsentDetailEn, rejection?.DetailEn);
    }

    [Fact]
    public void Rejections_CarryAnEnglishDetail_DistinctFromTheSpanishMessage()
    {
        var missing = Create().Reject(null)!;
        var outdated = Create().Reject("2026-11-30")!;

        Assert.NotEqual(missing.Message, missing.DetailEn);
        Assert.NotEqual(outdated.Message, outdated.DetailEn);
        Assert.DoesNotContain("Tenés", missing.DetailEn, StringComparison.Ordinal);
        Assert.All(new[] { missing.DetailEn, outdated.DetailEn }, detail => Assert.All(detail, c => Assert.True(c < 128)));
    }

    [Fact]
    public void Reject_WithTheCurrentVersion_Accepts()
    {
        Assert.Null(Create().Reject("2026-12-11"));
        Assert.Null(Create().Reject(" 2026-12-11 "));
    }

    [Fact]
    public void Records_WhenDisabled_AreNull()
    {
        var consent = Create(enabled: false);

        Assert.Null(consent.ForCustomer(Guid.NewGuid(), "203.0.113.1", "agent"));
        Assert.Null(consent.ForOrder(Guid.NewGuid(), Guid.NewGuid(), null, "203.0.113.1", "agent"));
        Assert.Null(consent.ForStore(Guid.NewGuid(), "203.0.113.1", "agent"));
    }

    [Fact]
    public void ForCustomer_KeepsTheHashOfTheShownText_TheLocale_AndTheClock()
    {
        var clock = new FakeTimeProvider(ConsentedAt);
        var service = Create(clock: clock);
        var customerId = Guid.NewGuid();

        var consent = service.ForCustomer(customerId, " 203.0.113.20 ", " consent-agent ")!;

        Assert.Equal(DataTransferConsentSubjectKind.Customer, consent.SubjectKind);
        Assert.Equal(customerId, consent.CustomerId);
        Assert.Null(consent.OrderId);
        Assert.Null(consent.StoreId);
        Assert.Equal("Hostinger International Ltd.", consent.Provider);
        Assert.Equal("Brasil", consent.Country);
        Assert.Equal("2026-12-11", consent.TextVersion);
        Assert.Equal(
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(service.Current.Text))).ToLowerInvariant(),
            consent.TextSha256);
        Assert.Equal("es-AR", consent.Locale);
        Assert.Equal(ConsentedAt.UtcDateTime, consent.ConsentedAtUtc);
        Assert.Equal("203.0.113.20", consent.IpAddress);
        Assert.Equal("consent-agent", consent.UserAgent);
    }

    [Fact]
    public void ForOrder_TiesTheConsentToTheOrderItsStoreAndTheSignedInCustomer()
    {
        var orderId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        var consent = Create().ForOrder(orderId, storeId, customerId, null, null)!;

        Assert.Equal(DataTransferConsentSubjectKind.Order, consent.SubjectKind);
        Assert.Equal(orderId, consent.OrderId);
        Assert.Equal(storeId, consent.StoreId);
        Assert.Equal(customerId, consent.CustomerId);
        Assert.Null(consent.IpAddress);
        Assert.Null(consent.UserAgent);
    }

    [Fact]
    public void ForOrder_OfAGuest_LeavesTheCustomerEmpty()
    {
        var consent = Create().ForOrder(Guid.NewGuid(), Guid.NewGuid(), null, null, null)!;

        Assert.Null(consent.CustomerId);
    }

    [Fact]
    public void ForStore_TiesTheConsentToTheStore()
    {
        var storeId = Guid.NewGuid();

        var consent = Create().ForStore(storeId, "203.0.113.30", "agent")!;

        Assert.Equal(DataTransferConsentSubjectKind.Store, consent.SubjectKind);
        Assert.Equal(storeId, consent.StoreId);
        Assert.Null(consent.OrderId);
        Assert.Null(consent.CustomerId);
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;
        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
