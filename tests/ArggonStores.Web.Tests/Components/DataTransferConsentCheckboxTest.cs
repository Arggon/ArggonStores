using Microsoft.Extensions.DependencyInjection;

namespace ArggonStores.Web.Tests.Components;

public class DataTransferConsentCheckboxTest : BunitContext
{
    private const string Checkbox = "[data-testid='data-transfer-consent']";

    [Fact]
    public void Render_WhenTheConsentIsOff_ShowsNothing()
    {
        Services.AddSingleton(TestDataTransferConsent.Disabled);

        var cut = Render<DataTransferConsentCheckbox>();

        Assert.Empty(cut.FindAll(Checkbox));
        Assert.Empty(cut.FindAll("label"));
        Assert.Empty(cut.FindAll("a"));
        Assert.True(string.IsNullOrWhiteSpace(cut.Markup));
    }

    [Fact]
    public void Render_WhenTheConsentIsOn_ShowsAnUntickedRequiredCheckbox()
    {
        Services.AddSingleton(TestDataTransferConsent.Enabled());

        var cut = Render<DataTransferConsentCheckbox>();

        var input = cut.Find(Checkbox);
        Assert.Equal("checkbox", input.GetAttribute("type"));
        Assert.False(input.HasAttribute("checked"));
        Assert.Equal("true", input.GetAttribute("aria-required"));
        Assert.Contains("min-h-5", input.GetAttribute("class"));
        Assert.Contains("min-w-5", input.GetAttribute("class"));
    }

    [Fact]
    public void Render_WhenTheConsentIsOn_PutsTheWholePublishedTextInsideTheLabel()
    {
        Services.AddSingleton(TestDataTransferConsent.Enabled());

        var cut = Render<DataTransferConsentCheckbox>();

        var label = cut.Find(Checkbox).Closest("label")!;
        Assert.Single(cut.FindAll("label"));
        Assert.Single(label.QuerySelectorAll("input"));
        Assert.Contains("break-words", label.QuerySelector("span")!.GetAttribute("class"));
        Assert.Equal(TestDataTransferConsent.ShownText, label.TextContent.Trim());
    }

    [Fact]
    public void Render_WhenTheConsentIsOn_LinksOnlyThePrivacyPolicy_InANewTabWithAHiddenHint()
    {
        Services.AddSingleton(TestDataTransferConsent.Enabled());

        var cut = Render<DataTransferConsentCheckbox>();

        var link = cut.Find("label a[href='/privacy']");
        Assert.Single(cut.FindAll("a"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Equal("noopener", link.GetAttribute("rel"));
        Assert.Contains("underline", link.GetAttribute("class"));
        Assert.Equal(
            DataTransferConsentCheckbox.PrivacyPolicyLabel + TestDataTransferConsent.NewTabHint,
            link.TextContent);
        Assert.Equal(TestDataTransferConsent.NewTabHint, link.QuerySelector(".sr-only")!.TextContent);
        Assert.Equal(
            TestDataTransferConsent.Text,
            cut.Find("label").TextContent.Trim()
                .Replace(TestDataTransferConsent.NewTabHint, string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void Render_UsesTheTextPublishedByTheApi()
    {
        const string published = "Acepto que mis datos viajen a otro país. Más info en la Política de privacidad.";
        Services.AddSingleton(TestDataTransferConsent.Enabled(textVersion: "2027-02-03", text: published));

        var cut = Render<DataTransferConsentCheckbox>();

        Assert.Equal(
            "Acepto que mis datos viajen a otro país. Más info en la Política de privacidad"
            + TestDataTransferConsent.NewTabHint + ".",
            cut.Find("label").TextContent.Trim());
        Assert.Single(cut.FindAll("a[href='/privacy']"));
    }

    [Fact]
    public void Render_WhenThePublishedTextDoesNotNameThePolicy_StillLinksIt()
    {
        Services.AddSingleton(TestDataTransferConsent.Enabled(text: "Acepto la transferencia de mis datos."));

        var cut = Render<DataTransferConsentCheckbox>();

        Assert.Equal(
            "Acepto la transferencia de mis datos. " + DataTransferConsentCheckbox.PrivacyPolicyLabel
            + TestDataTransferConsent.NewTabHint + ".",
            cut.Find("label").TextContent.Trim());
    }

    [Fact]
    public void Render_WithAccepted_RendersTheBoxTicked()
    {
        Services.AddSingleton(TestDataTransferConsent.Enabled());

        var cut = Render<DataTransferConsentCheckbox>(parameters => parameters.Add(c => c.Accepted, true));

        Assert.True(cut.Find(Checkbox).HasAttribute("checked"));
    }

    [Fact]
    public void Change_RaisesAcceptedChanged_WithTheNewValue()
    {
        Services.AddSingleton(TestDataTransferConsent.Enabled());
        List<bool> raised = [];
        var cut = Render<DataTransferConsentCheckbox>(parameters => parameters.Add(
            c => c.AcceptedChanged,
            EventCallback.Factory.Create<bool>(this, accepted => raised.Add(accepted))));

        cut.Find(Checkbox).Change(true);
        cut.Find(Checkbox).Change(false);

        Assert.Equal(new[] { true, false }, raised);
    }
}
