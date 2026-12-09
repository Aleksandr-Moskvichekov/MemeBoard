namespace MemeBoard.Contracts;

public sealed record MeResponse(Guid Id, string Username, DateTimeOffset CreatedAt);
