using System.Globalization;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class CloseShiftScreenTest : BunitContext
{
    private static readonly TimeZoneInfo BuenosAires =
        TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    private const string FormattedOpenedAtBuenosAires = "00:00";
    private static readonly DateTime OpenedAtUtc =
        new(2026, 8, 1, 3, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IQueryCacheService> _cache = new();
    private readonly Mock<IApiClient> _api = new();
    private readonly Mock<IDateTimeZoneService> _dateTimeZoneService = new();
    private readonly Mock<IKeyboardShortcutService> _shortcuts = new();
    private readonly Guid _storeId = Guid.NewGuid();

    private KeyBinding? _registeredBinding;
    private int _registeredPriority;
    private Func<KeyboardEventArgs, Task>? _registeredHandler;
    private Func<bool>? _canExecute;

    public CloseShiftScreenTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var authState = new Mock<IAuthState>();
        authState.SetupGet(a => a.StoreId).Returns(_storeId.ToString());
        Services.AddSingleton(authState.Object);
        Services.AddSingleton(_dateTimeZoneService.Object);

        _shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .Callback<KeyBinding, Func<KeyboardEventArgs, Task>, int, Func<bool>>(
                (binding, handler, priority, canExecute) =>
                {
                    _registeredBinding = binding;
                    _registeredHandler = handler;
                    _registeredPriority = priority;
                    _canExecute = canExecute;
                })
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(_shortcuts.Object);

        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BuenosAires);
        _dateTimeZoneService
            .Setup(s => s.Format(It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<TimeZoneInfo>()))
            .Returns<DateTimeOffset, string?, TimeZoneInfo?>((utc, format, zone) =>
                (zone is null ? utc : TimeZoneInfo.ConvertTime(utc, zone))
                    .ToString(format ?? DateTimeFormats.TimeOnly, CultureInfo.InvariantCulture));

        _cache
            .Setup(c => c.GetOrFetchAsync(
                It.IsAny<string>(),
                It.IsAny<Func<Task<CashShiftResponse>>>(),
                It.IsAny<QueryOptions?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QueryResult<CashShiftResponse>(
                new CashShiftResponse
                {
                    CashierName = "cajero",
                    Status = "Open",
                    OpenedAt = OpenedAtUtc,
                    ExpectedBalance = 100m,
                },
                false, false, null, false));
        Services.AddSingleton<ICashShiftService>(new CashShiftService(_api.Object, _cache.Object));
        Services.AddSingleton<IShiftActionService, ShiftActionService>();
    }

    private async Task<IRenderedComponent<CloseShiftScreen>> RenderAndShowAsync()
    {
        var cut = Render<CloseShiftScreen>();
        await cut.InvokeAsync(() => cut.Instance.Show());
        return cut;
    }

    [Fact]
    public async Task Show_ResolvesTargetZone_WithCurrentStoreId()
    {
        await RenderAndShowAsync();

        _dateTimeZoneService.Verify(
            s => s.GetTargetZoneAsync(_storeId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ShiftHeader_RendersConvertedFormattedOpenedAt_NotRawUtc()
    {
        var cut = await RenderAndShowAsync();

        cut.WaitForAssertion(() => Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        Assert.DoesNotContain("+00:00", cut.Markup);
    }

    [Fact]
    public async Task Show_FormatsWithTimeOnlyPattern_WithResolvedZone()
    {
        var cut = await RenderAndShowAsync();

        cut.WaitForAssertion(() => Assert.Contains(FormattedOpenedAtBuenosAires, cut.Markup));

        _dateTimeZoneService.Verify(
            s => s.Format(
                It.Is<DateTimeOffset>(dto => dto.Offset == TimeSpan.Zero && dto.Hour == 3),
                DateTimeFormats.TimeOnly,
                BuenosAires),
            Times.Once);
    }

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", "00:00")]
    [InlineData("UTC", "03:00")]
    public async Task Renders_OpenedAtInResolvedZone(string zoneId, string expected)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        _dateTimeZoneService
            .Setup(s => s.GetTargetZoneAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(zone);

        var cut = await RenderAndShowAsync();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup));
    }

    [Fact]
    public void Registers_EscapeHandler_AtPriority100()
    {
        Render<CloseShiftScreen>();

        Assert.Equal("Escape", _registeredBinding!.Key);
        Assert.Equal(100, _registeredPriority);
        // Hidden screen must not steal Escape from other surfaces.
        Assert.False(_canExecute!());
    }

    [Fact]
    public async Task Escape_ClosesVisibleScreen()
    {
        var cut = await RenderAndShowAsync();
        cut.WaitForAssertion(() => Assert.Contains("Cierre de turno", cut.Markup));
        Assert.True(_canExecute!());

        await cut.InvokeAsync(
            () => _registeredHandler!(new KeyboardEventArgs { Key = "Escape" }));

        Assert.DoesNotContain("Cierre de turno", cut.Markup);
        Assert.False(_canExecute());
    }

    // --- Dialog semantics (direct-drive of js/modalDialog.js) ------------------
    // task-adopt-modal-dialog-in-remaining-overlays: while visible the close-shift
    // takeover blocks the POS behind it, so it follows the ARIA APG dialog pattern
    // through the shared js/modalDialog.js activate/deactivate protocol
    // (ManagerLayout drawer precedent, PR #564). Escape is NOT part of this
    // protocol: the registry binding pinned above (spec keyboard-navigation-060)
    // stays the single Escape path — no dotNetRef, no duplicate document-level
    // key listener. The declared-balance input focus still wins after activation,
    // like a hosted form's primary input.

    [Fact]
    public async Task Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = await RenderAndShowAsync();
        cut.WaitForAssertion(() => Assert.Contains("Cierre de turno", cut.Markup));

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Equal("-1", dialog.GetAttribute("tabindex"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Cierre de turno", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public async Task Shown_ActivatesProtocol_ReleasingOnClose()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = await RenderAndShowAsync();
        cut.WaitForAssertion(() => Assert.Contains("Cierre de turno", cut.Markup));
        cut.WaitForAssertion(() => module.VerifyInvoke("activateDialog", 1));
        JSInterop.VerifyNotInvoke("deactivateDialog");

        await cut.InvokeAsync(
            () => _registeredHandler!(new KeyboardEventArgs { Key = "Escape" }));

        cut.WaitForAssertion(() => module.VerifyInvoke("deactivateDialog", 1));
        Assert.DoesNotContain("Cierre de turno", cut.Markup);
    }

    [Fact]
    public async Task DeclaredBalance_AmbiguousCommaDecimal_IsRejectedVisibly_NoServiceCall()
    {
        var cut = await RenderAndShowAsync();
        cut.WaitForAssertion(() => cut.Find("input[type='number']"));

        // "1,5" is not a canonical number-input value; an invariant parse with
        // NumberStyles.Number would close the shift with a 15 balance. The unified
        // invalid-input feedback contract (spec invalid-input-feedback-144): the
        // raw text stays in the field, the inline role="alert" explains the
        // rejection, the input is flagged and linked via aria-describedby, and the
        // end-shift POST never fires.
        cut.Find("input[type='number']").Input("1,5");
        cut.FindAll("button").First(b => b.TextContent.Contains("Confirmar cierre")).Click();

        _api.Verify(
            c => c.PostAsync<CashShiftResponse>("/api/cash/end-shift", It.IsAny<object>(), It.IsAny<CancellationToken>()),
            Times.Never);

        var input = cut.Find("input[type='number']");
        Assert.Equal("1,5", input.GetAttribute("value"));
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        var error = cut.Find("[data-testid='declared-balance-error']");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Contains("monto válido", error.TextContent);
        Assert.Equal(input.GetAttribute("aria-describedby"), error.GetAttribute("id"));
    }
}
