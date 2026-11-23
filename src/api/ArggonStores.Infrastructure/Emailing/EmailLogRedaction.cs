using ArggonStores.Application.Email;

namespace ArggonStores.Infrastructure.Emailing;






public static class EmailLogRedaction
{
    public const string UnspecifiedMessageType = "unspecified";


    public static string MaskEmail(string? email) => EmailAddressMasking.Mask(email);


    public static string MessageTypeOrUnspecified(string? messageType) =>
        string.IsNullOrWhiteSpace(messageType) ? UnspecifiedMessageType : messageType.Trim();
}
