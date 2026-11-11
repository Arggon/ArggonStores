using ArggonStores.Domain.Billing;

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
    /// <summary>
    /// Emission timestamp for <c>{{IssuedAt}}</c> (constancia CreatedAt), formatted ART.
    /// Distinct from <see cref="RequestedAtUtc"/> (pedido) when clocks differ.
    /// </summary>
    public required DateTime IssuedAtUtc { get; init; }
    /// <summary>
    /// When the baja/arrepentimiento was decided. Null when <see cref="IsRefundDecided"/> is false;
    /// never substituted into the body while undecided (Legal: no "pendiente" date).
    /// </summary>
    public DateTime? DecidedAtUtc { get; init; }

    /// <summary>
    /// Efectivización timestamp for <c>{{EffectiveAt}}</c>. Only rendered when
    /// <see cref="IsRefundDecided"/> is true.
    /// </summary>
    public DateTime? EffectiveAtUtc { get; init; }

    /// <summary><c>{{KindIsBaja}}</c> block flag.</summary>
    public bool KindIsBaja { get; init; }

    /// <summary><c>{{KindIsArrepentimiento}}</c> block flag.</summary>
    public bool KindIsArrepentimiento { get; init; }

    /// <summary>
    /// True once refund status is no longer RefundPending; always true for baja.
    /// Derived from refund status only — never from stored DecidedAt/EffectiveAt.
    /// Wired like <see cref="HasDeliveryChannel"/>.
    /// </summary>
    public bool IsRefundDecided { get; init; }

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
    /// <summary>Cap below Store.Name MaxLength(200) so a forged newline payload cannot bloat the body.</summary>
    public const int StoreNameRenderMaxLength = StoreNameSanitizer.ForDocumentMaxLength;

    public string TemplateKey => Domain.Entities.ConstanciaTemplateKeys.Placeholder;

    public string Render(ConstanciaTemplateModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Deliberately machine-readable keys only — Legal #1173 tokens.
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

    /// <summary>
    /// Delegates to <see cref="StoreNameSanitizer.ForDocument"/> (U+2028/U+2029 stripped).
    /// </summary>
    public static string SanitizeStoreName(string? storeName) =>
        StoreNameSanitizer.ForDocument(storeName, StoreNameRenderMaxLength);
}
