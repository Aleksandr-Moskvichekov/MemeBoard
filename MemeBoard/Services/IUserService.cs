using MemeBoard.Models;

namespace MemeBoard.Services;

public interface IUserService
{
    Task<User> GetOrCreateAsync(string keycloakId, string username, CancellationToken cancellationToken);
}
