using System.Buffers.Text;

namespace ArggonStores.Api.Maintenance;

internal static class ProtectedPayloadHeader
{
    private const int MagicLength = 4;
    private const int KeyIdLength = 16;

    internal static bool TryReadKeyId(string? payload, out Guid keyId)
    {
        keyId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        var separator = payload.IndexOf('.');
        var header = separator < 0 ? payload : payload[..separator];
        byte[] bytes;
        try
        {
            bytes = Base64Url.DecodeFromChars(header);
        }
        catch (FormatException)
        {
            return false;
        }

        if (bytes.Length < MagicLength + KeyIdLength || !HasMagic(bytes))
        {
            return false;
        }

        keyId = new Guid(bytes.AsSpan(MagicLength, KeyIdLength));
        return true;
    }

    private static bool HasMagic(ReadOnlySpan<byte> bytes) =>
        bytes[0] == 0x09 && bytes[1] == 0xF0
        && ((bytes[2] == 0xC9 && bytes[3] == 0xF0) || (bytes[2] == 0x9D && bytes[3] == 0xF1));
}
