namespace ArggonStores.Domain.Tenancy;








public interface ITenantContext
{

    bool HasStore { get; }


    bool IsPlatform { get; }





    Guid StoreId { get; }







    IDisposable RunAs(Guid storeId, string reason);






    IDisposable RunAsPlatform(string reason);
}
