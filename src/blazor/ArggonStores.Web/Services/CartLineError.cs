namespace ArggonStores.Web.Services;











public sealed record CartLineError(string Code, string DisplayMessage, decimal? ServerQuantity);
