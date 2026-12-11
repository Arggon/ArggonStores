using ArggonStores.Application.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Security;

public sealed class DataProtectionStoreValidator(IHostEnvironment environment, IConfiguration configuration)
    : IValidateOptions<DataProtectionStoreOptions>
{
    public ValidateOptionsResult Validate(string? name, DataProtectionStoreOptions options)
    {
        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            return ValidateOptionsResult.Success;

        if (!options.HasPersistentKeyRing)
            return ValidateOptionsResult.Fail(
                "DataProtection needs a persistent key ring outside Development/Testing: set DataProtection:FileSystemPath"
                + " to a directory on a persistent volume. Without one the keys live"
                + " only in this process, and every restart or new replica loses the MercadoPago credentials of every store"
                + $" (Environment={environment.EnvironmentName}).");

        if (options.HasCertificate)
            return ValidateOptionsResult.Success;

        if (!IsCloudDeployment)
            return ValidateOptionsResult.Success;

        return ValidateOptionsResult.Fail(
            "DataProtection needs a certificate in a Cloud deployment outside Development/Testing: set DataProtection:CertificatePath"
            + " to the PKCS#12 file that protects the key ring and DataProtection:CertificatePassword to its password."
            + " Without one every new key is written next to the keys that guard the MercadoPago credentials of every store in the clear."
            + " A Compose stack of production gets both from stack.sh init"
            + $" (Environment={environment.EnvironmentName}).");
    }

    private bool IsCloudDeployment =>
        !Enum.TryParse<DeploymentMode>(configuration["Deployment:Mode"], ignoreCase: true, out var mode)
        || mode == DeploymentMode.Cloud;
}
