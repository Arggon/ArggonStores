using ArggonStores.Domain.Billing;

namespace ArggonStores.Application.Billing.Constancia;




public interface IConstanciaTemplateRenderer
{
    string TemplateKey { get; }

    string Render(ConstanciaTemplateModel model);
}

public sealed class ConstanciaTemplateModel
{
    public required string TramiteId { get; init; }
    public required Guid StoreId { get; init; }

    public required string StoreName { get; init; }

    public required string Kind { get; init; }
    public required DateTime RequestedAtUtc { get; init; }




    public required DateTime IssuedAtUtc { get; init; }




    public DateTime? DecidedAtUtc { get; init; }





    public DateTime? EffectiveAtUtc { get; init; }


    public bool KindIsBaja { get; init; }


    public bool KindIsArrepentimiento { get; init; }






    public bool IsRefundDecided { get; init; }





    public bool HasDeliveryChannel { get; init; }


    public string? ChannelLabel { get; init; }


    public string? MaskedEmail { get; init; }
}





public sealed class PlaceholderConstanciaTemplateRenderer : IConstanciaTemplateRenderer
{

    public const int StoreNameRenderMaxLength = StoreNameSanitizer.ForDocumentMaxLength;

    public string TemplateKey => Domain.Entities.ConstanciaTemplateKeys.Placeholder;

    public string Render(ConstanciaTemplateModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        return string.Join(
            '\n',
            Domain.Entities.ConstanciaTemplateKeys.EmbedMarker(TemplateKey),
            "tramiteId=" + model.TramiteId,
            "storeId=" + model.StoreId.ToString("D"),
            "storeName=" + SanitizeStoreName(model.StoreName),
            "kind=" + model.Kind,
            "kindIsBaja=" + model.KindIsBaja,
            "kindIsArrepentimiento=" + model.KindIsArrepentimiento,
            "requestedAtUtc=" + model.RequestedAtUtc.ToString("O"),
            "issuedAtUtc=" + model.IssuedAtUtc.ToString("O"),
            "decidedAtUtc=" + (model.DecidedAtUtc is { } d ? d.ToString("O") : ""),
            "effectiveAtUtc=" + (model.EffectiveAtUtc is { } e ? e.ToString("O") : ""),
            "isRefundDecided=" + model.IsRefundDecided,
            "hasDeliveryChannel=" + model.HasDeliveryChannel,
            "channelLabel=" + (model.ChannelLabel ?? ""),
            "maskedEmail=" + (model.MaskedEmail ?? ""));
    }




    public static string SanitizeStoreName(string? storeName) =>
        StoreNameSanitizer.ForDocument(storeName, StoreNameRenderMaxLength);
}
