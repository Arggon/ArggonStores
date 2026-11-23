namespace ArggonStores.Web.Services.Abstractions;









public interface ICrossTabLockService
{








    Task<T> ExecuteWithLockAsync<T>(string name, Func<Task<T>> work);
}
