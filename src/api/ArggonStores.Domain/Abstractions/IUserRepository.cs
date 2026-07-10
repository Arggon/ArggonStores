using ArggonStores.Domain.Entities;

namespace ArggonStores.Domain.Abstractions;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
}
