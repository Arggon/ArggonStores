namespace Orders.Domain;

public class Order
{
    public Guid Id { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
