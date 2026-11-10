using AngleSharp.Dom;
using ArggonStores.Shared.Billing;
using ArggonStores.Web.Components.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components.Billing;

/// <summary>
/// task-974-receptor-doc-required — "Datos para tu factura" (Designer SPEC rev 3 AC-1…AC-11,
/// AC-14, AC-19…AC-23). Fixture condition keys/labels are test data; the section renders only
/// what the API double returns.
/// </summary>
public class ReceptorBillingSectionTest : BunitContext
{
    private readonly FakeReceptorBillingClient _api;

    public ReceptorBillingSectionTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        _api = Services.AddReceptorBillingFakes();
    }

    private IRenderedComponent<ReceptorBillingSection> RenderSection(bool canEdit = true) =>
        Render<ReceptorBillingSection>(p => p.Add(s => s.CanEdit, canEdit));

    private static string State(IRenderedComponent<ReceptorBillingSection> cut) =>
        cut.Find("[data-testid=receptor-billing]").GetAttribute("data-state")!;

    private static IElement CheckedRadio(IRenderedComponent<ReceptorBillingSection> cut) =>
        cut.FindAll("[data-testid=receptor-condition-option]").Single(r => r.HasAttribute("checked"));

    private static string DocLabel(IRenderedComponent<ReceptorBillingSection> cut) =>
        cut.Find("label[for=receptor-doc-nro]").TextContent.Replace("*", "").Trim();

    private string? LastFocusedRefId()
    {
        var invocations = JSInterop.Invocations.Where(i => i.Identifier.EndsWith("focus", StringComparison.OrdinalIgnoreCase)).ToList();
        if (invocations.Count == 0)
            return null;
        return invocations[^1].Arguments[0] is ElementReference er ? er.Id : null;
    }

    private static string RefId(IElement element) =>
        element.Attributes.FirstOrDefault(a => a.Name.StartsWith("blazor:elementreference", StringComparison.OrdinalIgnoreCase))?.Value
        ?? throw new InvalidOperationException(element.OuterHtml);

    private static ReceptorProfileDto Mutate(ReceptorProfileDto profile, Action<ReceptorProfileDto> change)
    {
        change(profile);
        return profile;
    }

    private void Empty(ReceptorPrefillDto? prefill = null) =>
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.EmptyProfile(prefill));

    [Fact]
    public void AC1_Empty_DefaultConsumidorFinal_DniLabel_NumberEmpty()
    {
        Empty();
        var cut = RenderSection();

        Assert.Equal("empty", State(cut));
        Assert.Equal(ReceptorCopy.Empty, cut.Find("[data-testid=receptor-empty] p").TextContent.Trim());
        Assert.Equal("ConsumidorFinal", CheckedRadio(cut).GetAttribute("value"));
        Assert.Equal("DNI", DocLabel(cut));
        Assert.Equal("", cut.Find("#receptor-doc-nro").GetAttribute("value") ?? "");
    }

    [Fact]
    public void AC2_DefaultAndOptionsAreDataDriven()
    {
        Empty();
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(new ReceptorConditionOptionsDto
        {
            Options =
            [
                new ReceptorConditionOptionDto { Key = "ZetaKey", Label = "Etiqueta zeta", DocTipoLabel = "DNI" },
                new ReceptorConditionOptionDto { Key = "AlfaKey", Label = "Etiqueta alfa", DocTipoLabel = "CUIT" },
                new ReceptorConditionOptionDto { Key = "MedioKey", Label = "Etiqueta media", DocTipoLabel = "CUIT" },
            ],
            DefaultCondition = "AlfaKey",
            Dni = new ReceptorDniRulesDto { MinDigits = 7, MaxDigits = 8 },
        });
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(Mutate(FakeReceptorBillingClient.EmptyProfile(), p => { p.DefaultCondition = "AlfaKey"; }));

        var cut = RenderSection();

        var radios = cut.FindAll("[data-testid=receptor-condition-option]");
        Assert.Equal(["ZetaKey", "AlfaKey", "MedioKey"], radios.Select(r => r.GetAttribute("value")));
        var labels = cut.FindAll("[data-testid=receptor-condition-group] label").Select(l => l.TextContent).ToList();
        Assert.Contains(labels, l => l.Contains("Etiqueta zeta"));
        Assert.Contains(labels, l => l.Contains("Etiqueta media"));
        Assert.Equal("AlfaKey", CheckedRadio(cut).GetAttribute("value"));
        Assert.Equal("CUIT", DocLabel(cut));
    }

    [Fact]
    public void AC2_DefaultMonotributo_ChecksCuit()
    {
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(FakeReceptorBillingClient.FourOptions(defaultCondition: "Monotributo"));
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(Mutate(FakeReceptorBillingClient.EmptyProfile(), p => { p.DefaultCondition = "Monotributo"; }));
        var cut = RenderSection();
        Assert.Equal("Monotributo", CheckedRadio(cut).GetAttribute("value"));
        Assert.Equal("CUIT", DocLabel(cut));
    }

    [Fact]
    public void AC3_Prefill_FromTicketData_NotComplete()
    {
        Empty(new ReceptorPrefillDto { Condition = "Monotributo", DocNro = "20123456786", Name = "Kiosco SA" });
        var cut = RenderSection();

        Assert.Equal("prefilled", State(cut));
        Assert.Equal(ReceptorCopy.Prefilled, cut.Find("[data-testid=receptor-prefilled-note] p").TextContent.Trim());
        Assert.Equal("20-12345678-6", cut.Find("#receptor-doc-nro").GetAttribute("value"));
        Assert.Equal("Kiosco SA", cut.Find("#receptor-name").GetAttribute("value"));
        Assert.False(Services.GetRequiredService<IReceptorBillingState>().IsComplete);
    }

    [Fact]
    public void AC4_SwitchingDocGroup_ClearsNumber_AndAnnounces()
    {
        Empty(new ReceptorPrefillDto { Condition = "Monotributo", DocNro = "20123456786", Name = "Kiosco SA" });
        var cut = RenderSection();

        cut.Find("#receptor-condition-ConsumidorFinal").Change(true);

        Assert.Equal("", cut.Find("#receptor-doc-nro").GetAttribute("value") ?? "");
        Assert.Equal("DNI", DocLabel(cut));
        Assert.Equal(ReceptorCopy.DocTypeSwitched("DNI"), cut.Find("[data-testid=receptor-doc-type-announce]").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=receptor-billing] select"));
        Assert.Null(cut.Find("[data-testid=receptor-doc-type]").GetAttribute("aria-live"));
        Assert.Equal("polite", cut.Find("[data-testid=receptor-doc-type-announce]").GetAttribute("aria-live"));
    }

    [Fact]
    public void AC5_InvalidCuitCheckDigit_ErrorFocusNoPut_ValidCuitPostsBareDigits()
    {
        Empty();
        var cut = RenderSection();
        var inputRef = RefId(cut.Find("#receptor-doc-nro"));
        cut.Find("#receptor-condition-Monotributo").Change(true);
        cut.Find("#receptor-doc-nro").Input("20-12345678-0");
        cut.Find("#receptor-name").Input("Kiosco SA");

        cut.Find("form").Submit();

        var input = cut.Find("#receptor-doc-nro");
        Assert.Contains(ReceptorCopy.CuitInvalid, cut.Markup);
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        var errorId = cut.FindAll("span[role=alert]").Single(e => e.TextContent == ReceptorCopy.CuitInvalid).Id!;
        Assert.Contains(errorId, input.GetAttribute("aria-describedby")!);
        Assert.Contains("receptor-doc-nro-help", input.GetAttribute("aria-describedby")!);
        Assert.Equal(inputRef, LastFocusedRefId());
        Assert.Empty(_api.Saves);

        cut.Find("#receptor-doc-nro").Input("20-12345678-6");
        cut.Find("form").Submit();
        Assert.Equal("20123456786", Assert.Single(_api.Saves).DocNro);
        Assert.Equal("Monotributo", _api.Saves[0].Condition);
    }

    [Fact]
    public void AC6_Dni_ConfigurableBounds()
    {
        Empty();
        var cut = RenderSection();
        cut.Find("#receptor-doc-nro").Input("123456");
        cut.Find("#receptor-name").Input("Ana Pérez");
        cut.Find("form").Submit();
        Assert.Contains("El DNI debe tener entre 7 y 8 números.", cut.Markup);
        Assert.Empty(_api.Saves);

        cut.Find("#receptor-doc-nro").Input("12.345.678");
        cut.Find("form").Submit();
        Assert.Equal("12345678", Assert.Single(_api.Saves).DocNro);
    }

    [Fact]
    public void AC6_Dni_EqualBounds_Message()
    {
        Empty();
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(FakeReceptorBillingClient.FourOptions(min: 8, max: 8));
        var cut = RenderSection();
        cut.Find("#receptor-doc-nro").Input("1234567");
        cut.Find("#receptor-doc-nro").Blur();
        Assert.Contains("El DNI debe tener 8 números.", cut.Markup);
    }

    [Fact]
    public void AC7_AllEmpty_FocusFirstRadio_AllErrorsRendered()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(Mutate(FakeReceptorBillingClient.EmptyProfile(), p => { p.DefaultCondition = null; }));
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(FakeReceptorBillingClient.FourOptions(defaultCondition: null));
        var cut = RenderSection();
        Assert.Empty(cut.FindAll("[data-testid=receptor-condition-option][checked]"));
        var firstRef = RefId(cut.FindAll("[data-testid=receptor-condition-option]")[0]);

        cut.Find("form").Submit();

        Assert.Contains(ReceptorCopy.ConditionRequired, cut.Markup);
        Assert.Contains(ReceptorCopy.CuitRequired, cut.Markup);
        Assert.Contains(ReceptorCopy.NameRequired, cut.Markup);
        var first = cut.FindAll("[data-testid=receptor-condition-option]")[0];
        Assert.Equal(firstRef, LastFocusedRefId());
        Assert.Equal("true", first.GetAttribute("aria-invalid"));
        Assert.Equal("receptor-condition-error", cut.Find("[data-testid=receptor-condition-group]").GetAttribute("aria-describedby"));
        Assert.Empty(_api.Saves);
    }

    [Fact]
    public void AC8_Saving_BusyDisabled_NoDoubleSubmit()
    {
        Empty();
        _api.SaveGate = new TaskCompletionSource();
        var cut = RenderSection();
        cut.Find("#receptor-doc-nro").Input("12345678");
        cut.Find("#receptor-name").Input("Ana Pérez");

        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Equal("saving", State(cut)));
        Assert.Equal("true", cut.Find("[data-testid=receptor-billing]").GetAttribute("aria-busy"));
        Assert.True(cut.Find("#receptor-doc-nro").HasAttribute("disabled"));
        Assert.True(cut.Find("[data-testid=receptor-condition-group]").HasAttribute("disabled"));
        Assert.Equal("true", cut.Find("[data-testid=receptor-save]").GetAttribute("aria-busy"));
        Assert.Contains(ReceptorCopy.Saving, cut.Markup);
        cut.Find("form").Submit();
        Assert.Single(_api.Saves);

        _api.SaveGate.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("complete", State(cut)));
    }

    [Fact]
    public void AC9_Success_ToastCompleteFormattedCuit_FocusHeading()
    {
        Empty();
        var cut = RenderSection();
        var headingRef = RefId(cut.Find("#receptor-billing-h"));
        cut.Find("#receptor-condition-Monotributo").Change(true);
        cut.Find("#receptor-doc-nro").Input("20123456786");
        cut.Find("#receptor-name").Input("Kiosco SA");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("complete", State(cut)));
        Assert.Equal(ReceptorCopy.Saved, Services.GetRequiredService<IToastService>().Current?.Message);
        Assert.Equal("20-12345678-6", cut.Find("[data-testid=receptor-summary-docnro]").TextContent.Trim());
        Assert.Equal(headingRef, LastFocusedRefId());
        Assert.NotNull(cut.Find("[data-testid=receptor-edit]"));
    }

    [Fact]
    public void AC10_ServerErrors_500_409_400()
    {
        Empty();
        _api.Save = _ => new ReceptorSaveOutcome(ReceptorSaveStatus.Error);
        var cut = RenderSection();
        cut.Find("#receptor-doc-nro").Input("12345678");
        cut.Find("#receptor-name").Input("Ana Pérez");
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Equal(ReceptorCopy.SaveError, cut.Find("[data-testid=receptor-form-error]").TextContent.Trim()));
        Assert.Equal("12345678", cut.Find("#receptor-doc-nro").GetAttribute("value"));
        Assert.Equal("Ana Pérez", cut.Find("#receptor-name").GetAttribute("value"));

        _api.Save = _ => new ReceptorSaveOutcome(ReceptorSaveStatus.Conflict);
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Equal(ReceptorCopy.Conflict, cut.Find("[data-testid=receptor-form-error]").TextContent.Trim()));
        Assert.NotNull(cut.Find("[data-testid=receptor-reload]"));

        _api.Save = _ => new ReceptorSaveOutcome(ReceptorSaveStatus.Invalid, FieldErrors: new Dictionary<string, string>
        {
            [ReceptorProfileErrorFields.DocNro] = "Mensaje del servidor.",
        });
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#receptor-doc-nro").GetAttribute("aria-invalid")));
        Assert.Contains("Mensaje del servidor.", cut.Markup);
    }

    [Fact]
    public void AC11_LoadError_RetryNoForm()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Failed(ReceptorLoadStatus.Error);
        var cut = RenderSection();

        Assert.Equal("load-error", State(cut));
        Assert.Equal(ReceptorCopy.LoadError, cut.Find("[data-testid=receptor-load-error]").TextContent.Trim());
        Assert.Empty(cut.FindAll("form"));

        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(FakeReceptorBillingClient.CompleteProfile());
        cut.Find("[data-testid=receptor-retry]").Click();
        cut.WaitForAssertion(() => Assert.Equal("complete", State(cut)));
    }

    [Fact]
    public void AC14_CanUseBillingFalse_ReadOnly_NoEditNoSave()
    {
        var cut = RenderSection(canEdit: false);
        Assert.Equal("readonly", State(cut));
        Assert.Equal(ReceptorCopy.ReadOnlyNote, cut.Find("[data-testid=receptor-readonly-note]").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=receptor-edit]"));
        Assert.Empty(cut.FindAll("[data-testid=receptor-save]"));
        Assert.NotNull(cut.Find("[data-testid=receptor-summary]"));
    }

    [Fact]
    public void AC14_ReadOnly_NoProfile_R30()
    {
        Empty();
        var cut = RenderSection(canEdit: false);
        Assert.Equal(ReceptorCopy.ReadOnlyEmpty, cut.Find("[data-testid=receptor-readonly-empty]").TextContent.Trim());
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public void AC14_Forbidden_RendersReadOnly()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Failed(ReceptorLoadStatus.Forbidden);
        var cut = RenderSection();
        Assert.Equal("readonly", State(cut));
        Assert.Empty(cut.FindAll("[data-testid=receptor-save]"));
    }

    [Fact]
    public void Edit_Cancel_RestoresSavedValues()
    {
        var cut = RenderSection();
        Assert.Equal("complete", State(cut));
        cut.Find("[data-testid=receptor-edit]").Click();
        Assert.Equal("editing", State(cut));
        cut.Find("#receptor-name").Input("Otro nombre");
        cut.Find("[data-testid=receptor-cancel]").Click();
        Assert.Equal("complete", State(cut));
        Assert.Contains("Kiosco SA", cut.Find("[data-testid=receptor-summary]").TextContent);
    }

    [Fact]
    public void AC19_OptionsLoading_NoRadios_SaveAriaDisabled()
    {
        Empty();
        _api.OptionsGate = new TaskCompletionSource();
        var cut = RenderSection();

        var group = cut.Find("[data-testid=receptor-condition-group]");
        Assert.Equal("loading", group.GetAttribute("data-options-state"));
        var loading = cut.Find("[data-testid=receptor-options-loading]");
        Assert.Equal("status", loading.GetAttribute("role"));
        Assert.Equal(ReceptorCopy.OptionsLoading, loading.TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=receptor-condition-option]"));
        var save = cut.Find("[data-testid=receptor-save]");
        Assert.Equal("true", save.GetAttribute("aria-disabled"));
        Assert.Equal(ReceptorCopy.SaveNeedsOptions, cut.Find("#" + save.GetAttribute("aria-describedby")).TextContent.Trim());

        _api.OptionsGate.SetResult();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=receptor-condition-option]")));
    }

    [Fact]
    public void AC20_OptionsFailed_RetryOnlyOptions_KeepsTypedValues()
    {
        Empty();
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Failed(ReceptorLoadStatus.Error);
        var cut = RenderSection();

        var error = cut.Find("[data-testid=receptor-options-error]");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Equal(ReceptorCopy.OptionsError, error.TextContent.Trim());
        cut.Find("#receptor-doc-nro").Input("12345678");
        cut.Find("#receptor-name").Input("Ana Pérez");
        var profileCalls = _api.ProfileCalls;
        var optionsCalls = _api.OptionsCalls;

        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(FakeReceptorBillingClient.FourOptions());
        cut.Find("[data-testid=receptor-options-retry]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=receptor-condition-option]")));
        Assert.Equal(profileCalls, _api.ProfileCalls);
        Assert.Equal(optionsCalls + 1, _api.OptionsCalls);
        Assert.Equal("12345678", cut.Find("#receptor-doc-nro").GetAttribute("value"));
        Assert.Equal("Ana Pérez", cut.Find("#receptor-name").GetAttribute("value"));
    }

    [Fact]
    public void AC21_NoOptions_FailClosed_SaveDisabled()
    {
        Empty();
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(new ReceptorConditionOptionsDto
        {
            Options = [],
            Dni = new ReceptorDniRulesDto { MinDigits = 7, MaxDigits = 8 },
        });
        var cut = RenderSection();

        Assert.Equal("none", cut.Find("[data-testid=receptor-condition-group]").GetAttribute("data-options-state"));
        Assert.Equal(ReceptorCopy.OptionsNone, cut.Find("[data-testid=receptor-options-none]").TextContent.Trim());
        Assert.Equal("true", cut.Find("[data-testid=receptor-save]").GetAttribute("aria-disabled"));
        cut.Find("form").Submit();
        Assert.Empty(_api.Saves);
    }

    [Fact]
    public void AC22_SavedKeyNoLongerOffered_R37_FocusIncomplete()
    {
        _api.Profile = () => ReceptorLoad<ReceptorProfileDto>.Ok(Mutate(FakeReceptorBillingClient.CompleteProfile(), p => { p.Condition = "Exento"; p.ConditionLabel = "IVA Sujeto Exento"; p.IsComplete = false; }));
        var withoutExento = FakeReceptorBillingClient.FourOptions();
        withoutExento.Options.RemoveAll(o => o.Key == "Exento");
        _api.Options = () => ReceptorLoad<ReceptorConditionOptionsDto>.Ok(withoutExento);

        var cut = RenderSection();

        Assert.NotEqual("complete", State(cut));
        Assert.Equal(ReceptorCopy.ConditionNoLongerOffered, cut.Find("[data-testid=receptor-condition-error]").TextContent.Trim());
        Assert.All(cut.FindAll("[data-testid=receptor-condition-option]"), r => Assert.Equal("true", r.GetAttribute("aria-invalid")));
        Assert.Equal(RefId(cut.FindAll("[data-testid=receptor-condition-option]")[0]), LastFocusedRefId());
        Assert.False(Services.GetRequiredService<IReceptorBillingState>().IsComplete);
    }

    [Fact]
    public void AC23_NoIdsRendered_UnsupportedConditionsNeverHardCoded()
    {
        Empty();
        var cut = RenderSection();
        var text = cut.Find("[data-testid=receptor-billing]").TextContent;
        foreach (var id in new[] { "91", "92", "93", "94" })
            Assert.DoesNotContain(id, text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"value=""9[1-4]""", cut.Markup);
        Assert.DoesNotContain("No Responsable", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("No Categorizado", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void DniOption_HasHelper_R08e()
    {
        Empty();
        var cut = RenderSection();
        var dni = cut.Find("#receptor-condition-ConsumidorFinal");
        Assert.Equal(ReceptorCopy.DniOptionHelp, cut.Find("#" + dni.GetAttribute("aria-describedby")).TextContent.Trim());
    }

    [Fact]
    public async Task AC12_FocusFirstEmptyField_DocNroThenName()
    {
        Empty();
        var cut = RenderSection();
        // Default condition is Consumidor final, so the first empty field is the document number.
        await cut.InvokeAsync(cut.Instance.FocusFirstEmptyField);
        cut.WaitForAssertion(() => Assert.Equal(RefId(cut.Find("#receptor-doc-nro")), LastFocusedRefId()));

        cut.Find("#receptor-doc-nro").Input("12345678");
        await cut.InvokeAsync(cut.Instance.FocusFirstEmptyField);
        cut.WaitForAssertion(() => Assert.Equal(RefId(cut.Find("#receptor-name")), LastFocusedRefId()));
    }
}
