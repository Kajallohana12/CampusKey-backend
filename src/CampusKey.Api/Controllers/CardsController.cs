using System.Security.Claims;
using CampusKey.Api.Authorization;
using CampusKey.Application.Cards;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CampusKey.Api.Controllers;

[Route("api/v1/cards")]
public class CardsController : ApiControllerBase
{
    private readonly ICardService _cards;

    public CardsController(ICardService cards) => _cards = cards;

    /// <summary>Student applies for a digital ID card.</summary>
    [HttpPost("requests")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<CardRequestDto>> Apply(CancellationToken ct)
    {
        var request = await _cards.RequestAsync(CurrentUserId, ClientIp, ClientUserAgent, ct);
        return Created($"/api/v1/cards/requests/{request.Id}", request);
    }

    /// <summary>The student's latest card request and current card state.</summary>
    [HttpGet("requests/me")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<MyCardResponse>> MyRequest(CancellationToken ct) =>
        Ok(await _cards.GetMyCardAsync(CurrentUserId, ct));

    /// <summary>Card requests in the reviewer's department (Super Admin sees all).</summary>
    [HttpGet("requests")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<IReadOnlyList<CardRequestDto>>> ListRequests(
        [FromQuery] string? status,
        CancellationToken ct) =>
        Ok(await _cards.ListRequestsAsync(status, CurrentUserId, ct));

    /// <summary>Approve a pending card request and issue or reissue the card.</summary>
    [HttpPost("requests/{id:guid}/approve")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<CardRequestDto>> Approve(Guid id, CancellationToken ct) =>
        Ok(await _cards.ApproveAsync(id, CurrentUserId, ClientIp, ClientUserAgent, ct));

    /// <summary>Reject a pending card request with a reason.</summary>
    [HttpPost("requests/{id:guid}/reject")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<CardRequestDto>> Reject(
        Guid id,
        RejectCardRequest request,
        CancellationToken ct) =>
        Ok(await _cards.RejectAsync(id, request, CurrentUserId, ClientIp, ClientUserAgent, ct));

    /// <summary>The student's issued card, or their current request state.</summary>
    [HttpGet("me")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<MyCardResponse>> MyCard(CancellationToken ct) =>
        Ok(await _cards.GetMyCardAsync(CurrentUserId, ct));

    /// <summary>Short-lived rotating token plus a PNG data URL for the card QR.</summary>
    [HttpGet("me/qr")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<CardQrResponse>> MyQr(CancellationToken ct) =>
        Ok(await _cards.GetMyQrAsync(CurrentUserId, ct));

    /// <summary>Public verification of a rotating CampusKey QR link or token (rate-limited; returns basic fields, plus admin fields only when validly signed in as SuperAdmin or own-department DepartmentAdmin).</summary>
    [HttpPost("verify")]
    [AllowAnonymous]
    [EnableRateLimiting("PublicCardVerify")]
    public async Task<ActionResult<PublicCardVerifyResult>> VerifyPublic(
        PublicVerifyCardRequest request,
        CancellationToken ct)
    {
        Guid? callerId = null;
        if (User.Identity?.IsAuthenticated == true &&
            !string.Equals(
                User.FindFirstValue("mustChangePassword"),
                "true",
                StringComparison.OrdinalIgnoreCase) &&
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedId))
        {
            callerId = parsedId;
        }

        return Ok(await _cards.VerifyPublicAsync(
            request.Token, callerId, ClientIp, ClientUserAgent, ct));
    }

    /// <summary>Validate a card QR, log the scan (including rejected attempts) and return a generic status.</summary>
    [HttpPost("scan")]
    [Authorize(Policy = Policies.CardScanner)]
    [EnableRateLimiting("CardScan")]
    public async Task<ActionResult<CardScanResult>> Scan(
        ScanCardRequest request,
        CancellationToken ct) =>
        Ok(await _cards.ScanAsync(request, CurrentUserId, ClientIp, ct));

    /// <summary>Recent card scan history (last 20), scoped by caller role.</summary>
    [HttpGet("scans")]
    [Authorize(Policy = Policies.ScanHistoryViewers)]
    public async Task<ActionResult<IReadOnlyList<CardScanHistoryItemDto>>> RecentScans(
        [FromQuery] int limit = 20,
        CancellationToken ct = default) =>
        Ok(await _cards.ListRecentScansAsync(CurrentUserId, limit, ct));

    /// <summary>Revoke an issued card.</summary>
    [HttpPost("{id:guid}/revoke")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<CardDto>> Revoke(
        Guid id,
        RevokeCardRequest request,
        CancellationToken ct) =>
        Ok(await _cards.RevokeAsync(id, request, CurrentUserId, ClientIp, ClientUserAgent, ct));
}
