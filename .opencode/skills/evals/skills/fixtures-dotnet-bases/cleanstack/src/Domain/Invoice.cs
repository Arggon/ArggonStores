namespace Clean.Domain;

public class Invoice
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public decimal Amount { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
