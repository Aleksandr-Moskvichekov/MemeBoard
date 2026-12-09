namespace MemeBoard.Models;

public sealed class User
{
    public Guid Id { get; set; }
    public string KeycloakId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Meme> Memes { get; set; } = new List<Meme>();
    public ICollection<Like> Likes { get; set; } = new List<Like>();
    public ICollection<Comment> Comments { get; set; } = new List<Comment>();

    public void Anonymize()
    {
        KeycloakId = $"deleted:{Guid.NewGuid():N}";
        Username = "Удалённый пользователь";
    }
}
