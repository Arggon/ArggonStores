using ArggonStores.Web.Pages.Public;

namespace ArggonStores.Web.Tests.Pages;

public class PublicSupportPagesTest : BunitContext
{

    [Fact]
    public void Privacy_RendersTitleKeySectionsAndEffectiveDate()
    {
        var cut = Render<Privacy>();

        Assert.Equal("Política de privacidad", cut.Find("h1").TextContent.Trim());
        Assert.Contains("Datos que recopilamos", cut.Markup);
        Assert.Contains("Conservación y derechos", cut.Markup);
        Assert.Contains("Vigente desde 15/12/2026", cut.Find("section.max-w-4xl > div.rounded-3xl").TextContent);
        Assert.DoesNotContain("sujeto a revisión legal", cut.Markup);
        Assert.DoesNotContain("Borrador", cut.Markup);
    }

    [Fact]
    public void Privacy_HasNoSubscriptionOrPendingText_AndExplainsTheTransferConsent()
    {
        var cut = Render<Privacy>();

        Assert.DoesNotContain("suscripción", cut.Markup);
        Assert.DoesNotContain("Suscripción", cut.Markup);
        Assert.DoesNotContain("pendiente", cut.Markup);
        Assert.DoesNotContain("PLACEHOLDER", cut.Markup);
        Assert.Contains("consentimiento expreso", cut.Markup);
        Assert.Contains("Campinas (Brasil)", cut.Markup);
        Assert.Contains("revocar tu consentimiento", cut.Markup);
        Assert.Contains("hola@@arggonstores.com".Replace("@@", "@"), cut.Markup);
        Assert.Contains("Resend", cut.Markup);
        Assert.Contains("noreply@mail.arggonstores.com", cut.Markup);
    }

    [Fact]
    public void Privacy_CrossLinksTermsAndContact()
    {
        var cut = Render<Privacy>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/terms\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/contact\"]"));
    }


    [Fact]
    public void Terms_RendersTitleAndKeySections()
    {
        var cut = Render<Terms>();

        Assert.Equal("Términos y condiciones", cut.Find("h1").TextContent.Trim());
        Assert.Contains("Pedidos, precios y pagos", cut.Markup);
        Assert.Contains("Entrega y retiro", cut.Markup);
        Assert.Contains("Botón de arrepentimiento", cut.Markup);
        Assert.DoesNotContain("sujeto a revisión legal", cut.Markup);
    }

    [Fact]
    public void Terms_CrossLinksPrivacyAndHelp()
    {
        var cut = Render<Terms>();

        Assert.NotEmpty(cut.FindAll("a[href=\"/privacy\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/help\"]"));
    }


    [Fact]
    public void Help_RendersTitleAndAllSupportTopics()
    {
        var cut = Render<HelpCenter>();

        Assert.Equal("Centro de ayuda", cut.Find("h1").TextContent.Trim());

        Assert.Contains("Pedidos", cut.Markup);
        Assert.Contains("Pagos", cut.Markup);
        Assert.Contains("Envíos y retiros", cut.Markup);
        Assert.Contains("Devoluciones", cut.Markup);

        Assert.Contains("¿Cómo hago un pedido?", cut.Markup);
        Assert.Contains("¿Qué medios de pago aceptan?", cut.Markup);
        Assert.Contains("¿Qué opciones de entrega hay?", cut.Markup);
        Assert.Contains("¿Puedo devolver un producto?", cut.Markup);

        Assert.Contains("¿Me arrepentí de una compra online, qué puedo hacer?", cut.Markup);
        Assert.Contains("10 días corridos", cut.Markup);
        Assert.Contains("BOTÓN DE ARREPENTIMIENTO", cut.Markup);
        Assert.Contains("perecederos", cut.Markup);
    }

    [Fact]
    public void Help_AnswersReflectStorefrontBehavior()
    {
        var cut = Render<HelpCenter>();

        Assert.Contains("Retiro en tienda", cut.Markup);
        Assert.Contains("Mercado Pago", cut.Markup);
        Assert.NotEmpty(cut.FindAll("a[href=\"/contact\"]"));
    }


    [Fact]
    public void Contact_RendersTitleAndSupportChannels()
    {
        var cut = Render<Contact>();

        Assert.Equal("Contacto", cut.Find("h1").TextContent.Trim());
        Assert.Contains("Correo de soporte", cut.Markup);
        Assert.Contains("Seguridad", cut.Markup);
        Assert.Contains("Horario de atención", cut.Markup);
        Assert.NotEmpty(cut.FindAll("a[href=\"/help\"]"));
        Assert.NotEmpty(cut.FindAll("a[href=\"/marketplace/start-selling\"]"));
    }

    [Fact]
    public void Contact_PublishesRealChannelHoursAndResponsibleArea()
    {
        var cut = Render<Contact>();
        var markup = cut.Markup;

        Assert.Contains("hola@arggonstores.com", markup);
        Assert.Contains("security@arggonstores.com", markup);
        Assert.Contains("Lunes a viernes de 9:00 a 18:00", markup);
        Assert.Contains("soporte de ArggonStores", markup);
        Assert.DoesNotContain("por definir", markup);
    }
}
