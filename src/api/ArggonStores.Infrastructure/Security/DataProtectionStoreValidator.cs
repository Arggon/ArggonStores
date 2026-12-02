using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Security;

public sealed class DataProtectionStoreValidator(IHostEnvironment environment) : IValidateOptions<DataProtectionStoreOptions>
{
    public ValidateOptionsResult Validate(string? name, DataProtectionStoreOptions options)
    {
        if (options.HasPersistentKeyRing)
            return ValidateOptionsResult.Success;

        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            return ValidateOptionsResult.Success;

        return ValidateOptionsResult.Fail(
            "DataProtection needs a persistent key ring outside Development/Testing: set DataProtection:FileSystemPath"
            + " to a directory on a persistent volume, or DataProtection:AzureBlobStorage:Uri. Without one the keys live"
            + " only in this process, and every restart or new replica loses the MercadoPago credentials of every store"
            + $" (Environment={environment.EnvironmentName}).");
    }
}
