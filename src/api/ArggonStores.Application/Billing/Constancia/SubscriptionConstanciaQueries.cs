using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Billing;
using Microsoft.Extensions.Options;

namespace ArggonStores.Application.Billing.Constancia;

public interface ISubscriptionConstanciaQueries
{
    Task<IReadOnlyList<SubscriptionConstanciaSummaryDto>> ListForStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default);

    Task<SubscriptionConstanciaDetailDto?> GetForStoreAsync(
        Guid storeId,
        Guid constanciaId,
        CancellationToken cancellationToken = default);
}

public sealed class SubscriptionConstanciaQueries : ISubscriptionConstanciaQueries
{
    private readonly ISubscriptionConstanciaRepository _constancias;
    private readonly IConstanciaViewDelivery _viewDelivery;
    private readonly BillingOptions _billing;

    public SubscriptionConstanciaQueries(
        ISubscriptionConstanciaRepository constancias,
        IConstanciaViewDelivery viewDelivery,
        IOptions<BillingOptions> billing)
    {
        _constancias = constancias;
        _viewDelivery = viewDelivery;
        _billing = billing.Value;
    }

    public async Task<IReadOnlyList<SubscriptionConstanciaSummaryDto>> ListForStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        if (!_billing.ConstanciaViewEnabled)
            return Array.Empty<SubscriptionConstanciaSummaryDto>();

        var rows = await _constancias.ListByStoreIdAsync(storeId, cancellationToken).ConfigureAwait(false);
        foreach (var row in rows)
            await _viewDelivery.MarkAvailableAsync(row, cancellationToken).ConfigureAwait(false);

        return rows.Select(ToSummary).ToList();
    }

    public async Task<SubscriptionConstanciaDetailDto?> GetForStoreAsync(
        Guid storeId,
        Guid constanciaId,
        CancellationToken cancellationToken = default)
    {
        if (!_billing.ConstanciaViewEnabled)
            return null;

        var row = await _constancias.FindByIdForStoreAsync(constanciaId, storeId, cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
            return null;

        await _viewDelivery.MarkAvailableAsync(row, cancellationToken).ConfigureAwait(false);
        return ToDetail(row);
    }

    private static SubscriptionConstanciaSummaryDto ToSummary(SubscriptionConstancia c) => new()
    {
        Id = c.Id,
        Kind = c.Kind,
        TramiteId = c.TramiteId,
        RequestedAt = c.RequestedAt,
        CreatedAt = c.CreatedAt,
        IssuedAtArt = ConstanciaDocumentPdf.FormatIssuedAtArt(c.CreatedAt),
    };

    private static SubscriptionConstanciaDetailDto ToDetail(SubscriptionConstancia c) => new()
    {
        Id = c.Id,
        Kind = c.Kind,
        TramiteId = c.TramiteId,
        RequestedAt = c.RequestedAt,
        CreatedAt = c.CreatedAt,
        IssuedAtArt = ConstanciaDocumentPdf.FormatIssuedAtArt(c.CreatedAt),
        ContentBody = c.ContentBody,
        ContentHtml = AcuseEmailComposer.MarkdownLiteToHtml(c.ContentBody),
        TemplateKey = c.TemplateKey,
    };
}
