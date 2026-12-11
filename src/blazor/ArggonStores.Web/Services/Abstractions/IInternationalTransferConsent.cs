using ArggonStores.Shared.Privacy;

namespace ArggonStores.Web.Services.Abstractions;

public interface IInternationalTransferConsent
{
    InternationalTransferConsentConfig Current { get; }
}
