using System.Reflection;
using ArggonStores.Web.Services;

namespace ArggonStores.Web.Tests.Services;

public class StoreAccessStateTest
{
    [Fact]
    public void BillingCta_PointsAtSubscriptionFacturacion()
    {
        var state = new StoreAccessState(Mock.Of<IApiClient>(), MockAuth(false));
        Assert.Equal("/inventory/subscription", StoreAccessState.DefaultBillingCtaHref);
        Assert.Equal("/inventory/subscription", state.BillingCtaHref);
        Assert.Equal("Ir a Facturación", state.BillingCtaLabel);
    }

    [Fact]
    public async Task L3_EnsureLoaded_Failure_DoesNotMarkLoaded_AndAllowsRetry()
    {
        AlwaysThrowApi.Calls = 0;
        var state = new StoreAccessState(new AlwaysThrowApi(), MockAuth(true));
        await state.EnsureLoadedAsync();
        Assert.False(state.Loaded);
        await state.EnsureLoadedAsync();
        Assert.False(state.Loaded);
        Assert.Equal(2, AlwaysThrowApi.Calls);
    }

    [Theory]
    [InlineData("Suspended", null, "error", "alert", "block", "no está visible")]
    [InlineData("Cancelled", null, "error", "alert", "cancel", "cancelada")]
    [InlineData("ReadOnly", null, "error", "status", "lock", "solo lectura")]
    [InlineData("PastDue", null, "warning", "status", "warning", "pago pendiente")]
    [InlineData("AwaitingPaymentMethod", "BillingOnly", "warning", "status", "warning", "exportación")]
    [InlineData("AwaitingPaymentMethod", "EndOfTrialGrace", "warning", "status", "warning", "medio de pago")]
    public void Banner_CopySeverityIcon_MatchDesigner(
        string status, string? mode, string severity, string role, string icon, string snippet)
    {
        var state = new StoreAccessState(Mock.Of<IApiClient>(), MockAuth(false));
        Set(state, "SubscriptionsEnabled", true);
        Set(state, "Status", status);
        Set(state, "AccessMode", mode);

        Assert.True(state.ShowAccessBanner);
        Assert.Equal(severity, state.BannerSeverity);
        Assert.Equal(role, state.BannerRole);
        Assert.Equal(icon, state.BannerIcon);
        Assert.Contains(snippet, state.BannerText, StringComparison.OrdinalIgnoreCase);
        // English "export" as a standalone token is banned; Spanish exportar/exportación are fine.
        Assert.DoesNotMatch(@"\bexport\b", state.BannerText);
    }

    private static IAuthState MockAuth(bool authed)
    {
        var auth = new Mock<IAuthState>();
        auth.SetupGet(a => a.IsAuthenticated).Returns(authed);
        return auth.Object;
    }

    private static void Set(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)
            ?? throw new InvalidOperationException(name);
        prop.SetValue(target, value);
    }

    private sealed class AlwaysThrowApi : IApiClient
    {
        public static int Calls;
        public AlwaysThrowApi() => Calls = 0;
        public void Dispose() { }
        public Task<T> GetAsync<T>(string url, CancellationToken ct = default)
        {
            Calls++;
            throw new HttpRequestException("boom");
        }
        public Task<T> PostAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PutAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task DeleteAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicGetAsync<T>(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicPostAsync<T>(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
        public Task PublicDeleteAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicGetWithHeadersAsync<T>(string url, Dictionary<string, string> headers, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<T> PublicPostWithHeadersAsync<T>(string url, object body, Dictionary<string, string> headers, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> GetRawAsync(string url, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> PostRawAsync(string url, object body, CancellationToken ct = default) => throw new NotImplementedException();
    }
}
