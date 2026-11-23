namespace ArggonStores.Application.Stores;








public class ShiftQueryParameters
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public Guid? CashierId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}
