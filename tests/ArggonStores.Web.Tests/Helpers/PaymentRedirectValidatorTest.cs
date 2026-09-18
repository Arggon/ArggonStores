using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// Task-issue-42: the init_point host allowlist must accept only MercadoPago checkout
/// hosts (exact and subdomains, including sandbox) and reject lookalike hosts and URLs
/// that merely mention the domain elsewhere.
/// </summary>
public class PaymentRedirectValidatorTest
{
    [Theory]
    [InlineData("https://www.mercadopago.com/checkout/v1/redirect?pref-id=1")]
    [InlineData("https://mercadopago.com/checkout/v1/redirect?pref-id=1")]
    [InlineData("https://sandbox.mercadopago.com/checkout/v1/redirect?pref-id=1")]
    [InlineData("https://api.mercadopago.com/checkout/v1/redirect?pref-id=1")]
    [InlineData("HTTPS://WWW.MERCADOPAGO.COM/CHECKOUT/V1/REDIRECT")]
    public void IsAllowedInitPoint_LegitMercadoPagoUrls_AreAllowed(string url)
    {
        Assert.True(PaymentRedirectValidator.IsAllowedInitPoint(url));
    }

    [Theory]
    [InlineData("https://mercadopago.com.evil.io/checkout/v1/redirect")]
    [InlineData("https://evil.com?u=mercadopago.com")]
    [InlineData("https://mercadopago.com.evil.io/?next=https://mercadopago.com")]
    [InlineData("https://notmercadopago.com/checkout")]
    [InlineData("https://mercadopago.com.attacker.test/payload")]
    [InlineData("ftp://mercadopago.com/checkout")]
    [InlineData("file:///mercadopago.com")]
    [InlineData("not a url")]
    [InlineData("")]
    [InlineData(null)]
    public void IsAllowedInitPoint_LookalikeOrInvalidUrls_AreRejected(string? url)
    {
        Assert.False(PaymentRedirectValidator.IsAllowedInitPoint(url));
    }
}
