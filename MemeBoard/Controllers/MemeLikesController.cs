using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MemeBoard.Data;
using MemeBoard.Models;
using MemeBoard.Services;

namespace MemeBoard.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/memes/{memeId:guid}/likes")]
public sealed class MemeLikesController(
    MemeBoardDbContext dbContext,
    ICurrentUser currentUser,
    IUserService userService) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Like(Guid memeId, CancellationToken cancellationToken)
    {
        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        if (!await dbContext.Memes.AnyAsync(meme => meme.Id == memeId, cancellationToken))
        {
            return NotFound();
        }

        var user = await userService.GetOrCreateAsync(
            subject,
            string.IsNullOrWhiteSpace(currentUser.Username) ? subject : currentUser.Username,
            cancellationToken);

        if (await dbContext.Likes.AnyAsync(
                like => like.UserId == user.Id && like.MemeId == memeId,
                cancellationToken))
        {
            return Conflict("This meme is already liked by the current user.");
        }

        var like = new Like { UserId = user.Id, MemeId = memeId };
        dbContext.Likes.Add(like);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(like).State = EntityState.Detached;
            if (await dbContext.Likes.AsNoTracking().AnyAsync(
                    existingLike => existingLike.UserId == user.Id && existingLike.MemeId == memeId,
                    cancellationToken))
            {
                return Conflict("This meme is already liked by the current user.");
            }

            throw;
        }

        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpDelete]
    public async Task<IActionResult> Unlike(Guid memeId, CancellationToken cancellationToken)
    {
        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        if (!await dbContext.Memes.AnyAsync(meme => meme.Id == memeId, cancellationToken))
        {
            return NotFound();
        }

        var user = await userService.GetOrCreateAsync(
            subject,
            string.IsNullOrWhiteSpace(currentUser.Username) ? subject : currentUser.Username,
            cancellationToken);
        var like = await dbContext.Likes.SingleOrDefaultAsync(
            item => item.UserId == user.Id && item.MemeId == memeId,
            cancellationToken);

        if (like is not null)
        {
            dbContext.Likes.Remove(like);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return NoContent();
    }
}
