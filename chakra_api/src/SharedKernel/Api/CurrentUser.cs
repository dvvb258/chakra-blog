using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using SharedKernel.Application;

namespace SharedKernel.Api;

/// <summary>
/// Reads authenticated user context from <see cref="HttpContext"/> claims.
/// </summary>
public class CurrentUser : ICurrentUser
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
            var value = _httpContextAccessor.HttpContext?.User
                .FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? _httpContextAccessor.HttpContext?.User
                .FindFirst("sub")?.Value
                ?? _httpContextAccessor.HttpContext?.User
                .FindFirst("nameid")?.Value
                ?? _httpContextAccessor.HttpContext?.User
                .FindFirst("id")?.Value;

            return long.TryParse(value, out var id) ? id : 0;
        }
    }

    /// <inheritdoc />
    public string Username =>
        _httpContextAccessor.HttpContext?.User
            .FindFirst(ClaimTypes.Name)?.Value
        ?? _httpContextAccessor.HttpContext?.User
            .FindFirst("unique_name")?.Value
        ?? _httpContextAccessor.HttpContext?.User
            .FindFirst("name")?.Value
        ?? string.Empty;

    /// <inheritdoc />
    public bool IsAuthenticated =>
        _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated ?? false;

    /// <inheritdoc />
    public bool IsInRole(string role)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        if (user == null || string.IsNullOrWhiteSpace(role))
        {
            return false;
        }

        if (user.IsInRole(role))
        {
            return true;
        }

        var normalizedRole = role.Trim();
        return user.Claims.Any(c =>
            (c.Type == ClaimTypes.Role || c.Type == "role") &&
            string.Equals(c.Value, normalizedRole, StringComparison.OrdinalIgnoreCase));
    }
}
