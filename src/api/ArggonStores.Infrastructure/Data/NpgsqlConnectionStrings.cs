using Npgsql;

namespace ArggonStores.Infrastructure.Data;

public static class NpgsqlConnectionStrings
{
    private const string GssEncryptionModeKey = "GssEncryptionMode";

    public static string DisableGssEncryptionUnlessAsked(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (AsksForGssEncryption(connectionString))
        {
            return builder.ConnectionString;
        }

        builder.GssEncryptionMode = GssEncryptionMode.Disable;
        return builder.ConnectionString;
    }

    private static bool AsksForGssEncryption(string connectionString)
    {
        var raw = new System.Data.Common.DbConnectionStringBuilder { ConnectionString = connectionString };
        return raw.Keys.Cast<string>()
            .Any(key => string.Equals(key.Replace(" ", string.Empty), GssEncryptionModeKey, StringComparison.OrdinalIgnoreCase));
    }
}
