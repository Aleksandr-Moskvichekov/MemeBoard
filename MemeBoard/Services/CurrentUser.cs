using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace MemeBoard.Services;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public bool IsAdministrator => HasRole("admin");

    public string? Subject =>
        Principal?.FindFirst("sub")?.Value
        ?? Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    public string? Username =>
        Principal?.FindFirst("preferred_username")?.Value
        ?? Principal?.FindFirst("username")?.Value
        ?? Principal?.FindFirst(ClaimTypes.Name)?.Value;

    private bool HasRole(string role)
    {
        var principal = Principal;
        if (principal is null)
        {
            return false;
        }

        if (principal.Claims.Any(claim =>
                (claim.Type == ClaimTypes.Role
                 || claim.Type == "role"
                 || claim.Type == "roles"
                 || claim.Type == "realm_access.roles")
                && claim.Value == role))
        {
            return true;
        }

        foreach (var claim in principal.FindAll("realm_access"))
        {
            try
            {
                using var document = JsonDocument.Parse(claim.Value);
                if (document.RootElement.TryGetProperty("roles", out var roles)
                    && roles.ValueKind == JsonValueKind.Array
                    && roles.EnumerateArray().Any(value => value.GetString() == role))
                {
                    return true;
                }
            }
            catch (JsonException)
            {
                return false;
            }
        }

        return false;
    }
}
