namespace MemeBoard.Models;

public sealed class Like
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid MemeId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public User User { get; set; } = null!;
    public Meme Meme { get; set; } = null!;
}
