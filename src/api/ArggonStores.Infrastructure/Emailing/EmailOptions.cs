namespace ArggonStores.Infrastructure.Emailing;

/// <summary>
/// #1005: binds the <c>Email</c> configuration section. Default provider is
/// <see cref="EmailProvider.Off"/> (no-op). <see cref="EmailProvider.Log"/> is
/// the local sink; <see cref="EmailProvider.Smtp"/> is the SMTP relay;
/// <see cref="EmailProvider.Acs"/> is Azure Communication Services Email (prod only).
/// ACS auth is ManagedIdentityCredential(AZURE_CLIENT_ID) when set, else DefaultAzureCredential — no connection string.
/// Secrets (SMTP password/API key) come from env / Key Vault, never from the repo.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>Which sender implementation to register. Defaults to Off.</summary>
    public EmailProvider Provider { get; set; } = EmailProvider.Off;

    /// <summary>Default From address used when the message does not override it.</summary>
    public string FromAddress { get; set; } = string.Empty;

    /// <summary>Optional display name for the default From address.</summary>
    public string? FromDisplayName { get; set; }

    public SmtpEmailOptions Smtp { get; set; } = new();

    public AcsEmailOptions Acs { get; set; } = new();

    public IReadOnlyList<string> Validate()
    {
        var failures = new List<string>();

        if (!Enum.IsDefined(Provider))
        {
            failures.Add($"{SectionName}:Provider is not a known value.");
            return failures;
        }

        if (Provider == EmailProvider.Off)
        {
            return failures;
        }

        if (string.IsNullOrWhiteSpace(FromAddress) || !FromAddress.Contains('@', StringComparison.Ordinal))
        {
            failures.Add($"{SectionName}:FromAddress must be a non-empty email when Provider is {Provider}.");
        }

        if (Provider == EmailProvider.Smtp)
        {
            if (string.IsNullOrWhiteSpace(Smtp.Host))
            {
                failures.Add($"{SectionName}:Smtp:Host is required when Provider is Smtp.");
            }

            if (Smtp.Port is < 1 or > 65535)
            {
                failures.Add($"{SectionName}:Smtp:Port must be between 1 and 65535 (got {Smtp.Port}).");
            }

            if (Smtp.TimeoutSeconds is < 1 or > 300)
            {
                failures.Add($"{SectionName}:Smtp:TimeoutSeconds must be between 1 and 300 (got {Smtp.TimeoutSeconds}).");
            }

            var hasUsername = !string.IsNullOrWhiteSpace(Smtp.Username);
            var hasPassword = !string.IsNullOrWhiteSpace(Smtp.Password);

            // P2: never send SMTP credentials without STARTTLS (plaintext AUTH).
            if (hasUsername && !Smtp.UseStartTls)
            {
                failures.Add($"{SectionName}:Smtp:UseStartTls must be true when Smtp:Username is set (credentials must not be sent in plaintext).");
            }

            // P3: Username and Password must be supplied together.
            if (hasUsername != hasPassword)
            {
                failures.Add($"{SectionName}:Smtp:Username and Smtp:Password must both be set, or both omitted.");
            }
        }

        if (Provider == EmailProvider.Acs)
        {
            if (string.IsNullOrWhiteSpace(Acs.Endpoint)
                || !Uri.TryCreate(Acs.Endpoint, UriKind.Absolute, out var endpoint)
                || endpoint.Scheme != Uri.UriSchemeHttps)
            {
                failures.Add($"{SectionName}:Acs:Endpoint must be an absolute https URI when Provider is Acs.");
            }
        }

        return failures;
    }
}

public enum EmailProvider
{
    /// <summary>No-op sink; default for CI/tests and until a provider is configured.</summary>
    Off = 0,

    /// <summary>Generic SMTP (SendGrid SMTP, SES, Brevo, Mailpit, etc.).</summary>
    Smtp = 1,

    /// <summary>Information-level log sink for local Development without a relay.</summary>
    Log = 2,

    /// <summary>Azure Communication Services Email (managed identity; prod only).</summary>
    Acs = 3,
}

public sealed class SmtpEmailOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string? Username { get; set; }

    /// <summary>
    /// SMTP password or provider API key. Bind from env
    /// (<c>Email__Smtp__Password</c>) / Key Vault — never commit a real value.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Bounded SMTP client timeout in seconds (default 30). Prevents a hung relay
    /// from blocking a request/worker for the 100s System.Net.Mail default.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class AcsEmailOptions
{
    /// <summary>
    /// Non-secret ACS endpoint (Bicep output / Email__Acs__Endpoint). Auth via
    /// <c>ManagedIdentityCredential</c>(<c>AZURE_CLIENT_ID</c>) when set — never a connection string.
    /// </summary>
    public string Endpoint { get; set; } = string.Empty;
}
