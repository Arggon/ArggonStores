using System.Text.Json;
using ArggonStores.Shared.Store;
using ArggonStores.Web.Models;
using ArggonStores.Web.Pages;
using ArggonStores.Web.Services;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// bUnit tests for the Manager settings panel (spec store-settings — "Manager settings
/// panel"). The panel must render MercadoPago credential state as masked values or
/// configured/not-configured indicators — never plaintext secrets — plus the store
/// timezone selector (spec display-sales-in-user-timezone tasks 6.1/6.2).
/// </summary>
public class StoreSettingsPageTest : BunitContext
{
    private static readonly Guid StoreId = Guid.Parse("AAAA0001-0000-4000-8000-000000000001");
    private const string PlaintextPublicKey = "APP_USR-PUBLIC_KEY_STORE_A_9876";

    private readonly Mock<IAuthState> _authState = new();
    private readonly Mock<IQueryCacheService> _cache = new();
    private readonly Mock<IApiClient> _apiClient = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZone = new();
    private readonly Mock<IStoreCrudService> _stores = new();
    private readonly Mock<IStoreAccessState> _storeAccess;

    public StoreSettingsPageTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _authState.SetupGet(a => a.StoreId).Returns(StoreId.ToString());

        // 973 S2b follow-up: the page hides its save action when catalog writes
        // are denied; full capabilities by default so existing tests are unchanged.
        _storeAccess = new Mock<IStoreAccessState>();
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(true);
        Services.AddSingleton(_storeAccess.Object);
        _dateTimeZone
            .Setup(d => d.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(TimeZoneInfo.Utc);
        _dateTimeZone
            .Setup(d => d.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo?>()))
            .Returns((DateTimeOffset utc, string? format, TimeZoneInfo? zone) =>
                TimeZoneInfo.ConvertTime(utc, zone ?? TimeZoneInfo.Utc)
                    .ToString(format ?? "dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        _stores.Setup(s => s.GetAgreementAcceptanceAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementAcceptanceStatusDto());
    }

    private StoreSettingsDto ConfiguredSettings() => new()
    {
        StoreId = StoreId,
        RequireIndependentApprover = true,
        MercadoPagoEnabled = true,
        MercadoPagoConfigured = true,
        MercadoPagoMode = "prod",
        MercadoPagoPublicKeyMasked = "••••9876",
        MercadoPagoOAuthConfigured = false
    };

    private void RegisterSettingsService(StoreSettingsDto dto)
    {
        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(dto, isLoading: false, isError: false, error: null, isStale: false));

        Services.AddSingleton(_apiClient.Object);
        Services.AddSingleton(_cache.Object);
        Services.AddSingleton(_authState.Object);
        Services.AddSingleton(_dateTimeZone.Object);
        Services.AddSingleton(Mock.Of<ILogger<StoreSettings>>());
        Services.AddSingleton(_stores.Object);
        Services.AddSingleton<IStoreSettingsService>(new StoreSettingsService(_apiClient.Object, _cache.Object, _authState.Object));
    }

    // 973 S2b follow-up: no save affordance in read-only states (API gate still 403s).
    [Fact]
    public void SaveButton_Hidden_WhenCatalogMutateDenied()
    {
        _storeAccess.SetupGet(a => a.CanMutateCatalog).Returns(false);
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Configurado", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid='store-settings-save']"));
        Assert.DoesNotContain("Guardar", cut.Markup);

        // Inert form: switches/select disabled so nothing can be flipped into a
        // silent no-save; the manual-credentials path (whose only commit was the
        // hidden Save) is gone; a muted read-only line replaces the footer.
        foreach (var id in new[] { "independent-approver-switch", "delivery-enabled-switch", "mercadopago-enabled-switch" })
        {
            Assert.True(cut.Find($"[data-testid='{id}']").HasAttribute("disabled"), $"{id} should be disabled");
        }
        Assert.True(cut.Find("#timezone-select").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll("[data-testid='mp-btn-manual']"));
        Assert.Single(cut.FindAll("[data-testid='store-settings-readonly-note']"));
        Assert.Contains("Solo lectura", cut.Find("[data-testid='store-settings-readonly-note']").TextContent);
        Assert.Contains("Preferencias de gestión de tu tienda.", cut.Markup);
        Assert.DoesNotContain("Configurá las preferencias", cut.Markup);
    }

    [Fact]
    public void SaveButton_Shown_WhenCatalogMutateAllowed()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid='store-settings-save']")));
    }

    // bug #717 P2: [overflow-wrap:anywhere] split words mid-word at 360px/200%
    // ("Ingr|esar"); text containers use break-words (overflow-wrap: break-word).
    [Fact]
    public void TextContainers_UseBreakWords_NotOverflowWrapAnywhere()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Configurado", cut.Markup));
        Assert.DoesNotContain("overflow-wrap:anywhere", cut.Markup, StringComparison.Ordinal);
        Assert.True(cut.FindAll(".break-words").Count >= 6);
    }

    // #718 round 2 P1: break-words on the flex <button> did not wrap its label
    // (232px of text in a 166px overflow-hidden button at 360/200%). The label is
    // its own shrinkable span and the Button's inner flex wrapper may shrink too;
    // buttons go full width below sm.
    [Fact]
    public void MercadoPagoButtons_LabelsAreShrinkableWrappingSpans()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Configurado", cut.Markup));
        var buttons = new[] { cut.Find("[data-testid='mp-btn-oauth']"), cut.Find("[data-testid='mp-btn-manual']") };
        Assert.Empty(cut.FindAll("[data-testid='mp-btn']"));
        foreach (var b in buttons)
        {
            Assert.Contains("w-full", b.ClassList);
            Assert.Contains("sm:w-auto", b.ClassList);
            Assert.Contains("[&>span]:min-w-0", b.ClassList);
            Assert.Contains("[&>span]:flex-col", b.ClassList);
            Assert.Contains("sm:[&>span]:flex-row", b.ClassList);
            Assert.Contains("max-sm:px-2", b.ClassList);
            var label = b.QuerySelector("[data-testid$='-label']");
            Assert.NotNull(label);
            Assert.Contains("min-w-0", label!.ClassList);
            Assert.Contains("break-words", label.ClassList);
        }
        Assert.Contains("Ingresar credenciales manualmente", buttons[1].TextContent);
        var h1 = cut.Find("h1");
        Assert.Equal("es", h1.GetAttribute("lang"));
        Assert.Contains("@max-3xl:hyphens-auto", h1.ClassList);
        Assert.All(buttons, b => Assert.Contains("@max-3xl:hyphens-auto", b.QuerySelector("[data-testid$='-label']")!.ClassList));
    }

    [Fact]
    public void ToggleRows_WrapAndSwitchesHaveNamesAndHitArea()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Configurado", cut.Markup));
        var rows = new[] { "approver", "delivery", "mercadopago" }
            .Select(id => cut.FindAll($"[data-testid='settings-toggle-row-{id}']"))
            .Select(found => Assert.Single(found))
            .ToList();
        Assert.Empty(cut.FindAll("[data-testid='settings-toggle-row']"));
        foreach (var row in rows)
        {
            Assert.Contains("flex-wrap", row.ClassList);
            var text = row.Children[0];
            Assert.Contains("min-w-0", text.ClassList);
            Assert.Contains("flex-1", text.ClassList);
            Assert.Contains("basis-48", text.ClassList);
            var sw = row.QuerySelector("[role='switch']");
            Assert.NotNull(sw);
            Assert.Contains("shrink-0", sw!.ClassList);
            Assert.Contains("before:-inset-y-1.5", sw.ClassList);
            Assert.False(string.IsNullOrWhiteSpace(sw.GetAttribute("aria-label")));
        }
    }

    [Fact]
    public void ConfiguredStore_RendersMaskedCredentials_NotPlaintext()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Configurado", cut.Markup));

        Assert.Contains("••••9876", cut.Markup);
        Assert.Contains("prod", cut.Markup);
        Assert.Contains("Ingreso manual", cut.Markup);
        Assert.DoesNotContain(PlaintextPublicKey, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void UnconfiguredStore_RendersNotConfiguredBadge_AndNoCredentialValues()
    {
        RegisterSettingsService(new StoreSettingsDto
        {
            StoreId = StoreId,
            RequireIndependentApprover = true,
            MercadoPagoEnabled = false,
            MercadoPagoConfigured = false,
            MercadoPagoPublicKeyMasked = string.Empty
        });

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("No configurado", cut.Markup));

        Assert.DoesNotContain("••••", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("APP_USR", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ReAuthorizationRequired_RendersReauthorizeBadge()
    {
        RegisterSettingsService(ConfiguredSettings() with
        {
            MercadoPagoOAuthConfigured = true,
            MercadoPagoOAuthNeedsReAuthorization = true
        });

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() => Assert.Contains("Requiere reautorización", cut.Markup));
        Assert.Contains("Reautorizar cuenta Mercado Pago", cut.Markup);
    }

    [Fact]
    public void UnsetTimezone_ProposesBrowserDetectedDefault_WhenAmongOptions()
    {
        var buenosAires = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
        _dateTimeZone
            .Setup(d => d.GetTargetZoneAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(buenosAires);
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() =>
            Assert.Equal("America/Argentina/Buenos_Aires",
                cut.Find("#timezone-select").GetAttribute("value")));
    }

    [Fact]
    public void StoredTimezone_PreselectsStoredValue_WithoutProposingDefault()
    {
        RegisterSettingsService(ConfiguredSettings() with { Timezone = "America/Santiago" });

        var cut = Render<StoreSettings>();

        cut.WaitForAssertion(() =>
            Assert.Equal("America/Santiago", cut.Find("#timezone-select").GetAttribute("value")));
        _dateTimeZone.Verify(
            d => d.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Saving_SendsSelectedTimezone_InUpdateRequest()
    {
        RegisterSettingsService(ConfiguredSettings());
        UpdateStoreSettingsRequest? capturedRequest = null;
        _apiClient
            .Setup(a => a.PutAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<object>(),
                It.IsAny<CancellationToken>()))
            .Callback((string _, object body, CancellationToken _) => capturedRequest = (UpdateStoreSettingsRequest)body)
            .ReturnsAsync(ConfiguredSettings());

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#timezone-select")));

        cut.Find("#timezone-select").Change("America/Lima");
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.NotNull(capturedRequest));
        Assert.Equal("America/Lima", capturedRequest!.Timezone);
    }

    [Fact]
    public void ApiRejectsInvalidTimezone_ShowsInlineValidationMessage()
    {
        RegisterSettingsService(ConfiguredSettings());
        const string detail = "La zona horaria \"Marte/Olympus\" no es válida.";
        var problemBody = JsonSerializer.Serialize(new
        {
            type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            title = "One or more validation errors occurred.",
            status = 400,
            errors = new { Timezone = new[] { detail } }
        });
        _apiClient
            .Setup(a => a.PutAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<object>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(400, problemBody, null));

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#timezone-select")));

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => Assert.Contains(detail, cut.Markup));
        // Inline field error next to the selector, mirroring the manualMode pattern.
        Assert.Contains("text-error", cut.Markup);
    }

    [Fact]
    public void MercadoPagoUpdatedAt_RendersInResolvedDisplayTimezone()
    {
        var utcUpdatedAt = new DateTime(2026, 8, 26, 12, 0, 0, DateTimeKind.Utc);
        RegisterSettingsService(ConfiguredSettings() with { MercadoPagoUpdatedAt = utcUpdatedAt });

        var cut = Render<StoreSettings>();

        // Resolved zone is UTC (default mock); invariant "g" format of 12:00 UTC.
        cut.WaitForAssertion(() => Assert.Contains("08/26/2026 12:00", cut.Markup));
    }

    [Fact]
    public void Switches_RenderExplicitAriaChecked_TrueFalse_Strings()
    {
        // A bare bool bound to aria-checked renders as an empty attribute when
        // ON and is omitted entirely when OFF (Blazor bool-attribute semantics),
        // so AT cannot announce the switch state; role=switch requires the
        // explicit "true"/"false" strings (PR #541 pattern).
        RegisterSettingsService(ConfiguredSettings() with { DeliveryEnabled = true });

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[role='switch']").Count));

        var switches = cut.FindAll("[role='switch']");
        Assert.Equal("true", switches[0].GetAttribute("aria-checked")); // aprobador independiente (ON)
        Assert.Equal("true", cut.Find("[data-testid='delivery-enabled-switch']").GetAttribute("aria-checked"));
        Assert.Equal("true", switches[2].GetAttribute("aria-checked")); // MercadoPago (ON)

        cut.FindAll("[role='switch']")[0].Click();
        cut.Find("[data-testid='delivery-enabled-switch']").Click();
        cut.FindAll("[role='switch']")[2].Click();

        var toggled = cut.FindAll("[role='switch']");
        Assert.Equal("false", toggled[0].GetAttribute("aria-checked"));
        Assert.Equal("false", cut.Find("[data-testid='delivery-enabled-switch']").GetAttribute("aria-checked"));
        Assert.Equal("false", toggled[2].GetAttribute("aria-checked"));
    }

    [Fact]
    public void EnablingCardWithoutLinkedAccount_ShowsFieldLevelMessageAtSwitch()
    {
        RegisterSettingsService(new StoreSettingsDto
        {
            StoreId = StoreId,
            RequireIndependentApprover = true,
            MercadoPagoEnabled = false,
            MercadoPagoConfigured = false,
            MercadoPagoPublicKeyMasked = string.Empty
        });

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='mercadopago-enabled-switch']")));

        var mpSwitch = cut.Find("[data-testid='mercadopago-enabled-switch']");
        Assert.Null(mpSwitch.GetAttribute("aria-invalid"));
        Assert.Null(mpSwitch.GetAttribute("aria-describedby"));

        mpSwitch.Click();
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() =>
        {
            var toggled = cut.Find("[data-testid='mercadopago-enabled-switch']");
            Assert.Equal("true", toggled.GetAttribute("aria-invalid"));
            var describedBy = toggled.GetAttribute("aria-describedby");
            Assert.False(string.IsNullOrEmpty(describedBy));
            var error = cut.Find($"#{describedBy}");
            Assert.Equal(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage, error.TextContent.Trim());
            Assert.Contains("Para cobrar con tarjeta, primero conectá tu cuenta de Mercado Pago", error.TextContent);
        });
        Assert.DoesNotContain("Corregí los errores antes de guardar.", cut.Markup);
        // Toast is generic so screen readers don't hear the field message twice.
        Assert.Contains("No se pudo guardar. Revisá los errores.", cut.Markup);
        Assert.Single(cut.FindAll("*"), e => e.ChildElementCount == 0
            && e.TextContent.Contains(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage));
        _apiClient.Verify(a => a.PutAsync<StoreSettingsDto>(
            It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);

        // Turning the switch off clears the field error and its ARIA wiring.
        cut.Find("[data-testid='mercadopago-enabled-switch']").Click();
        var off = cut.Find("[data-testid='mercadopago-enabled-switch']");
        Assert.Null(off.GetAttribute("aria-invalid"));
        Assert.Null(off.GetAttribute("aria-describedby"));
    }

    [Fact]
    public void ApiRejectsCardWithoutLinkedAccount_MapsCodeToFieldLevelMessage()
    {
        RegisterSettingsService(ConfiguredSettings());
        var problemBody = JsonSerializer.Serialize(new
        {
            type = "about:blank",
            title = "Bad Request",
            status = 400,
            detail = StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage,
            code = StoreSettingsErrorCodes.MercadoPagoNotLinked
        });
        _apiClient
            .Setup(a => a.PutAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<object>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(400, problemBody, null));

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='mercadopago-enabled-switch']")));

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() =>
        {
            var mpSwitch = cut.Find("[data-testid='mercadopago-enabled-switch']");
            Assert.Equal("true", mpSwitch.GetAttribute("aria-invalid"));
            Assert.Contains(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage,
                cut.Find($"#{mpSwitch.GetAttribute("aria-describedby")}").TextContent);
        });
    }

    [Fact]
    public void AlreadyOnStoreWithoutLinkedAccount_CanSaveUnrelatedSettings()
    {
        RegisterSettingsService(new StoreSettingsDto
        {
            StoreId = StoreId,
            RequireIndependentApprover = true,
            MercadoPagoEnabled = true,
            MercadoPagoConfigured = false,
            MercadoPagoPublicKeyMasked = string.Empty
        });

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='mercadopago-enabled-switch']")));

        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => _apiClient.Verify(a => a.PutAsync<StoreSettingsDto>(
            It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once));
        var mpSwitch = cut.Find("[data-testid='mercadopago-enabled-switch']");
        Assert.Null(mpSwitch.GetAttribute("aria-invalid"));
        Assert.DoesNotContain(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage, cut.Markup);
    }

    [Fact]
    public void ReauthorizationNotice_UsesVoseoCopy()
    {
        RegisterSettingsService(ConfiguredSettings() with
        {
            MercadoPagoOAuthConfigured = true,
            MercadoPagoOAuthNeedsReAuthorization = true
        });

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.Contains(
            "La conexión con tu cuenta venció. Reautorizá la cuenta para que ArggonStores pueda renovar el acceso automáticamente.",
            cut.Markup));
    }

    [Fact]
    public void SuccessfulSave_RefreshesStoredCardsOnState_ForLaterOffToOnChecks()
    {
        // Loaded off with stored credentials; the reload after saving comes back off and
        // without credentials (stale/edge snapshot). The PUT response says it is now on,
        // so turning the switch back on must not be treated as an off-to-on change.
        var initial = ConfiguredSettings() with { MercadoPagoEnabled = false };
        var reloaded = initial with { MercadoPagoConfigured = false, MercadoPagoPublicKeyMasked = string.Empty };
        RegisterSettingsService(initial);
        _cache
            .SetupSequence(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<StoreSettingsDto>>>(),
                It.IsAny<QueryOptions>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(initial, isLoading: false, isError: false, error: null, isStale: false))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(reloaded, isLoading: false, isError: false, error: null, isStale: false))
            .ReturnsAsync(new QueryResult<StoreSettingsDto>(reloaded, isLoading: false, isError: false, error: null, isStale: false));
        _apiClient
            .Setup(a => a.PutAsync<StoreSettingsDto>(
                It.IsAny<string>(),
                It.IsAny<object>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(initial with { MercadoPagoEnabled = true });

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='mercadopago-enabled-switch']")));

        cut.Find("[data-testid='mercadopago-enabled-switch']").Click();
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();
        cut.WaitForAssertion(() => _apiClient.Verify(a => a.PutAsync<StoreSettingsDto>(
            It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once));

        // The stale reload shows the switch off again; turning it back on is the
        // off-to-on case that must now use the saved (on) baseline.
        var mpSwitch = cut.Find("[data-testid='mercadopago-enabled-switch']");
        Assert.Equal("false", mpSwitch.GetAttribute("aria-checked"));
        mpSwitch.Click();
        Assert.Equal("true", cut.Find("[data-testid='mercadopago-enabled-switch']").GetAttribute("aria-checked"));
        cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).Click();

        cut.WaitForAssertion(() => _apiClient.Verify(a => a.PutAsync<StoreSettingsDto>(
            It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Exactly(2)));
        Assert.DoesNotContain(StoreSettingsErrorCodes.MercadoPagoNotLinkedMessage, cut.Markup);
    }

    [Fact]
    public void SuccessfulSave_RestoresFocusToSaveButton()
    {
        RegisterSettingsService(ConfiguredSettings());
        _apiClient
            .Setup(a => a.PutAsync<StoreSettingsDto>(
                It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ConfiguredSettings());

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("[data-testid='store-settings-save']")));

        cut.Find("[data-testid='store-settings-save']").Click();

        // The disabled-while-saving button dropped focus to <body>; it is focused again.
        cut.WaitForAssertion(() => Assert.Single(JSInterop.VerifyFocusAsyncInvoke(calledTimes: 1)));
    }

    // task-layout-200-percent-font: at 360px/200% font long words pushed the card
    // wider than the viewport and Guardar started at x=-90.
    [Fact]
    public void Layout_TextBlocksShrinkAndWrap_SoSaveBarStaysOnScreen()
    {
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("h1")));

        Assert.Contains("min-w-0", cut.Find("h1").ParentElement!.GetAttribute("class"));
        var saveBar = cut.FindAll("button").Single(b => b.TextContent.Contains("Guardar")).ParentElement!;
        Assert.Contains("flex-wrap", saveBar.GetAttribute("class"));
    }


    [Fact]
    public void MerchantAgreementSection_ShowsAcceptedLabel_NotRawId_AndDurableLink()
    {
        _stores.Setup(s => s.GetAgreementAcceptanceAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementAcceptanceStatusDto
            {
                CurrentTermsVersion = "2026-11-02-draft-3",
                AcceptedTermsVersion = "2026-11-02-draft-3",
                TermsAcceptedAtUtc = DateTimeOffset.Parse("2026-11-01T15:00:00Z"),
                TermsCurrent = true,
                DpaCurrent = true,
                AllCurrent = true,
            });
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.Contains("merchant-agreement-accepted", cut.Markup));
        Assert.Contains("Versión del 02/11/2026 (borrador)", cut.Markup);
        Assert.DoesNotContain(
            "2026-11-02-draft-3",
            cut.Find("[data-testid=merchant-agreement-version-label]").TextContent);
        Assert.Contains("/inventory/acuerdo-aceptado", cut.Markup);
        Assert.Contains("Ver el texto que aceptaste", cut.Markup);
    }

    [Fact]
    public void MerchantAgreementSection_UnparseableVersion_ShowsHonestFallback_NotNoneCopy()
    {
        _stores.Setup(s => s.GetAgreementAcceptanceAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MerchantAgreementAcceptanceStatusDto
            {
                CurrentTermsVersion = "draft-only",
                AcceptedTermsVersion = "draft-only",
                TermsAcceptedAtUtc = DateTimeOffset.Parse("2026-11-01T15:00:00Z"),
                TermsCurrent = true,
                DpaCurrent = true,
                AllCurrent = true,
            });
        RegisterSettingsService(ConfiguredSettings());

        var cut = Render<StoreSettings>();
        cut.WaitForAssertion(() => Assert.Contains("merchant-agreement-version-unparseable", cut.Markup));
        Assert.Contains("Tenemos un Acuerdo aceptado registrado", cut.Markup);
        Assert.DoesNotContain("Todavía no hay un Acuerdo aceptado", cut.Markup);
        Assert.Contains("/inventory/acuerdo-aceptado", cut.Markup);
    }

}
