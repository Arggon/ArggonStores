using ArggonStores.Shared.Export;

namespace ArggonStores.Application.Export;

/// <summary>
/// Store-scoped merchant dump. Implementations MUST filter by storeId and MUST NOT
/// return secrets (password hashes, tokens, MP credentials, order tokens).
/// </summary>
public interface IMerchantDataExportRepository
{
    Task<MerchantDataExportDocument?> BuildAsync(Guid storeId, DateTime exportedAtUtc, CancellationToken cancellationToken = default);
}
