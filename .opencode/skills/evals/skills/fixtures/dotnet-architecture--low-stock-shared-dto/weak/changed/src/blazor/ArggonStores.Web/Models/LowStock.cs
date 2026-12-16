namespace ArggonStores.Web.Models;
public class LowStockAlertResponse { public Guid Id { get; set; } public decimal Stock { get; set; } }
public class LowStockAlertRequest { public Guid ProductId { get; set; } }
