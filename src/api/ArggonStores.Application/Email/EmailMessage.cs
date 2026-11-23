namespace ArggonStores.Application.Email;





public sealed class EmailMessage
{
    public required string To { get; init; }
    public required string Subject { get; init; }
    public required string HtmlBody { get; init; }
    public string? TextBody { get; init; }
    public string? FromOverride { get; init; }





    public string? MessageType { get; init; }





    public string? IdempotencyKey { get; init; }




    public Guid? StoreId { get; init; }
}
