using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MemeBoard.Contracts;
using MemeBoard.Data;
using MemeBoard.Models;
using MemeBoard.Services;
using S3Storage;

namespace MemeBoard.Controllers;

[ApiController]
[Route("api/v1/memes")]
public sealed class MemesController(
    MemeBoardDbContext dbContext,
    IS3Client storageClient,
    IConfiguration configuration,
    ICurrentUser currentUser,
    IUserService userService,
    ILogger<MemesController> logger) : ControllerBase
{
    private const long MaxUploadSize = 10 * 1024 * 1024;
    private const long MaxMultipartSize = MaxUploadSize + 64 * 1024;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<PagedResponse<MemeResponse>>> GetAll(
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

        var likedByUserId = await GetLikedByUserIdAsync(cancellationToken);
        var query = dbContext.Memes.AsNoTracking();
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
                meme.Likes.Any(like => like.UserId == likedByUserId)))
            .ToListAsync(cancellationToken);

        return Ok(new PagedResponse<MemeResponse>(items, page, pageSize, totalCount));
    }

    [AllowAnonymous]
    [HttpGet("{memeId:guid}")]
    public async Task<ActionResult<MemeResponse>> GetById(Guid memeId, CancellationToken cancellationToken)
    {
        var likedByUserId = await GetLikedByUserIdAsync(cancellationToken);
        var meme = await dbContext.Memes
            .AsNoTracking()
            .Where(item => item.Id == memeId)
            .Select(item => new MemeResponse(
                item.Id,
                item.Title,
                item.Author.Username,
                item.OriginalFileName,
                item.ContentType,
                item.FileSize,
                item.CreatedAt,
                item.Likes.Count,
                item.Comments.Count,
                item.Likes.Any(like => like.UserId == likedByUserId)))
            .SingleOrDefaultAsync(cancellationToken);

        return meme is null ? NotFound() : Ok(meme);
    }

    [AllowAnonymous]
    [HttpGet("{memeId:guid}/image")]
    public async Task<IActionResult> GetImage(Guid memeId, CancellationToken cancellationToken)
    {
        try
        {
            var meme = await dbContext.Memes
                .AsNoTracking()
                .Where(item => item.Id == memeId)
                .Select(item => new { item.ObjectKey, item.ContentType })
                .SingleOrDefaultAsync(cancellationToken);

            if (meme is null)
            {
                return NotFound();
            }

            var bucketName = configuration["ObjectStorage:Bucket"] ?? "memes";

            try
            {
                var bytes = await storageClient.DownloadBytesAsync(bucketName, meme.ObjectKey);
                return File(bytes, meme.ContentType);
            }
            catch (S3Exception exception) when (IsObjectNotFound(exception))
            {
                return NotFound();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("Image request for meme {MemeId} was canceled.", memeId);
            throw;
        }
    }

    [Authorize]
    [HttpPost]
    [RequestSizeLimit(MaxMultipartSize)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxMultipartSize)]
    public async Task<ActionResult<MemeResponse>> Create(
        [FromForm] CreateMemeRequest request,
        CancellationToken cancellationToken)
    {
        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Unauthorized();
        }

        if (request.File.Length is <= 0 or > MaxUploadSize)
        {
            return BadRequest("File size must be between 1 byte and 10 MiB.");
        }

        var title = request.Title.Trim();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 120)
        {
            return BadRequest("Title must contain between 1 and 120 characters.");
        }

        await using var fileStream = request.File.OpenReadStream();
        await using var content = new MemoryStream((int)request.File.Length);
        await fileStream.CopyToAsync(content, cancellationToken);

        var contentType = DetectContentType(content.GetBuffer().AsSpan(0, (int)content.Length));
        if (contentType is null)
        {
            return BadRequest("Only JPEG, PNG and WebP images are supported.");
        }

        var extension = contentType switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => throw new InvalidOperationException("Unsupported verified content type.")
        };
        var objectKey = $"{Guid.NewGuid():N}{extension}";
        var originalFileName = Path.GetFileName(request.File.FileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(originalFileName))
        {
            originalFileName = $"image{extension}";
        }

        if (originalFileName.Length > 255)
        {
            originalFileName = originalFileName[..255];
        }

        var user = await userService.GetOrCreateAsync(
            subject,
            string.IsNullOrWhiteSpace(currentUser.Username) ? subject : currentUser.Username,
            cancellationToken);
        var bucketName = configuration["ObjectStorage:Bucket"] ?? "memes";

        content.Position = 0;
        await storageClient.UploadAsync(bucketName, objectKey, content, contentType);

        var meme = new Meme
        {
            AuthorId = user.Id,
            Title = title,
            ObjectKey = objectKey,
            OriginalFileName = originalFileName,
            ContentType = contentType,
            FileSize = content.Length
        };

        dbContext.Memes.Add(meme);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await storageClient.DeleteObjectAsync(bucketName, objectKey);
            }
            catch (S3Exception cleanupException)
            {
                logger.LogError(cleanupException, "Could not remove orphaned RustFS object {ObjectKey}.", objectKey);
            }

            throw;
        }

        var response = new MemeResponse(
            meme.Id,
            meme.Title,
            user.Username,
            meme.OriginalFileName,
            meme.ContentType,
            meme.FileSize,
            meme.CreatedAt,
            0,
            0,
            false);

        return CreatedAtAction(nameof(GetById), new { memeId = meme.Id }, response);
    }

    [Authorize]
    [HttpDelete("{memeId:guid}")]
    public async Task<IActionResult> Delete(Guid memeId, CancellationToken cancellationToken)
    {
        var meme = await dbContext.Memes
            .SingleOrDefaultAsync(item => item.Id == memeId, cancellationToken);
        if (meme is null)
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
        if (meme.AuthorId != user.Id && !currentUser.IsAdministrator)
        {
            return Forbid();
        }

        var bucketName = configuration["ObjectStorage:Bucket"] ?? "memes";
        try
        {
            await storageClient.DeleteObjectAsync(bucketName, meme.ObjectKey);
        }
        catch (S3Exception exception) when (IsObjectNotFound(exception))
        {
        }

        dbContext.Memes.Remove(meme);
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (header.Length >= PngSignature.Length && header[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return "image/png";
        }

        if (header.Length >= 12
            && header[..4].SequenceEqual("RIFF"u8)
            && header.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }

    private async Task<Guid> GetLikedByUserIdAsync(CancellationToken cancellationToken)
    {
        var subject = currentUser.Subject;
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(subject))
        {
            return Guid.Empty;
        }

        return await dbContext.Users
            .AsNoTracking()
            .Where(user => user.KeycloakId == subject)
            .Select(user => user.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static bool IsObjectNotFound(S3Exception exception) =>
        exception.Message.Contains("404", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("NoSuchKey", StringComparison.OrdinalIgnoreCase);
}
