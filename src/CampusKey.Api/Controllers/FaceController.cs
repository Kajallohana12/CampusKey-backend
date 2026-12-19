using CampusKey.Api.Authorization;
using CampusKey.Application.Face;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CampusKey.Api.Controllers;

[Route("api/v1/face")]
public class FaceController : ApiControllerBase
{
    private readonly IFaceService _face;

    public FaceController(IFaceService face) => _face = face;

    /// <summary>Enrolment state, model information, re-enrollment approval state and recent attempt summary.</summary>
    [HttpGet("status")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<FaceStatusResponse>> Status(CancellationToken ct) =>
        Ok(await _face.GetStatusAsync(CurrentUserId, ct));

    /// <summary>Last ten face verification attempts for the signed-in student.</summary>
    [HttpGet("attempts")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<IReadOnlyList<FaceAttemptDto>>> Attempts(CancellationToken ct) =>
        Ok(await _face.GetRecentAttemptsAsync(CurrentUserId, ct));

    /// <summary>
    /// Issues a single-use, time-limited challenge. Every register or verify
    /// request must consume a fresh challenge, preventing request replay.
    /// </summary>
    [HttpPost("challenge")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<FaceChallengeResponse>> Challenge(CancellationToken ct) =>
        Ok(await _face.IssueChallengeAsync(CurrentUserId, ct));

    /// <summary>Enrol the student's face (first time) or replace it after administrator approval.</summary>
    [HttpPost("register")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<FaceRegisterResult>> Register(
        RegisterFaceRequest request,
        CancellationToken ct) =>
        Ok(await _face.RegisterAsync(
            CurrentUserId,
            request,
            ClientIp,
            ClientUserAgent,
            ct));

    /// <summary>1:1 face verification against the enrolled embedding.</summary>
    [HttpPost("verify")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<FaceVerifyResult>> Verify(
        VerifyFaceRequest request,
        CancellationToken ct) =>
        Ok(await _face.VerifyAsync(
            CurrentUserId,
            request,
            ClientIp,
            DeviceInfo,
            ct));

    /// <summary>Student requests administrator permission to re-enroll their face.</summary>
    [HttpPost("reenroll-requests")]
    [Authorize(Policy = Policies.Student)]
    public async Task<ActionResult<FaceReenrollmentRequestDto>> RequestReenrollment(
        CreateFaceReenrollmentRequest request,
        CancellationToken ct) =>
        Ok(await _face.RequestReenrollmentAsync(
            CurrentUserId,
            request,
            ClientIp,
            ClientUserAgent,
            ct));

    /// <summary>List student face re-enrollment requests in the administrator's scope.</summary>
    [HttpGet("reenroll-requests")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<IReadOnlyList<FaceReenrollmentRequestDto>>> ListReenrollmentRequests(
        [FromQuery] string? status,
        CancellationToken ct) =>
        Ok(await _face.ListReenrollmentRequestsAsync(status, CurrentUserId, ct));

    /// <summary>Approve a pending face re-enrollment request (grants one-time re-enrollment).</summary>
    [HttpPost("reenroll-requests/{studentUserId:guid}/approve")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<FaceReenrollmentRequestDto>> ApproveReenrollment(
        Guid studentUserId,
        CancellationToken ct) =>
        Ok(await _face.ApproveReenrollmentAsync(
            studentUserId,
            CurrentUserId,
            ClientIp,
            ClientUserAgent,
            ct));

    /// <summary>Reject a pending face re-enrollment request with a reason.</summary>
    [HttpPost("reenroll-requests/{studentUserId:guid}/reject")]
    [Authorize(Policy = Policies.StudentCardManagers)]
    public async Task<ActionResult<FaceReenrollmentRequestDto>> RejectReenrollment(
        Guid studentUserId,
        RejectFaceReenrollmentRequest request,
        CancellationToken ct) =>
        Ok(await _face.RejectReenrollmentAsync(
            studentUserId,
            request,
            CurrentUserId,
            ClientIp,
            ClientUserAgent,
            ct));

    private string? DeviceInfo
    {
        get
        {
            var value = Request.Headers["X-Device-Info"].ToString();
            if (string.IsNullOrWhiteSpace(value))
            {
                value = ClientUserAgent ?? string.Empty;
            }

            return value.Length > 256 ? value[..256] : value is { Length: > 0 } ? value : null;
        }
    }
}
