namespace MemeBoard.Services;

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    bool IsAdministrator { get; }
    string? Subject { get; }
    string? Username { get; }
}
