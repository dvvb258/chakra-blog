using System.Security.Claims;
using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Chakra.BuildingBlocks.Web.Identity;

/// <summary>
/// Reads authenticated user identity from <see cref="HttpContext"/> claims.
/// </summary>
public sealed class CurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="CurrentUser"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">HTTP context accessor.</param>
    public CurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public long UserId
    {
        get
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            var value = principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                        ?? principal?.FindFirstValue("sub");

            return long.TryParse(value, out var id) ? id : 0;
        }
    }

    /// <inheritdoc />
    public string Username
    {
        get
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            return principal?.FindFirstValue(ClaimTypes.Name)
                   ?? principal?.FindFirstValue("name")
                   ?? string.Empty;
        }
    }

    /// <inheritdoc />
    public bool IsAuthenticated =>
        _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated ?? false;

    /// <inheritdoc />
    public bool IsInRole(string role)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user is null || string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        return user.IsInRole(role.Trim());
    }
}
