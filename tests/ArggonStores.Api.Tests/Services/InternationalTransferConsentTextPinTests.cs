using ArggonStores.Application.Privacy;
using ArggonStores.Domain.Entities;

namespace ArggonStores.Tests.Services;

public class InternationalTransferConsentTextPinTests
{
    [Theory]
    [InlineData("2026-12-11", "228e1b5e93cc8c3dce6550542a28317483bbc78421b3427e5236264b5cb10eb1")]
    public void DefaultText_IsPublishedUnderThePinnedVersionAndHash(string pinnedVersion, string pinnedHash)
    {
        var options = new InternationalTransferOptions();
        var text = InternationalTransferConsentText.Build(options.Provider.Trim(), options.Country.Trim());
        var hash = MerchantAgreementDocument.ComputeSha256Hex(text);

        Assert.True(
            pinnedVersion == InternationalTransferConsentText.DefaultTextVersion && pinnedHash == hash,
            "The default consent text changed but it is still published under the pinned version. "
            + "Bump InternationalTransferConsentText.DefaultTextVersion and pin the new version and hash pair here. "
            + $"The text now hashes to (\"{InternationalTransferConsentText.DefaultTextVersion}\", \"{hash}\").");
    }
}
