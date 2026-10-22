using System.Text.Json;
using ArggonStores.Shared.Sales;
using ArggonStores.Web.Components;
using ArggonStores.Web.Services.Abstractions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ArggonStores.Web.Tests.Components;

/// <summary>
/// bUnit tests for <see cref="CheckoutCardPayment"/> (openspec
/// checkout-facade-and-card-payment-extraction, pos-checkout-payment delta):
/// the component processes card payments through ICheckoutFacade, owns the
/// MercadoPagoInterop.resolveSubmit JS call, and reports outcomes to the
/// checkout page via callbacks.
/// </summary>
public class CheckoutCardPaymentTest : BunitContext
{
    private readonly Mock<ICheckoutFacade> _facade = new();
    private readonly Mock<IPaymentPreferenceService> _paymentPreferences = new();
    private readonly List<CheckoutCardPayment.CardPaymentOutcome> _successes = new();
    private readonly List<string> _failures = new();
    private readonly List<string> _brickErrors = new();

    public CheckoutCardPaymentTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var shortcuts = new Mock<IKeyboardShortcutService>();
        shortcuts
            .Setup(s => s.RegisterAsync(
                It.IsAny<KeyBinding>(),
                It.IsAny<Func<KeyboardEventArgs, Task>>(),
                It.IsAny<int>(),
                It.IsAny<Func<bool>>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());
        Services.AddSingleton(shortcuts.Object);
        Services.AddSingleton(_facade.Object);
        Services.AddSingleton(_paymentPreferences.Object);
    }

    private IRenderedComponent<CheckoutCardPayment> RenderCut() => Render<CheckoutCardPayment>(p => p
        .Add(c => c.Show, true)
        .Add(c => c.Amount, 100m)
        .Add(c => c.OnSuccess, e => { _successes.Add(e); })
        .Add(c => c.OnFailure, e => { _failures.Add(e); })
        .Add(c => c.OnBrickError, e => { _brickErrors.Add(e); }));

    private static JsonElement FormData(object value)
        => JsonSerializer.SerializeToElement(value);

    private Task Submit(IRenderedComponent<CheckoutCardPayment> cut, object formData)
    {
        var brick = cut.FindComponent<MercadoPagoPaymentBrick>();
        return cut.InvokeAsync(() => brick.Instance.OnPaymentSubmit.InvokeAsync(
            new MercadoPagoPaymentBrick.PaymentSubmitResult
            {
                FormData = FormData(formData),
                Success = true
            }));
    }

    [Fact]
    public async Task SuccessfulPayment_InvokesOnSuccess_AndResolvesSubmitTrue()
    {
        var sale = new SaleResponse { Id = Guid.NewGuid(), ReceiptNumber = "0001-000124" };
        _facade
            .Setup(f => f.ProcessCardPaymentAsync(It.IsAny<CardPaymentInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CardPaymentResult { Success = true, ShouldResolveSubmit = true, Sale = sale, ReceiptNumber = "0001-000124" });

        var cut = RenderCut();
        await Submit(cut, new { token = "tok", payment_method_id = "visa", installments = 1 });

        var input = _facade.Invocations
            .Select(i => i.Arguments[0])
            .Cast<CardPaymentInput>()
            .Single();
        Assert.Equal("tok", input.Token);
        Assert.Equal("visa", input.PaymentMethodId);

        var outcome = Assert.Single(_successes);
        Assert.Same(sale, outcome.Sale);
        Assert.Equal("0001-000124", outcome.ReceiptNumber);

        var invocation = JSInterop.VerifyInvoke("MercadoPagoInterop.resolveSubmit");
        Assert.True((bool)invocation.Arguments[0]!);
    }

    [Fact]
    public async Task DeclinedPayment_InvokesOnFailure_AndResolvesSubmitFalse()
    {
        _facade
            .Setup(f => f.ProcessCardPaymentAsync(It.IsAny<CardPaymentInput>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CardPaymentResult { Success = false, ShouldResolveSubmit = false, ErrorMessage = "declined" });

        var cut = RenderCut();
        await Submit(cut, new { token = "tok" });

        Assert.Equal("declined", Assert.Single(_failures));
        Assert.Empty(_successes);
        // The brick's submit promise must always be released on failure,
        // regardless of the facade's ShouldResolveSubmit flag.
        var invocation = JSInterop.VerifyInvoke("MercadoPagoInterop.resolveSubmit");
        Assert.False((bool)invocation.Arguments[0]!);
    }

    [Fact]
    public async Task FacadeException_InvokesOnFailure_AndResolvesSubmitFalse()
    {
        _facade
            .Setup(f => f.ProcessCardPaymentAsync(It.IsAny<CardPaymentInput>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("network down"));

        var cut = RenderCut();
        await Submit(cut, new { token = "tok" });

        Assert.Equal("network down", Assert.Single(_failures));
        Assert.Empty(_successes);
        var invocation = JSInterop.VerifyInvoke("MercadoPagoInterop.resolveSubmit");
        Assert.False((bool)invocation.Arguments[0]!);
    }

    [Fact]
    public void BrickError_SurfacesThroughOnBrickError()
    {
        var cut = RenderCut();
        var brick = cut.FindComponent<MercadoPagoPaymentBrick>();

        cut.InvokeAsync(() => brick.Instance.OnError.InvokeAsync("sdk error"));

        Assert.Equal("sdk error", Assert.Single(_brickErrors));
    }

    [Fact]
    public async Task CheckAvailabilityAsync_ReflectsStoreConfig()
    {
        _paymentPreferences
            .Setup(s => s.GetMercadoPagoConfigAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ArggonStores.Shared.Payment.MercadoPagoConfig { Enabled = true, PublicKey = "k" });
        var cut = Render<CheckoutCardPayment>(p => p.Add(c => c.Show, false).Add(c => c.Amount, 10m));

        Assert.True(await cut.Instance.CheckAvailabilityAsync());

        _paymentPreferences
            .Setup(s => s.GetMercadoPagoConfigAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("offline"));
        Assert.False(await cut.Instance.CheckAvailabilityAsync());
    }

    // --- Dialog semantics (composition of UI/ModalDialog) ---------------------
    // The full ARIA APG contract (trap, focus move-in/restore, scroll lock,
    // document-level Escape) lives in ModalDialogTest; these pin the composition.
    // The backdrop is deliberately NOT dismissable (a payment in progress — same
    // documented exception as CheckoutPaymentModal), so there is no backdrop test.

    [Fact]
    public void Shown_RendersDialogSemantics_NamedByTheHeading()
    {
        var cut = RenderCut();

        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        var labelledBy = dialog.GetAttribute("aria-labelledby");
        Assert.False(string.IsNullOrEmpty(labelledBy));
        Assert.Equal("Pago con tarjeta", cut.Find($"#{labelledBy}").TextContent.Trim());
    }

    [Fact]
    public void Shown_ActivatesTrapAndScrollLock_ReleasingOnHide()
    {
        var module = JSInterop.SetupModule("./js/modalDialog.js");

        var cut = RenderCut();

        module.VerifyInvoke("activateDialog");
        JSInterop.VerifyNotInvoke("deactivateDialog");

        cut.Render(p => p.Add(c => c.Show, false));

        module.VerifyInvoke("deactivateDialog");
    }

    [Fact]
    public async Task Escape_FromDocumentListener_Cancels()
    {
        var cancels = 0;
        var cut = Render<CheckoutCardPayment>(p => p
            .Add(c => c.Show, true)
            .Add(c => c.Amount, 100m)
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => cancels++)));

        await cut.InvokeAsync(() =>
            cut.FindComponent<ArggonStores.Web.Components.UI.ModalDialog>().Instance.OnEscape());

        Assert.Equal(1, cancels);
    }
}
