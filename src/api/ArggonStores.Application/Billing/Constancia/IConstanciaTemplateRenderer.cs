namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Template seam for Ley 24.240 art. 10 ter constancia body (#745 B2 / #1173).
/// </summary>
public interface IConstanciaTemplateRenderer
{
    string TemplateKey { get; }

    string Render(ConstanciaTemplateModel model);
}

public sealed class ConstanciaTemplateModel
{
    public required string TramiteId { get; init; }
    public required Guid StoreId { get; init; }
    /// <summary>Matches Legal #1173 placeholder <c>{{StoreName}}</c>.</summary>
    public required string StoreName { get; init; }
    /// <summary>Visible kind label: Baja or Arrepentimiento (<c>{{Kind}}</c>).</summary>
    public required string Kind { get; init; }
    public required DateTime RequestedAtUtc { get; init; }
    /// <summary>When the baja/arrepentimiento was decided (same as requested on the sync path).</summary>
    public required DateTime DecidedAtUtc { get; init; }

    /// <summary><c>{{KindIsBaja}}</c> block flag.</summary>
    public bool KindIsBaja { get; init; }

    /// <summary><c>{{KindIsArrepentimiento}}</c> block flag.</summary>
    public bool KindIsArrepentimiento { get; init; }

    /// <summary>
    /// When false, the delivery row is omitted (stub / no-op channel).
    /// When true, render <c>{{ChannelLabel}}</c> a <c>{{MaskedEmail}}</c>.
    /// </summary>
    public bool HasDeliveryChannel { get; init; }

    /// <summary>Flat channel label (e.g. "Correo electrónico"). Never nest tokens.</summary>
    public string? ChannelLabel { get; init; }

    /// <summary>Masked recipient (e.g. m***@ejemplo.com).</summary>
    public string? MaskedEmail { get; init; }
}

/// <summary>
/// Default/fake renderer: emits only stable keys and placeholder values. No legal copy.
/// Kept for unit tests that assert the seam shape.
/// </summary>
public sealed class PlaceholderConstanciaTemplateRenderer : IConstanciaTemplateRenderer
{
    public string TemplateKey => Domain.Entities.SubscriptionConstancia.PlaceholderTemplateKey;

    public string Render(ConstanciaTemplateModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Deliberately machine-readable keys only — Legal #1173 tokens:
        // Kind, KindIsBaja, KindIsArrepentimiento, HasDeliveryChannel, ChannelLabel,
        // MaskedEmail, StoreName, TramiteId, RequestedAt, DecidedAt.
        return string.Join(
            '\n',
            "templateKey=" + TemplateKey,
            "tramiteId=" + model.TramiteId,
            "storeId=" + model.StoreId.ToString("D"),
            "storeName=" + model.StoreName,
            "kind=" + model.Kind,
            "kindIsBaja=" + model.KindIsBaja,
            "kindIsArrepentimiento=" + model.KindIsArrepentimiento,
            "requestedAtUtc=" + model.RequestedAtUtc.ToString("O"),
            "decidedAtUtc=" + model.DecidedAtUtc.ToString("O"),
            "hasDeliveryChannel=" + model.HasDeliveryChannel,
            "channelLabel=" + (model.ChannelLabel ?? ""),
            "maskedEmail=" + (model.MaskedEmail ?? ""));
    }
}
