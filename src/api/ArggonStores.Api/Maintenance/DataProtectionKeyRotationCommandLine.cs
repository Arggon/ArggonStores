namespace ArggonStores.Api.Maintenance;

internal enum DataProtectionKeyRotationPhase
{
    Inspect,
    Create,
    Reprotect,
    Verify
}

internal sealed record DataProtectionKeyRotationCommand(
    DataProtectionKeyRotationPhase Phase,
    bool SkipMercadoPago,
    bool NoRetire)
{
    internal string Name => Phase switch
    {
        DataProtectionKeyRotationPhase.Inspect => "inspect",
        DataProtectionKeyRotationPhase.Create => "create",
        DataProtectionKeyRotationPhase.Reprotect => "reprotect",
        _ => "verify",
    };
}

internal sealed class DataProtectionKeyRotationCommandLine
{
    internal const string Flag = "--rotate-data-protection-keys";
    internal const string SkipMercadoPagoFlag = "--skip-mercado-pago";
    internal const string NoRetireFlag = "--no-retire";

    internal const string Usage =
        "usage: dotnet ArggonStores.Api.dll --rotate-data-protection-keys <inspect | create | reprotect [--no-retire] | verify [--skip-mercado-pago]>";

    internal bool IsMaintenance { get; private init; }

    internal string? UsageError { get; private init; }

    internal DataProtectionKeyRotationCommand? Command { get; private init; }

    internal static DataProtectionKeyRotationCommandLine Parse(IReadOnlyList<string> arguments)
    {
        var index = -1;
        for (var i = 0; i < arguments.Count; i++)
        {
            if (string.Equals(arguments[i], Flag, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return new DataProtectionKeyRotationCommandLine();
        }

        if (index != 0)
        {
            return Refused($"{Flag} must be the first argument");
        }

        var remaining = arguments.Skip(1).ToList();
        if (remaining.Count == 0)
        {
            return Refused($"a phase is missing after {Flag}");
        }

        DataProtectionKeyRotationPhase phase;
        switch (remaining[0])
        {
            case "inspect":
                phase = DataProtectionKeyRotationPhase.Inspect;
                break;
            case "create":
                phase = DataProtectionKeyRotationPhase.Create;
                break;
            case "reprotect":
                phase = DataProtectionKeyRotationPhase.Reprotect;
                break;
            case "verify":
                phase = DataProtectionKeyRotationPhase.Verify;
                break;
            default:
                return Refused($"'{remaining[0]}' is not a phase of the key rotation: inspect, create, reprotect or verify");
        }

        var skipMercadoPago = false;
        var noRetire = false;
        foreach (var argument in remaining.Skip(1))
        {
            if (string.Equals(argument, SkipMercadoPagoFlag, StringComparison.Ordinal))
            {
                if (phase != DataProtectionKeyRotationPhase.Verify)
                {
                    return Refused($"{SkipMercadoPagoFlag} goes with verify only");
                }

                if (skipMercadoPago)
                {
                    return Refused($"{SkipMercadoPagoFlag} was given more than once");
                }

                skipMercadoPago = true;
            }
            else if (string.Equals(argument, NoRetireFlag, StringComparison.Ordinal))
            {
                if (phase != DataProtectionKeyRotationPhase.Reprotect)
                {
                    return Refused($"{NoRetireFlag} goes with reprotect only");
                }

                if (noRetire)
                {
                    return Refused($"{NoRetireFlag} was given more than once");
                }

                noRetire = true;
            }
            else
            {
                return Refused($"'{argument}' is not an option of the key rotation: {SkipMercadoPagoFlag} with verify, {NoRetireFlag} with reprotect");
            }
        }

        return new DataProtectionKeyRotationCommandLine
        {
            IsMaintenance = true,
            Command = new DataProtectionKeyRotationCommand(phase, skipMercadoPago, noRetire),
        };
    }

    private static DataProtectionKeyRotationCommandLine Refused(string message) =>
        new() { IsMaintenance = true, UsageError = message };
}
