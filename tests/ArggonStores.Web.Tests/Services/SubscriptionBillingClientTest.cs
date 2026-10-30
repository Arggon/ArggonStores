using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Services;

/// <summary>
/// #745 A / Legal MUST + QA: empty-body 404/501 fallback and JSON problem bodies
/// must surface only the user-facing message (never Contacto/24 h, never raw JSON).
/// </summary>
public class SubscriptionBillingClientTest
{
    private const string ExactUnavailable = "Esta acción todavía no está disponible.";

    private static SubscriptionBillingClient Create(Mock<IApiClient> api) => new(api.Object);

    private static SubscriptionCancelRequest Req() => new() { Reason = "test" };

    [Theory]
    [InlineData(404)]
    [InlineData(501)]
    public async Task PostAction_EmptyBody_404Or501_ReturnsExactUnavailable_NoContactoOr24h(int status)
    {
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(status, responseBody: null, message: "fallback"));

        var client = Create(api);
        var result = await client.RequestBajaAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactUnavailable, result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
        Assert.DoesNotContain("24 h", result.Message);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(501)]
    public async Task PostAction_EmptyWhitespaceBody_404Or501_ReturnsExactUnavailable(int status)
    {
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(status, responseBody: "   ", message: "fallback"));

        var client = Create(api);
        var result = await client.RequestArrepentimientoAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactUnavailable, result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
        Assert.DoesNotContain("24 h", result.Message);
    }

    [Fact]
    public async Task PostAction_CamelCaseActionDtoBody_ExtractsMessageOnly()
    {
        var api = new Mock<IApiClient>();
        const string body = """{"ok":false,"message":"Esta acción todavía no está disponible.","tramiteId":null}""";
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(501, body, "fallback"));

        var result = await Create(api).RequestBajaAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactUnavailable, result.Message);
        Assert.DoesNotContain("{", result.Message);
        Assert.DoesNotContain("ok", result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
    }

    [Fact]
    public async Task PostAction_ProblemDetailsBody_ExtractsDetailOnly()
    {
        var api = new Mock<IApiClient>();
        const string body =
            """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"Not Implemented","status":501,"detail":"Esta acción todavía no está disponible."}""";
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(501, body, "fallback"));

        var result = await Create(api).RequestBajaAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactUnavailable, result.Message);
        Assert.DoesNotContain("{", result.Message);
        Assert.DoesNotContain("title", result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
        Assert.DoesNotContain("24 h", result.Message);
    }

    [Fact]
    public async Task PostAction_ProblemDetailsTitleOnly_ExtractsTitle()
    {
        var api = new Mock<IApiClient>();
        const string body = """{"title":"Not Implemented","status":501}""";
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(501, body, "fallback"));

        var result = await Create(api).RequestArrepentimientoAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal("Not Implemented", result.Message);
        Assert.DoesNotContain("{", result.Message);
    }
}
