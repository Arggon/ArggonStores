namespace ArggonStores.Application.Stores;

/// <summary>
/// Shift-history filters. <see cref="From"/>/<see cref="To"/> follow the
/// sales-history convention: the bounds are UTC instants and a date-only
/// <see cref="To"/> covers the whole UTC day (inclusive). Clients may send them
/// as dates or date-times, with or without a UTC designator — see
/// <c>CashShiftRepository</c> for the normalization.
/// </summary>
public class ShiftQueryParameters
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public Guid? CashierId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}
