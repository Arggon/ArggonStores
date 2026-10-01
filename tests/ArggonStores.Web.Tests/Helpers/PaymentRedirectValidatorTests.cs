using ArggonStores.Web.Helpers;

namespace ArggonStores.Web.Tests.Helpers;

/// <summary>
/// PaymentRedirectValidator allowlist contract (task-issue-42 defense in depth +
/// bug-paynow-country-tld-initpoint): the production MercadoPago checkout
/// <c>init_point</c> is served from the country portals (Argentina:
/// <c>https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=...</c>), so those
/// hosts must be accepted while lookalike domains stay rejected.
/// </summary>
public class PaymentRedirectValidatorTests
{
    [Theory]
    [InlineData("https://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://mercadopago.com.ar/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://www.mercadopago.com.br/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://www.mercadopago.com.mx/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://www.mercadopago.com.co/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://www.mercadopago.com.pe/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://www.mercadopago.com.uy/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://www.mercadopago.cl/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://sandbox.mercadopago.com/checkout/v1/redirect?pref-id=123")]
    [InlineData("https://www.mercadopago.com/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://checkout.mercadopago.com/checkout/v1/redirect?pref_id=123")]
    [InlineData("HTTPS://WWW.MERCADOPAGO.COM.AR/checkout/v1/redirect?pref_id=123")]
    public void IsAllowedInitPoint_AcceptsMercadoPagoCheckoutHosts(string url)
    {
        Assert.True(PaymentRedirectValidator.IsAllowedInitPoint(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/checkout/v1/redirect?pref_id=123")]
    [InlineData("not a url")]
    [InlineData("ftp://www.mercadopago.com.ar/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://mercadopago.com.evil.io/checkout/v1/redirect?pref-id=test")]
    [InlineData("https://mercadopago.com.ar.evil.io/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://evil-mercadopago.com.ar/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://mercadopago.com@evil.io/checkout/v1/redirect?pref_id=123")]
    [InlineData("https://evil.com?u=mercadopago.com")]
    [InlineData("https://mercadopago.com.ar:8080.evil.io/checkout?pref_id=123")]
    public void IsAllowedInitPoint_RejectsNonMercadoPagoHosts(string? url)
    {
        Assert.False(PaymentRedirectValidator.IsAllowedInitPoint(url));
    }
}
