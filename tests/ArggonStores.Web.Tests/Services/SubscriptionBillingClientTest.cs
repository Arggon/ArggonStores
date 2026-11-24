using ArggonStores.Shared.Billing;
using ArggonStores.Web.Models;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;

namespace ArggonStores.Web.Tests.Services;

public class SubscriptionBillingClientTest
{
    private const string ExactUnavailable = SubscriptionBillingClient.UnavailableMessage;
    private const string ExactGeneric = SubscriptionBillingClient.GenericFailureMessage;

    private static SubscriptionBillingClient Create(Mock<IApiClient> api) => new(api.Object);

    private static SubscriptionCancelRequest Req(string? note = "test") => new() { Reason = "Baja", Note = note };

    [Theory]
    [InlineData(404)]
    [InlineData(501)]
    public async Task PostAction_EmptyBody_404Or501_ReturnsExactUnavailable_NoContactoOr24h(int status)
    {
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(status, responseBody: null, message: "fallback"));

        var result = await Create(api).RequestBajaAsync(Req());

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

        var result = await Create(api).RequestArrepentimientoAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactUnavailable, result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
        Assert.DoesNotContain("24 h", result.Message);
    }

    [Fact]
    public async Task PostAction_CamelCaseActionDtoBody_404Or501_ReturnsExactUnavailable()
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
        Assert.DoesNotContain("Contacto", result.Message);
    }

    [Fact]
    public async Task PostAction_ProblemDetailsTitleOnly_404Or501_StillReturnsExactUnavailable()
    {
        var api = new Mock<IApiClient>();
        const string body = """{"title":"Not Implemented","status":501}""";
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(501, body, "fallback"));

        var result = await Create(api).RequestArrepentimientoAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactUnavailable, result.Message);
        Assert.DoesNotContain("Not Implemented", result.Message);
        Assert.DoesNotContain("{", result.Message);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(502)]
    public async Task PostAction_400_429_5xx_ReturnsExactGenericFailure(int status)
    {
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(status, """{"detail":"internal boom"}""", "fallback"));

        var result = await Create(api).RequestBajaAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(ExactGeneric, result.Message);
        Assert.DoesNotContain("boom", result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
    }

    [Fact]
    public async Task PostAction_409_NotEligible_MapsCodeAndDetail()
    {
        var api = new Mock<IApiClient>();
        const string body = """{"title":"Conflict","status":409,"detail":"No podés darte de baja en este estado.","code":"not_eligible"}""";
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(409, body, "fallback"));

        var result = await Create(api).RequestBajaAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(SelfServiceCancelErrorCodes.NotEligible, result.Code);
        Assert.Equal("No podés darte de baja en este estado.", result.Message);
        Assert.DoesNotContain("Contacto", result.Message);
    }

    [Fact]
    public async Task PostAction_409_WindowClosed_MapsCodeAndDetail()
    {
        var api = new Mock<IApiClient>();
        const string body = """{"title":"Conflict","status":409,"detail":"Pasaron los 10 días corridos.","code":"window_closed"}""";
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(409, body, "fallback"));

        var result = await Create(api).RequestArrepentimientoAsync(Req());

        Assert.False(result.Ok);
        Assert.Equal(SelfServiceCancelErrorCodes.WindowClosed, result.Code);
        Assert.Equal("Pasaron los 10 días corridos.", result.Message);
    }

    [Fact]
    public async Task PostAction_Idempotent200_ReturnsSameTramiteId()
    {
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionActionResultDto
            {
                Ok = true,
                Message = "Baja ya registrada.",
                TramiteId = "TR-IDEMP-001",
            });

        var result = await Create(api).RequestBajaAsync(Req(note: null));

        Assert.True(result.Ok);
        Assert.Equal("TR-IDEMP-001", result.TramiteId);
        Assert.False(string.IsNullOrWhiteSpace(result.TramiteId));
    }

    [Fact]
    public async Task PostAction_ClampsNoteTo500BeforePost()
    {
        SubscriptionCancelRequest? captured = null;
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<string, object, CancellationToken>((_, body, _) => captured = Assert.IsType<SubscriptionCancelRequest>(body))
            .ReturnsAsync(new SubscriptionActionResultDto { Ok = true, TramiteId = "TR-1", Message = "ok" });

        var longNote = new string('x', 612);
        await Create(api).RequestBajaAsync(Req(note: longNote));

        Assert.NotNull(captured);
        Assert.Equal(500, captured!.Note!.Length);
        Assert.Equal(new string('x', 500), captured.Note);
    }

    [Fact]
    public async Task PostAction_NullOrShortNote_PostedUnchanged()
    {
        SubscriptionCancelRequest? captured = null;
        var api = new Mock<IApiClient>();
        api.Setup(a => a.PostAsync<SubscriptionActionResultDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback<string, object, CancellationToken>((_, body, _) => captured = Assert.IsType<SubscriptionCancelRequest>(body))
            .ReturnsAsync(new SubscriptionActionResultDto { Ok = true, TramiteId = "TR-1", Message = "ok" });

        await Create(api).RequestBajaAsync(Req(note: null));

        Assert.NotNull(captured);
        Assert.Null(captured!.Note);

        captured = null;
        await Create(api).RequestBajaAsync(Req(note: "hola"));

        Assert.NotNull(captured);
        Assert.Equal("hola", captured!.Note);
    }
}
