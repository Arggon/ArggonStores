namespace ArggonStores.Application.Billing.Constancia;

/// <summary>
/// Template seam for Ley 24.240 art. 10 ter constancia body (#745 B2).
/// Legal's Argentine-Spanish copy lands in a later PR; the default implementation emits
/// resource keys + placeholders only (no invented legal prose).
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
    public required string Kind { get; init; }
    public required DateTime RequestedAtUtc { get; init; }
    /// <summary>When the baja/arrepentimiento was decided (same as requested on the sync path).</summary>
    public required DateTime DecidedAtUtc { get; init; }
    public required string Channel { get; init; }
}

/// <summary>
/// Default/fake renderer: emits only stable keys and placeholder values. No legal copy.
/// </summary>
public sealed class PlaceholderConstanciaTemplateRenderer : IConstanciaTemplateRenderer
{
    public string TemplateKey => Domain.Entities.SubscriptionConstancia.PlaceholderTemplateKey;

    public string Render(ConstanciaTemplateModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // Deliberately machine-readable keys only — Legal replaces this renderer/content later.
        // Keys align with Legal #1173: {{Kind}} {{Channel}} {{TramiteId}} {{StoreName}} {{RequestedAt}} {{DecidedAt}}
        return string.Join(
            '\n',
            "templateKey=" + TemplateKey,
            "tramiteId=" + model.TramiteId,
            "storeId=" + model.StoreId.ToString("D"),
            "storeName=" + model.StoreName,
            "kind=" + model.Kind,
            "requestedAtUtc=" + model.RequestedAtUtc.ToString("O"),
            "decidedAtUtc=" + model.DecidedAtUtc.ToString("O"),
            "channel=" + model.Channel);
    }
}
