using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.Modules.System.Application.Auth;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Chakra.Modules.System.Controllers;

/// <summary>HTTP body payload for login requests.</summary>
public sealed record LoginBody(string Username, string Password);

/// <summary>HTTP body payload for refresh token requests.</summary>
public sealed record RefreshTokenBody(string RefreshToken);

/// <summary>HTTP body payload for logout requests.</summary>
public sealed record LogoutBody(string? RefreshToken = null);

/// <summary>HTTP body payload for password change requests.</summary>
public sealed record ChangePasswordBody(string CurrentPassword, string NewPassword);

/// <summary>
/// Authentication and current-user session endpoints.
/// </summary>
[Route("api/auth")]
public sealed class AuthController(ISender sender, ICurrentUser currentUser) : BaseApiController
{
    private const string AuthRateLimitPolicy = "auth-ip-limit";

    /// <summary>Authenticates a user and issues access and refresh tokens.</summary>
    /// <param name="body">Login credentials.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Token pair and user summary.</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimitPolicy)]
    public async Task<IActionResult> Login([FromBody] LoginBody body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new LoginCommand(body.Username, body.Password), cancellationToken));

    /// <summary>Rotates a valid refresh token and returns a new token pair.</summary>
    /// <param name="body">Refresh token payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rotated token pair and user summary.</returns>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimitPolicy)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenBody body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new RefreshTokenCommand(body.RefreshToken), cancellationToken));

    /// <summary>
    /// Logs out the current user. Providing <c>refreshToken</c> revokes only that session family;
    /// omitting it revokes all active refresh tokens and invalidates all active access tokens across devices.
    /// </summary>
    /// <param name="body">Optional refresh token payload to revoke a single session.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout([FromBody] LogoutBody? body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(new LogoutCommand(currentUser.UserId, body?.RefreshToken), cancellationToken));

    /// <summary>Changes the authenticated user's password and revokes active sessions.</summary>
    /// <param name="body">Password change payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Empty success envelope.</returns>
    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting(AuthRateLimitPolicy)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordBody body, CancellationToken cancellationToken)
        => FromResult(await sender.Send(
            new ChangePasswordCommand(currentUser.UserId, body.CurrentPassword, body.NewPassword),
            cancellationToken));

    /// <summary>Returns the current authenticated user's profile, permissions, and dynamic navigation tree.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Authenticated user profile DTO.</returns>
    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
        => FromResult(await sender.Send(new GetCurrentUserProfileQuery(currentUser.UserId), cancellationToken));
}
