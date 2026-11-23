namespace ArggonStores.Web.Services.Abstractions;


















public static class DateTimeFormats
{

    public const string ListDateTime = "dd/MM/yyyy HH:mm";

    public const string TimeOnly = "HH:mm";

    public const string DateOnly = "dd/MM/yyyy";

    public const string General = "g";



    public const string ReceiptDateTime = "yyyy-MM-dd HH:mm";
}





public interface IDateTimeZoneService
{





    Task<TimeZoneInfo> GetTargetZoneAsync(Guid storeId, CancellationToken ct = default);





    DateTimeOffset Convert(DateTimeOffset utc, TimeZoneInfo? zone = null);




    string Format(DateTimeOffset utc, string? format = null, TimeZoneInfo? zone = null);
}
