namespace ArggonStores.Infrastructure.Emailing;









public sealed class EmailOptions
{
    public const string SectionName = "Email";


    public EmailProvider Provider { get; set; } = EmailProvider.Off;


    public string FromAddress { get; set; } = string.Empty;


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


            if (hasUsername && !Smtp.UseStartTls)
            {
                failures.Add($"{SectionName}:Smtp:UseStartTls must be true when Smtp:Username is set (credentials must not be sent in plaintext).");
            }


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

    Off = 0,


    Smtp = 1,


    Log = 2,


    Acs = 3,
}

public sealed class SmtpEmailOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseStartTls { get; set; } = true;
    public string? Username { get; set; }





    public string? Password { get; set; }





    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class AcsEmailOptions
{




    public string Endpoint { get; set; } = string.Empty;
}
