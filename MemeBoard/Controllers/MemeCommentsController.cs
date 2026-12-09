using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MemeBoard.Contracts;
using MemeBoard.Data;
using MemeBoard.Models;
using MemeBoard.Services;

namespace MemeBoard.Controllers;

[ApiController]
[Route("api/v1/memes/{memeId:guid}/comments")]
public sealed class MemeCommentsController(
    MemeBoardDbContext dbContext,
    ICurrentUser currentUser,
    IUserService userService) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CommentResponse>>> GetAll(
        Guid memeId,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.Memes.AnyAsync(meme => meme.Id == memeId, cancellationToken))
        {
            return NotFound();
        }

        var comments = await dbContext.Comments
            .AsNoTracking()
            .Where(comment => comment.MemeId == memeId)
            .OrderBy(comment => comment.CreatedAt)
            .ThenBy(comment => comment.Id)
            .Select(comment => new
            {
                comment.Id,
                comment.ParentId,
                Username = comment.User.Username,
                comment.Content,
                comment.CreatedAt,
                comment.UpdatedAt
            })
            .ToListAsync(cancellationToken);

        var nodes = new Dictionary<Guid, CommentResponse>();
        var replies = new Dictionary<Guid, List<CommentResponse>>();
        foreach (var comment in comments)
        {
            var childComments = new List<CommentResponse>();
            replies.Add(comment.Id, childComments);
            nodes.Add(comment.Id, new CommentResponse(
                comment.Id,
                comment.ParentId,
                comment.Username,
                comment.Content,
                comment.CreatedAt,
                comment.UpdatedAt,
                childComments));
        }

        var roots = new List<CommentResponse>();
        foreach (var comment in comments)
        {
            if (comment.ParentId is Guid parentId)
            {
                replies[parentId].Add(nodes[comment.Id]);
            }
            else
            {
                roots.Add(nodes[comment.Id]);
            }
        }

        return Ok(roots);
    }

    [Authorize]
    [HttpPost]
    public async Task<ActionResult<CommentResponse>> Create(
        Guid memeId,
        [FromBody] CreateCommentRequest request,
        CancellationToken cancellationToken)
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

        var content = request.Content.Trim();
        if (string.IsNullOrWhiteSpace(content) || content.Length > 2000)
        {
            return BadRequest("Comment must contain between 1 and 2000 characters.");
        }

        if (request.ParentId is Guid parentId)
        {
            var parent = await dbContext.Comments
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    comment => comment.Id == parentId && comment.MemeId == memeId,
                    cancellationToken);
            if (parent is null)
            {
                var parentExists = await dbContext.Comments
                    .AsNoTracking()
                    .AnyAsync(comment => comment.Id == parentId, cancellationToken);
                return parentExists
                    ? BadRequest("Parent comment must belong to the same meme.")
                    : NotFound("Parent comment was not found.");
            }

            var parentDepth = 1;
            while (parent.ParentId is Guid ancestorId)
            {
                parentDepth++;
                parent = await dbContext.Comments
                    .AsNoTracking()
                    .SingleAsync(
                        comment => comment.Id == ancestorId && comment.MemeId == memeId,
                        cancellationToken);
            }

            if (parentDepth >= 5)
            {
                return BadRequest("Maximum comment nesting depth is 5.");
            }
        }

        var user = await userService.GetOrCreateAsync(
            subject,
            string.IsNullOrWhiteSpace(currentUser.Username) ? subject : currentUser.Username,
            cancellationToken);
        var comment = new Comment
        {
            UserId = user.Id,
            MemeId = memeId,
            ParentId = request.ParentId,
            Content = content
        };

        dbContext.Comments.Add(comment);
        await dbContext.SaveChangesAsync(cancellationToken);

        var response = new CommentResponse(
            comment.Id,
            comment.ParentId,
            user.Username,
            comment.Content,
            comment.CreatedAt,
            comment.UpdatedAt,
            Array.Empty<CommentResponse>());

        return Created($"/api/v1/memes/{memeId}/comments", response);
    }
}
