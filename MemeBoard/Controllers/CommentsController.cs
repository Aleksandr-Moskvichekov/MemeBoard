using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MemeBoard.Data;
using MemeBoard.Services;

namespace MemeBoard.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/comments")]
public sealed class CommentsController(
    MemeBoardDbContext dbContext,
    ICurrentUser currentUser,
    IUserService userService) : ControllerBase
{
    private const string DeletedCommentText = "Комментарий удалён";

    [HttpDelete("{commentId:guid}")]
    public async Task<IActionResult> Delete(Guid commentId, CancellationToken cancellationToken)
    {
        var comment = await dbContext.Comments
            .SingleOrDefaultAsync(item => item.Id == commentId, cancellationToken);
        if (comment is null)
        {
            return NotFound();
        }

        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        var user = await userService.GetOrCreateAsync(
            subject,
            string.IsNullOrWhiteSpace(currentUser.Username) ? subject : currentUser.Username,
            cancellationToken);
        if (comment.UserId != user.Id && !currentUser.IsAdministrator)
        {
            return Forbid();
        }

        if (comment.Content != DeletedCommentText)
        {
            comment.Content = DeletedCommentText;
            comment.UpdatedAt = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return NoContent();
    }
}
