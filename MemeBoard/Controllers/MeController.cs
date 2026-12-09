using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MemeBoard.Contracts;
using MemeBoard.Data;
using MemeBoard.Services;

namespace MemeBoard.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/me")]
public sealed class MeController(
    ICurrentUser currentUser,
    IUserService userService,
    MemeBoardDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<MeResponse>> Get(CancellationToken cancellationToken)
    {
        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        var username = currentUser.Username;
        if (string.IsNullOrWhiteSpace(username))
        {
            username = subject;
        }

        var user = await userService.GetOrCreateAsync(subject, username, cancellationToken);

        return Ok(new MeResponse(user.Id, user.Username, user.CreatedAt));
    }

    [HttpGet("likes")]
    public async Task<ActionResult<PagedResponse<MemeResponse>>> GetLikedMemes(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return BadRequest("page must be positive and pageSize must be between 1 and 100.");
        }

        var offset = ((long)page - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            return BadRequest("The requested page is too large.");
        }

        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        var username = currentUser.Username;
        if (string.IsNullOrWhiteSpace(username))
        {
            username = subject;
        }

        var user = await userService.GetOrCreateAsync(subject, username, cancellationToken);
        var query = dbContext.Likes
            .AsNoTracking()
            .Where(like => like.UserId == user.Id);
        var totalCount = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(like => like.CreatedAt)
            .ThenByDescending(like => like.MemeId)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(like => new MemeResponse(
                like.Meme.Id,
                like.Meme.Title,
                like.Meme.Author.Username,
                like.Meme.OriginalFileName,
                like.Meme.ContentType,
                like.Meme.FileSize,
                like.Meme.CreatedAt,
                like.Meme.Likes.Count,
                like.Meme.Comments.Count,
                true))
            .ToListAsync(cancellationToken);

        return Ok(new PagedResponse<MemeResponse>(items, page, pageSize, totalCount));
    }

    [HttpGet("memes")]
    public async Task<ActionResult<PagedResponse<MemeResponse>>> GetMyMemes(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return BadRequest("page must be positive and pageSize must be between 1 and 100.");
        }

        var offset = ((long)page - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            return BadRequest("The requested page is too large.");
        }

        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        var username = currentUser.Username;
        if (string.IsNullOrWhiteSpace(username))
        {
            username = subject;
        }

        var user = await userService.GetOrCreateAsync(subject, username, cancellationToken);
        var query = dbContext.Memes
            .AsNoTracking()
            .Where(meme => meme.AuthorId == user.Id);
        var totalCount = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(meme => meme.CreatedAt)
            .ThenByDescending(meme => meme.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(meme => new MemeResponse(
                meme.Id,
                meme.Title,
                meme.Author.Username,
                meme.OriginalFileName,
                meme.ContentType,
                meme.FileSize,
                meme.CreatedAt,
                meme.Likes.Count,
                meme.Comments.Count,
                meme.Likes.Any(like => like.UserId == user.Id)))
            .ToListAsync(cancellationToken);

        return Ok(new PagedResponse<MemeResponse>(items, page, pageSize, totalCount));
    }
}
