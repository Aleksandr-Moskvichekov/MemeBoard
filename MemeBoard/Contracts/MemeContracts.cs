using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace MemeBoard.Contracts;

public sealed class CreateMemeRequest
{
    [FromForm(Name = "title")]
    [Required]
    [StringLength(120)]
    public string Title { get; set; } = string.Empty;

    [FromForm(Name = "file")]
    [Required]
    public IFormFile File { get; set; } = null!;
}

public sealed record MemeResponse(
    Guid Id,
    string Title,
    string AuthorUsername,
    string OriginalFileName,
    string ContentType,
    long FileSize,
    DateTimeOffset CreatedAt,
    int LikeCount,
    int CommentCount,
    bool IsLiked);

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount);

public sealed class CreateCommentRequest
{
    [Required]
    [StringLength(2000)]
    public string Content { get; set; } = string.Empty;

    public Guid? ParentId { get; set; }
}

public sealed record CommentResponse(
    Guid Id,
    Guid? ParentId,
    string Username,
    string Content,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyList<CommentResponse> Replies);
