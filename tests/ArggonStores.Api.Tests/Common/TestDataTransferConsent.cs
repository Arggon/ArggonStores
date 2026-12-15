using ArggonStores.Application.Privacy;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Shared.Privacy;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Common;

public static class TestDataTransferConsent
{
    public const string TextVersion = "2026-12-11";

    public static IInternationalTransferConsentService Disabled { get; } =
        new InternationalTransferConsentService(Options.Create(new InternationalTransferOptions { Enabled = false }));

    public static IInternationalTransferConsentService Enabled(
        string textVersion = TextVersion,
        string provider = InternationalTransferConsentText.DefaultProvider,
        string country = InternationalTransferConsentText.DefaultCountry,
        TimeProvider? timeProvider = null) =>
        new InternationalTransferConsentService(
            Options.Create(new InternationalTransferOptions
            {
                Enabled = true,
                Provider = provider,
                Country = country,
                TextVersion = textVersion
            }),
            timeProvider);
}

public sealed class RecordingDataTransferConsentRepository : IDataTransferConsentRepository
{
    public RecordingDataTransferConsentRepository(List<string>? calls = null)
    {
        Calls = calls ?? [];
    }

    public List<DataTransferConsent> Added { get; } = [];

    public List<DataTransferConsent> Seeded { get; } = [];

    public List<Guid> RemovedForCustomerIds { get; } = [];

    public List<Guid> RemovedForOrderIds { get; } = [];

    public List<string> Calls { get; }

    public void Add(DataTransferConsent consent)
    {
        Calls.Add("consent");
        Added.Add(consent);
    }

    public Task<List<DataTransferConsent>> ListByCustomerAsync(
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Seeded
            .Where(c => c.CustomerId == customerId)
            .OrderBy(c => c.ConsentedAtUtc)
            .ThenBy(c => c.Id)
            .ToList());

    public Task<int> RemoveForCustomerAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        Calls.Add("consents-removed");
        RemovedForCustomerIds.Add(customerId);
        return Task.FromResult(Seeded.RemoveAll(c => c.CustomerId == customerId));
    }

    public Task<List<DataTransferConsent>> ListByOrderAsync(
        Guid orderId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Seeded
            .Where(c => c.OrderId == orderId)
            .OrderBy(c => c.ConsentedAtUtc)
            .ThenBy(c => c.Id)
            .ToList());

    public Task<int> RemoveForOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        Calls.Add("order-consents-removed");
        RemovedForOrderIds.Add(orderId);
        return Task.FromResult(Seeded.RemoveAll(c => c.OrderId == orderId));
    }
}
