using Microsoft.EntityFrameworkCore;
using MemeBoard.Data;
using MemeBoard.Models;

namespace MemeBoard.Services;

public sealed class UserService(MemeBoardDbContext dbContext) : IUserService
{
    public async Task<User> GetOrCreateAsync(
        string keycloakId,
        string username,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keycloakId);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);

        var user = await dbContext.Users
            .SingleOrDefaultAsync(user => user.KeycloakId == keycloakId, cancellationToken);

        if (user is not null)
        {
            return user;
        }

        user = new User
        {
            KeycloakId = keycloakId,
            Username = username
        };

        dbContext.Users.Add(user);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return user;
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(user).State = EntityState.Detached;

            var concurrentlyCreatedUser = await dbContext.Users
                .AsNoTracking()
                .SingleOrDefaultAsync(existingUser => existingUser.KeycloakId == keycloakId, cancellationToken);

            if (concurrentlyCreatedUser is not null)
            {
                return concurrentlyCreatedUser;
            }

            throw;
        }
    }
}
