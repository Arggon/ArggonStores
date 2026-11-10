using System.Text.RegularExpressions;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Components.Billing;
using ArggonStores.Web.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Pages;

/// <summary>
/// task-974-receptor-doc-required on Mi suscripción: trial → paid 2-step lock (AC-3, AC-15, AC-20,
/// AC-22), fail-closed callout (AC-12) and the API-driven copy switch (AC-24).
/// </summary>
public class SubscriptionReceptorStepTest : BunitContext
{
    private readonly Mock<ISubscriptionBillingClient> _billing = new();
    private readonly Mock<IStoreAccessState> _access = new();
    private readonly FakeReceptorBillingClient _api;

    public SubscriptionReceptorStepTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _access.SetupGet(a => a.Loaded).Returns(true);
        _access.SetupGet(a => a.SubscriptionsEnabled).Returns(true);
        _access.SetupGet(a => a.CanUseBilling).Returns(true);
        _access.Setup(a => a.EnsureLoadedAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Services.AddSingleton(_billing.Object);
        Services.AddSingleton(_access.Object);
        _api = Services.AddReceptorBillingFakes();
        _billing.Setup(b => b.GetPublishedCatalogAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublicBillingCatalogDto { SubscriptionsEnabled = true, Plans = Array.Empty<SubscriptionPlanDto>() });
        _billing.Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSubscriptionDto
            {
                StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
                Status = "Trial",
                PlanCode = "B0",
                PlanDisplayName = "Emprendedor",
                PlanAmountArs = 19999m,
                TrialStartedAt = DateTime.UtcNow.AddDays(-5),
                TrialEndsAt = DateTime.UtcNow.AddDays(25),
            });
    }

    private IRenderedComponent<Subscription> RenderPage()
    {
        var cut = Render<Subscription>();
        cut.WaitForAssertion(() => Assert.Contains("Estado de la suscripción", cut.Markup));
        return cut;
    }

    private static void FillDni(IRenderedComponent<Subscription> cut)
    {
        cut.Find("#receptor-doc-nro").Input("12345678");
        cut.Find("#receptor-name").Input("Ana Pérez");
        cut.Find("#receptor-billing form").Submit();
    }

    [Fact]
    public void AC15_Incomplete_PaymentCtaAriaDisabled_ThenUnlockedAfterSave()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile());
        var cut = RenderPage();

        var cta = cut.Find("[data-testid=subscription-payment-cta]");
        Assert.Equal("true", cta.GetAttribute("aria-disabled"));
        Assert.Null(cta.GetAttribute("href"));
        Assert.False(cta.HasAttribute("disabled"));
        Assert.Equal(ReceptorCopy.StepLocked, cut.Find("#" + cta.GetAttribute("aria-describedby")).TextContent.Trim());
        Assert.Contains(ReceptorCopy.Step1, cut.Find("[data-testid=receptor-stepper]").TextContent);
        Assert.Contains(ReceptorCopy.Step2, cut.Find("[data-testid=receptor-stepper]").TextContent);
        // SPEC §2 A: incomplete → section above "Estado de la suscripción".
        Assert.True(cut.Markup.IndexOf("receptor-billing-h", StringComparison.Ordinal) < cut.Markup.IndexOf("sub-status", StringComparison.Ordinal));

        FillDni(cut);

        cut.WaitForAssertion(() => Assert.Equal("/inventory/store-settings", cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("href")));
        Assert.Null(cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("aria-disabled"));
        var unlocked = cut.Find("[data-testid=receptor-step-unlocked]");
        Assert.Equal("status", unlocked.GetAttribute("role"));
        Assert.Equal(ReceptorCopy.StepUnlocked, unlocked.TextContent.Trim());
    }

    [Fact]
    public void Complete_PaymentUnlocked_NoStepper_SectionBelowStatus()
    {
        var cut = RenderPage();
        Assert.Equal("/inventory/store-settings", cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid=receptor-stepper]"));
        Assert.True(cut.Markup.IndexOf("receptor-billing-h", StringComparison.Ordinal) > cut.Markup.IndexOf("sub-status", StringComparison.Ordinal));
    }

    [Fact]
    public void AC3_Prefilled_PaymentStillLocked()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile(
            new ReceptorPrefillDto { Condition = "Monotributo", DocNro = "20123456786", Name = "Kiosco SA" }));
        var cut = RenderPage();
        Assert.Equal("prefilled", cut.Find("[data-testid=receptor-billing]").GetAttribute("data-state"));
        Assert.Equal("true", cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("aria-disabled"));
    }

    [Fact]
    public void AC20_OptionsFailed_PaymentStaysLocked()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile());
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Failed(ReceptorLoadStatus.Error);
        var cut = RenderPage();
        Assert.NotNull(cut.Find("[data-testid=receptor-options-error]"));
        Assert.Equal("true", cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("aria-disabled"));
    }

    [Fact]
    public void ProfileLoadError_PaymentLocked_FailClosed()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Failed(ReceptorLoadStatus.Error);
        var cut = RenderPage();
        Assert.NotNull(cut.Find("[data-testid=receptor-load-error]"));
        Assert.Equal("true", cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("aria-disabled"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AC12_AC24_FailedClosed_CopySwitchesOnApiFieldOnly(bool requeueEnabled)
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile(failure: true, requeue: requeueEnabled));
        var cut = RenderPage();

        var callout = cut.Find("[data-testid=receptor-failed-closed]");
        Assert.Equal("alert", callout.GetAttribute("role"));
        Assert.Contains(ReceptorCopy.FailedTitle, callout.TextContent);
        Assert.Contains(requeueEnabled ? ReceptorCopy.FailedBody : ReceptorCopy.FailedBodyAlt, callout.TextContent);
        AssertNoCodesOrPromises(VisibleText(callout));
        Assert.True(cut.Markup.IndexOf("receptor-failed-closed", StringComparison.Ordinal) < cut.Markup.IndexOf("sub-status", StringComparison.Ordinal));

        cut.Find("[data-testid=receptor-failed-cta]").Click();
        cut.WaitForAssertion(() => Assert.Contains(JSInterop.Invocations, i => i.Identifier.EndsWith("focus", StringComparison.OrdinalIgnoreCase)));

        FillDni(cut);

        cut.WaitForAssertion(() => Assert.Equal("status", cut.Find("[data-testid=receptor-failed-closed]").GetAttribute("role")));
        var after = cut.Find("[data-testid=receptor-failed-closed]");
        Assert.Contains(requeueEnabled ? ReceptorCopy.SavedAfterFailure : ReceptorCopy.SavedAfterFailureAlt, after.TextContent);
        AssertNoCodesOrPromises(VisibleText(after));
        Assert.DoesNotContain("Reintentar", after.TextContent);
        Assert.Empty(after.QuerySelectorAll("button"));
    }

    [Fact]
    public void AC24_FieldMissing_TreatedAsFalse()
    {
        // ReceptorRequeueEnabled absent in JSON deserializes to false → -alt copy.
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile(failure: true));
        var cut = RenderPage();
        Assert.Contains(ReceptorCopy.FailedBodyAlt, cut.Find("[data-testid=receptor-failed-closed]").TextContent);
    }

    [Fact]
    public void AC22_SavedKeyNoLongerOffered_PaymentLocked()
    {
        _api.Profile = () =>
        {
            var p = FakeReceptorBillingClient.CompleteProfile();
            p.Condition = "Exento";
            p.IsComplete = false;
            return ReceptorLoad<ReceptorProfileDto>.Ok(p);
        };
        _api.Options = () =>
        {
            var o = FakeReceptorBillingClient.FourOptions();
            o.Options.RemoveAll(x => x.Key == "Exento");
            return ReceptorLoad<ReceptorConditionOptionsDto>.Ok(o);
        };
        var cut = RenderPage();
        Assert.Contains(ReceptorCopy.ConditionNoLongerOffered, cut.Markup);
        Assert.Equal("true", cut.Find("[data-testid=subscription-payment-cta]").GetAttribute("aria-disabled"));
    }

    private void SetStatus(string status)
    {
        _billing.Setup(b => b.GetStoreSubscriptionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StoreSubscriptionDto
            {
                StoreId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee"),
                Status = status,
                PlanCode = "B0",
                PlanDisplayName = "Emprendedor",
                PlanAmountArs = 19999m,
                TrialStartedAt = DateTime.UtcNow.AddDays(-5),
                TrialEndsAt = DateTime.UtcNow.AddDays(25),
            });
    }

    [Fact]
    public void AC12_CompleteSave_OutOfWindowInvoice_NoFailClosedCallout()
    {
        // Designer N1: after a complete save, only OUTSIDE_CBTEFCH_WINDOW hooks remain
        // and HasPendingReceptorFailure is false, so the fail-closed callout must not show.
        SetStatus("Active");
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(
            FakeReceptorBillingClient.CompleteProfile(failure: false, requeue: true));
        var cut = RenderPage();
        Assert.Empty(cut.FindAll("[data-testid=receptor-failed-closed]"));
    }

    [Theory]
    [InlineData("Trial")]
    [InlineData("AwaitingPaymentMethod")]
    public void PaymentLock_Incomplete_LocksTrialAndAwaitingPaymentMethod(string status)
    {
        SetStatus(status);
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile());
        var cut = RenderPage();

        var cta = cut.Find("[data-testid=subscription-payment-cta]");
        Assert.Equal("true", cta.GetAttribute("aria-disabled"));
        Assert.Null(cta.GetAttribute("href"));
        Assert.NotEmpty(cut.FindAll("[data-testid=receptor-stepper]"));
        Assert.Contains(ReceptorCopy.Step1, cut.Find("[data-testid=receptor-stepper]").TextContent);
    }

    [Theory]
    [InlineData("Active")]
    [InlineData("PastDue")]
    [InlineData("ReadOnly")]
    [InlineData("Suspended")]
    [InlineData("Cancelled")]
    public void PaymentLock_Incomplete_DoesNotLockActivePastDueReadOnlySuspendedOrCancelled(string status)
    {
        SetStatus(status);
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile());
        var cut = RenderPage();

        Assert.Empty(cut.FindAll("[data-testid=receptor-stepper]"));
        var ctas = cut.FindAll("[data-testid=subscription-payment-cta]");
        foreach (var cta in ctas)
        {
            Assert.Null(cta.GetAttribute("aria-disabled"));
            Assert.Equal("/inventory/store-settings", cta.GetAttribute("href"));
        }
    }

    [Fact]
    public void PaymentLock_CompleteProfile_UnlocksTrial()
    {
        SetStatus("Trial");
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.CompleteProfile());
        var cut = RenderPage();

        var cta = cut.Find("[data-testid=subscription-payment-cta]");
        Assert.Equal("/inventory/store-settings", cta.GetAttribute("href"));
        Assert.Null(cta.GetAttribute("aria-disabled"));
        Assert.Empty(cut.FindAll("[data-testid=receptor-stepper]"));
    }

    [Fact]
    public void AC14_CanMutateCatalogFalse_CanUseBillingTrue_SectionEditable()
    {
        _access.SetupGet(a => a.CanMutateCatalog).Returns(false);
        _access.SetupGet(a => a.CanUseBilling).Returns(true);
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile());
        var cut = RenderPage();
        Assert.NotEmpty(cut.FindAll("[data-testid=receptor-save]"));
        Assert.Empty(cut.FindAll("[data-testid=receptor-readonly-note]"));
    }

    [Fact]
    public void AC17_ManagerWithoutCanUseBilling_ReadOnlyNoSave()
    {
        _access.SetupGet(a => a.CanUseBilling).Returns(false);
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.CompleteProfile());
        var cut = RenderPage();
        Assert.Empty(cut.FindAll("[data-testid=receptor-save]"));
        Assert.Empty(cut.FindAll("[data-testid=receptor-edit]"));
        Assert.Equal(ReceptorCopy.ReadOnlyNote, cut.Find("[data-testid=receptor-readonly-note]").TextContent.Trim());
    }

    /// <summary>Text a reader hears: aria-hidden icon ligatures are excluded.</summary>
    private static string VisibleText(AngleSharp.Dom.IElement element)
    {
        var clone = (AngleSharp.Dom.IElement)element.Clone(deep: true);
        foreach (var hidden in clone.QuerySelectorAll("[aria-hidden=true]").ToList())
            hidden.Remove();
        return clone.TextContent;
    }

    private static void AssertNoCodesOrPromises(string text)
    {
        Assert.DoesNotContain("RECEIVER", text);
        Assert.DoesNotContain("CUIT_MISSING", text);
        Assert.DoesNotContain("_", text);
        Assert.DoesNotContain("!", text);
        Assert.DoesNotMatch(@"\b\d{3,}\b", text);
        Assert.DoesNotContain("la emitimos", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("vamos a emitir", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\d{1,2}/\d{1,2}", text);
    }
}

/// <summary>AC-16 copy hygiene + AC-2 / AC-24 source grep (task-974-receptor-doc-required).</summary>
public class ReceptorCopyHygieneTest
{
    private static readonly string[] KnownConditionKeys = ["Monotributo", "ResponsableInscripto", "Exento", "ConsumidorFinal"];
    private static readonly string[] KnownConditionLabels = ["Responsable Monotributo", "IVA Responsable Inscripto", "IVA Sujeto Exento", "Consumidor final", "No Responsable"];

    [Fact]
    public void AC16_EveryCopyString_IsClean()
    {
        foreach (var copy in ReceptorCopy.All)
        {
            Assert.DoesNotContain("!", copy);
            Assert.DoesNotContain("¡", copy);
            Assert.DoesNotMatch(@"#\d", copy);
            Assert.DoesNotContain("task-", copy);
            Assert.DoesNotContain("TODO", copy);
            Assert.DoesNotMatch(@"(^|\s)/[a-z]", copy);
            Assert.DoesNotMatch(@"\b\d{2,4}[- ]?\d{4}[- ]?\d{4}\b", copy);
            Assert.DoesNotContain("la emitimos", copy, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("vamos a emitir", copy, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void AC2_AC24_WebSource_HasNoConditionListLabelsIdsOrCopySwitch()
    {
        var web = Path.Combine(RepoRoot(), "src", "blazor", "ArggonStores.Web");
        var files = new[]
        {
            Path.Combine(web, "Components", "Billing", "ReceptorBillingSection.razor"),
            Path.Combine(web, "Components", "Billing", "ReceptorCopy.cs"),
            Path.Combine(web, "Pages", "Subscription.razor"),
            Path.Combine(web, "Layouts", "ManagerLayout.razor"),
            Path.Combine(web, "Services", "ReceptorBillingClient.cs"),
            Path.Combine(web, "Services", "ReceptorBillingState.cs"),
            Path.Combine(web, "Services", "Abstractions", "IReceptorBillingClient.cs"),
            Path.Combine(web, "Services", "Abstractions", "IReceptorBillingState.cs"),
        };
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var key in KnownConditionKeys)
                Assert.DoesNotMatch(new Regex($"\"{key}\""), text);
            foreach (var label in KnownConditionLabels)
                Assert.DoesNotContain(label, text, StringComparison.Ordinal);
            Assert.DoesNotMatch(new Regex(@"CondicionIvaReceptorId|condicionIvaReceptorId", RegexOptions.IgnoreCase), text);
            Assert.DoesNotMatch(new Regex(@"#if\b"), text);
            Assert.DoesNotMatch(new Regex(@"RequeueEnabled\s*=\s*(true|false)"), text);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArggonStores.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
