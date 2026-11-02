using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// Fail-closed: <see cref="EmailProvider.Log"/> is a local sink only. Reject it
/// outside Development/Testing so <c>ValidateOnStart</c> aborts the host instead of
/// silently logging transactional mail (and PII envelopes) in staging/prod.
/// <see cref="EmailProvider.Off"/> stays warn-only via
/// <see cref="EmailProviderOffWarningService"/>.
/// </summary>
public sealed class EmailProviderEnvironmentValidator(IHostEnvironment environment) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        if (options.Provider != EmailProvider.Log)
        {
            return ValidateOptionsResult.Success;
        }

        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
        {
            return ValidateOptionsResult.Success;
        }

        return ValidateOptionsResult.Fail(
            $"Email:Provider=Log is only allowed in Development/Testing (current: {environment.EnvironmentName}). Use Smtp for real delivery, or Off to suppress sends.");
    }
}
