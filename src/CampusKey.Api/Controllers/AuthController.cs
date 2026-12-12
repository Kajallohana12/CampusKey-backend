using System.Security.Claims;
using CampusKey.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CampusKey.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public class AuthController : ApiControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth) => _auth = auth;

    /// <summary>Signs in and returns an access token plus a rotating refresh token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResult>> Login(LoginRequest request, CancellationToken ct) =>
        Ok(await _auth.LoginAsync(request, ClientIp, ClientUserAgent, ct));

    /// <summary>Completes two-factor verification for students and issues tokens.</summary>
    [HttpPost("verify-2fa")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResult>> VerifyTwoFactor(VerifyTwoFactorRequest request, CancellationToken ct) =>
        Ok(await _auth.VerifyTwoFactorAsync(request, ClientIp, ClientUserAgent, ct));

    /// <summary>Resends a two-factor verification code to the student's email.</summary>
    [HttpPost("resend-2fa")]
    [AllowAnonymous]
    public async Task<ActionResult<ResendTwoFactorResult>> ResendTwoFactor(ResendTwoFactorRequest request, CancellationToken ct) =>
        Ok(await _auth.ResendTwoFactorAsync(request, ct));

    /// <summary>Sends a secure password reset link to the user's registered university email.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPasswordReset")]
    public async Task<ActionResult<ForgotPasswordResult>> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct) =>
        Ok(await _auth.ForgotPasswordAsync(request, ResolveResetBaseUrl(), ClientIp, ClientUserAgent, ct));

    /// <summary>Verifies that an email password reset link is valid and not expired.</summary>
    [HttpPost("verify-reset-link")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPasswordReset")]
    public async Task<ActionResult<VerifyResetLinkResult>> VerifyResetLink(VerifyResetLinkRequest request, CancellationToken ct) =>
        Ok(await _auth.VerifyResetLinkAsync(request, ClientIp, ClientUserAgent, ct));

    /// <summary>Completes password reset using the email link token and revokes all prior sessions.</summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthPasswordReset")]
    public async Task<ActionResult<ResetPasswordResult>> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
        Ok(await _auth.ResetPasswordAsync(request, ClientIp, ClientUserAgent, ct));

    private string ResolveResetBaseUrl()
    {
        var host = Request.Host.Value;
        var isLocal = Request.Host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || Request.Host.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase);
        var scheme = isLocal ? Request.Scheme : "https";
        return $"{scheme}://{host}";
    }

    /// <summary>Rotates the refresh token. Reuse of an old token revokes the whole session family.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResult>> Refresh(RefreshRequest request, CancellationToken ct) =>
        Ok(await _auth.RefreshAsync(request.RefreshToken, ClientIp, ClientUserAgent, ct));

    /// <summary>Revokes the supplied refresh token. Idempotent.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }

    /// <summary>Current user, role, department and student profile.</summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<MeResponse>> Me(CancellationToken ct) =>
        Ok(await _auth.GetMeAsync(CurrentUserId, ct));

    /// <summary>Changes the password. Clears the forced-change flag and ends other sessions.</summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await _auth.ChangePasswordAsync(CurrentUserId, request, ct);
        return NoContent();
    }
}
