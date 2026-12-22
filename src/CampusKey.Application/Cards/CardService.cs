using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CampusKey.Application.Abstractions;
using CampusKey.Application.Common;
using CampusKey.Domain.Entities;
using CampusKey.Domain.Enums;

namespace CampusKey.Application.Cards;

public interface ICardService
{
    Task<CardRequestDto> RequestAsync(
        Guid studentId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<MyCardResponse> GetMyCardAsync(Guid studentId, CancellationToken ct = default);

    Task<CardQrResponse> GetMyQrAsync(Guid studentId, CancellationToken ct = default);

    Task<AdminStudentCardPreviewDto> GetAdminCardPreviewAsync(
        Guid studentId,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<AdminStudentCardPreviewDto> IssueCardForStudentAsync(
        Guid studentId,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<IReadOnlyList<CardRequestDto>> ListRequestsAsync(
        string? status,
        Guid reviewerId,
        CancellationToken ct = default);

    Task<CardRequestDto> ApproveAsync(
        Guid requestId,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<CardRequestDto> RejectAsync(
        Guid requestId,
        RejectCardRequest request,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<CardDto> RevokeAsync(
        Guid cardId,
        RevokeCardRequest request,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<CardScanResult> ScanAsync(
        ScanCardRequest request,
        Guid scannerId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<PublicCardVerifyResult> VerifyPublicAsync(
        string? rawToken,
        Guid? callerUserId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default);

    Task<IReadOnlyList<CardScanHistoryItemDto>> ListRecentScansAsync(
        Guid callerId,
        int limit = 20,
        CancellationToken ct = default);
}

/// <summary>
/// Digital card application, Department Admin approval, rotating signed QR
/// tokens and scan logging. Face verification is intentionally not part of this
/// service; it will gate card sessions in the face module.
/// </summary>
public sealed class CardService : ICardService
{
    public const int QrLifetimeSeconds = 60;

    private const int CardLifetimeYears = 4;
    private const int MaxFutureSkewSeconds = 5;
    private const string OutcomeValid = "Valid";
    private const string OutcomeExpired = "Expired";
    private const string OutcomeRevoked = "Revoked";
    private const string OutcomeInvalid = "Invalid";
    private const string CardNumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly ICardRepository _cards;
    private readonly IUserRepository _users;
    private readonly IFaceRepository _face;
    private readonly INotificationRepository _notifications;
    private readonly IAuditLogRepository _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IQrCodeGenerator _qr;
    private readonly CardOptions _options;
    private readonly TimeProvider _clock;

    public CardService(
        ICardRepository cards,
        IUserRepository users,
        IFaceRepository face,
        INotificationRepository notifications,
        IAuditLogRepository audit,
        IUnitOfWork unitOfWork,
        IQrCodeGenerator qr,
        CardOptions options,
        TimeProvider clock)
    {
        _cards = cards;
        _users = users;
        _face = face;
        _notifications = notifications;
        _audit = audit;
        _unitOfWork = unitOfWork;
        _qr = qr;
        _options = options ?? new CardOptions();
        _clock = clock;
    }

    public async Task<CardRequestDto> RequestAsync(
        Guid studentId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var student = await LoadStudentAsync(studentId, ct);

        if (student.DepartmentId is null && student.StudentProfile?.DepartmentId is null)
        {
            throw AppException.Validation(
                "DEPARTMENT_REQUIRED",
                "Your account needs a department before you can request a digital card.");
        }

        var card = await _cards.GetCardByStudentIdAsync(studentId, ct);
        if (card is not null && EffectiveStatus(card, now) == CardStatus.Active)
        {
            throw AppException.Conflict(
                "CARD_ALREADY_ACTIVE",
                "You already have an active CampusKey digital card.");
        }

        var pending = await _cards.GetPendingRequestForStudentAsync(studentId, ct);
        if (pending is not null)
        {
            throw AppException.Conflict(
                "CARD_REQUEST_PENDING",
                "Your digital card request is already waiting for approval.");
        }

        var request = new CardRequest
        {
            StudentUserId = student.Id,
            Student = student,
            Status = CardRequestStatus.Pending,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await _cards.AddRequestAsync(request, ct);
        await _audit.AddAsync(Audit(
            student.Id, "card.requested", request.Id, ipAddress, userAgent, now), ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return MapRequest(request, card, now);
    }

    public async Task<MyCardResponse> GetMyCardAsync(
        Guid studentId,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var student = await LoadStudentAsync(studentId, ct);
        var card = await _cards.GetCardByStudentIdAsync(studentId, ct);
        var request = await _cards.GetLatestRequestForStudentAsync(studentId, ct);

        var status = "NotRequested";
        if (card is not null)
        {
            status = EffectiveStatus(card, now).ToString();
        }
        else if (request is not null)
        {
            status = request.Status == CardRequestStatus.Pending
                ? "Pending"
                : request.Status == CardRequestStatus.Rejected
                    ? "Rejected"
                    : "Approved";
        }

        var canRequest = status is "NotRequested" or "Rejected" or "Expired" or "Revoked";

        return new MyCardResponse(
            status,
            request is null ? null : MapRequest(request, card, now),
            card is null ? null : MapCard(card, now),
            canRequest,
            student.FullName ?? student.Username,
            student.StudentProfile?.RegNo ?? student.Username,
            student.Department?.Name);
    }

    public async Task<CardQrResponse> GetMyQrAsync(
        Guid studentId,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        await LoadStudentAsync(studentId, ct);
        var card = await _cards.GetCardByStudentIdAsync(studentId, ct)
            ?? throw AppException.NotFound("Digital card");

        if (EffectiveStatus(card, now) != CardStatus.Active)
        {
            throw AppException.Conflict(
                "CARD_NOT_ACTIVE",
                "Your digital card is not active. Request a new card or contact your department.");
        }

        var (token, expiresAt) = CreateToken(card, now);
        var verifyUrl = $"{_options.NormalizedVerifyBaseUrl}/verify?t={Uri.EscapeDataString(token)}";
        return new CardQrResponse(
            token,
            expiresAt,
            _qr.GeneratePngDataUrl(verifyUrl),
            card.CardNumber);
    }

    public async Task<AdminStudentCardPreviewDto> GetAdminCardPreviewAsync(
        Guid studentId,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var reviewer = await LoadReviewerAsync(reviewerId, ct);
        var student = await _users.GetStudentByIdAsync(studentId, ct)
            ?? throw AppException.NotFound("Student");

        EnsureCanManageStudent(reviewer, student);

        var card = await _cards.GetCardByStudentIdAsync(student.Id, ct);
        var pendingRequest = card is null
            ? await _cards.GetPendingRequestForStudentAsync(student.Id, ct)
            : null;
        var hasFace = await _face.HasActiveEmbeddingAsync(student.Id, ct);

        var preview = MapAdminPreview(student, card, pendingRequest, hasFace, now);

        await _audit.AddAsync(new AuditLog
        {
            UserId = reviewer.Id,
            Action = "card.preview.viewed",
            Entity = nameof(DigitalCard),
            EntityId = student.Id.ToString(),
            MetadataJson = JsonSerializer.Serialize(new
            {
                studentId = student.Id,
                cardStatus = preview.CardStatus,
            }),
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return preview;
    }

    public async Task<AdminStudentCardPreviewDto> IssueCardForStudentAsync(
        Guid studentId,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var reviewer = await LoadReviewerAsync(reviewerId, ct);
        var student = await _users.GetStudentByIdAsync(studentId, ct)
            ?? throw AppException.NotFound("Student");

        EnsureCanManageStudent(reviewer, student);

        if (student.DepartmentId is null && student.StudentProfile?.DepartmentId is null)
        {
            throw AppException.Validation(
                "DEPARTMENT_REQUIRED",
                "This student must be assigned to a department before a digital card can be issued.");
        }

        // Single Serializable transaction guarantees at most one Active card and
        // ensures concurrent/repeated requests return 409 Conflict instead of 500.
        var issuedCard = await _unitOfWork.ExecuteInTransactionAsync(async innerCt =>
        {
            var existing = await _cards.GetCardByStudentIdAsync(student.Id, innerCt);
            if (existing is not null && EffectiveStatus(existing, now) == CardStatus.Active)
            {
                throw AppException.Conflict(
                    "CARD_ALREADY_ACTIVE",
                    "This student already has an active digital card.");
            }

            var card = await CreateOrReissueCardAsync(student, existing, now, innerCt);

            var pending = await _cards.GetPendingRequestForStudentAsync(student.Id, innerCt);
            if (pending is not null)
            {
                pending.Status = CardRequestStatus.Approved;
                pending.ReviewedByUserId = reviewer.Id;
                pending.ReviewedAtUtc = now;
                pending.RejectionReason = null;
                pending.UpdatedAtUtc = now;
                _cards.UpdateRequest(pending);
            }

            await _notifications.AddAsync(new Notification
            {
                UserId = student.Id,
                Title = "Digital card issued",
                Body = $"Your CampusKey digital card {card.CardNumber} has been issued by an administrator. "
                    + "Complete face verification in the app to activate your live rotating QR pass.",
                Type = NotificationType.Approval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            }, innerCt);

            await _audit.AddAsync(new AuditLog
            {
                UserId = reviewer.Id,
                Action = "card.issued_by_admin",
                Entity = nameof(DigitalCard),
                EntityId = student.Id.ToString(),
                MetadataJson = JsonSerializer.Serialize(new
                {
                    studentId = student.Id,
                    cardId = card.Id,
                    cardNumber = card.CardNumber,
                }),
                IpAddress = ipAddress,
                UserAgent = userAgent,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            }, innerCt);

            await _unitOfWork.SaveChangesAsync(innerCt);
            return card;
        }, IsolationLevel.Serializable, ct);

        var hasFace = await _face.HasActiveEmbeddingAsync(student.Id, ct);
        return MapAdminPreview(student, issuedCard, pendingRequest: null, hasFace, now);
    }

    public async Task<IReadOnlyList<CardRequestDto>> ListRequestsAsync(
        string? status,
        Guid reviewerId,
        CancellationToken ct = default)
    {
        var reviewer = await LoadReviewerAsync(reviewerId, ct);
        CardRequestStatus? filter = null;

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<CardRequestStatus>(status, ignoreCase: true, out var parsed) ||
                !Enum.IsDefined(parsed))
            {
                throw AppException.Validation(
                    "INVALID_STATUS",
                    "Status must be Pending, Approved or Rejected.");
            }

            filter = parsed;
        }

        Guid? departmentId = reviewer.Role == Role.SuperAdmin
            ? null
            : reviewer.DepartmentId
                ?? throw AppException.Forbidden("Your account is not assigned to a department.");

        var requests = await _cards.ListRequestsAsync(filter, departmentId, ct);
        var now = _clock.GetUtcNow().UtcDateTime;
        return requests.Select(r => MapRequest(r, r.Student.DigitalCard, now)).ToList();
    }

    public async Task<CardRequestDto> ApproveAsync(
        Guid requestId,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var reviewer = await LoadReviewerAsync(reviewerId, ct);
        var request = await _cards.GetRequestByIdAsync(requestId, ct)
            ?? throw AppException.NotFound("Card request");

        EnsureCanReview(reviewer, request);

        if (request.Status != CardRequestStatus.Pending)
        {
            throw AppException.Conflict(
                "CARD_REQUEST_NOT_PENDING",
                "This card request has already been reviewed.");
        }

        var existing = await _cards.GetCardByStudentIdAsync(request.StudentUserId, ct)
            ?? request.Student.DigitalCard;

        if (existing is not null && EffectiveStatus(existing, now) == CardStatus.Active)
        {
            throw AppException.Conflict(
                "CARD_ALREADY_ACTIVE",
                "This student already has an active digital card.");
        }

        var card = await CreateOrReissueCardAsync(request.Student, existing, now, ct);

        request.Status = CardRequestStatus.Approved;
        request.ReviewedByUserId = reviewer.Id;
        request.ReviewedAtUtc = now;
        request.RejectionReason = null;
        request.UpdatedAtUtc = now;
        _cards.UpdateRequest(request);

        await _notifications.AddAsync(new Notification
        {
            UserId = request.StudentUserId,
            Title = "Digital card approved",
            Body = $"Your CampusKey digital card {card.CardNumber} is ready. "
                + "Open the digital card screen in the app to show your rotating QR.",
            Type = NotificationType.Approval,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _audit.AddAsync(Audit(
            reviewer.Id, "card.request.approved", request.Id, ipAddress, userAgent, now), ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return MapRequest(request, card, now);
    }

    public async Task<CardRequestDto> RejectAsync(
        Guid requestId,
        RejectCardRequest request,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var reason = Clean(request.Reason) ?? string.Empty;
        if (reason.Length is < 5 or > 512)
        {
            throw AppException.Validation(
                "INVALID_REJECTION_REASON",
                "Provide a rejection reason between 5 and 512 characters.");
        }

        var now = _clock.GetUtcNow().UtcDateTime;
        var reviewer = await LoadReviewerAsync(reviewerId, ct);
        var cardRequest = await _cards.GetRequestByIdAsync(requestId, ct)
            ?? throw AppException.NotFound("Card request");

        EnsureCanReview(reviewer, cardRequest);

        if (cardRequest.Status != CardRequestStatus.Pending)
        {
            throw AppException.Conflict(
                "CARD_REQUEST_NOT_PENDING",
                "This card request has already been reviewed.");
        }

        cardRequest.Status = CardRequestStatus.Rejected;
        cardRequest.ReviewedByUserId = reviewer.Id;
        cardRequest.ReviewedAtUtc = now;
        cardRequest.RejectionReason = reason;
        cardRequest.UpdatedAtUtc = now;
        _cards.UpdateRequest(cardRequest);

        await _notifications.AddAsync(new Notification
        {
            UserId = cardRequest.StudentUserId,
            Title = "Digital card request rejected",
            Body = $"Your CampusKey digital card request was rejected: {reason}",
            Type = NotificationType.Rejection,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _audit.AddAsync(Audit(
            reviewer.Id, "card.request.rejected", cardRequest.Id, ipAddress, userAgent, now), ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return MapRequest(cardRequest, cardRequest.Student.DigitalCard, now);
    }

    public async Task<CardDto> RevokeAsync(
        Guid cardId,
        RevokeCardRequest request,
        Guid reviewerId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var reason = Clean(request.Reason) ?? string.Empty;
        if (reason.Length is < 5 or > 512)
        {
            throw AppException.Validation(
                "INVALID_REVOCATION_REASON",
                "Provide a revocation reason between 5 and 512 characters.");
        }

        var now = _clock.GetUtcNow().UtcDateTime;
        var reviewer = await LoadReviewerAsync(reviewerId, ct);
        var card = await _cards.GetCardByIdAsync(cardId, ct)
            ?? throw AppException.NotFound("Digital card");

        if (reviewer.Role == Role.DepartmentAdmin &&
            reviewer.DepartmentId != card.Student.DepartmentId)
        {
            throw AppException.Forbidden("Only the Department Admin for this student can revoke the card.");
        }

        card.Status = CardStatus.Revoked;
        card.RevokedAtUtc = now;
        card.RevocationReason = reason;
        card.UpdatedAtUtc = now;
        _cards.UpdateCard(card);

        await _notifications.AddAsync(new Notification
        {
            UserId = card.StudentUserId,
            Title = "Digital card revoked",
            Body = $"Your CampusKey digital card was revoked: {reason}",
            Type = NotificationType.Rejection,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);

        await _audit.AddAsync(Audit(
            reviewer.Id, "card.revoked", card.Id, ipAddress, userAgent, now), ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return MapCard(card, now);
    }

    public async Task<CardScanResult> ScanAsync(
        ScanCardRequest request,
        Guid scannerId,
        string? ipAddress,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var scanner = await _users.GetByIdAsync(scannerId, ct)
            ?? throw AppException.NotFound("Scanner");

        if (!scanner.IsActive)
        {
            throw AppException.Forbidden("Your account is not active.");
        }

        var purpose = CardScanPurpose.Other;
        if (!string.IsNullOrWhiteSpace(request.Purpose) &&
            (!Enum.TryParse(request.Purpose, ignoreCase: true, out purpose) ||
             !Enum.IsDefined(purpose)))
        {
            throw AppException.Validation(
                "INVALID_SCAN_PURPOSE",
                "The scan purpose is not recognised.");
        }

        // Never persist or return the raw QR token. Malformed or unknown tokens
        // are logged compactly with outcome, scanner and time only.
        if (!TryParseToken(request.QrToken, out var parsed) || parsed is null)
        {
            return await RecordInvalidScanAsync(scanner.Id, purpose, request.ContextId, ipAddress, now, ct);
        }

        var card = await _cards.GetCardByIdAsync(parsed.CardId, ct);
        if (card is null || card.StudentUserId != parsed.StudentUserId)
        {
            return await RecordInvalidScanAsync(scanner.Id, purpose, request.ContextId, ipAddress, now, ct);
        }

        // Verify the HMAC-SHA256 signature in constant time BEFORE revealing any
        // card status or student information.
        var key = ReadSecret(card);
        var provided = Base64UrlDecode(parsed.Signature);
        var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(parsed.Unsigned));
        if (provided is null ||
            provided.Length != expected.Length ||
            !CryptographicOperations.FixedTimeEquals(provided, expected))
        {
            return await RecordInvalidScanAsync(scanner.Id, purpose, request.ContextId, ipAddress, now, ct);
        }

        // Reject structurally impossible or future-dated time windows generically.
        if (parsed.IssuedAtUtc > now.AddSeconds(MaxFutureSkewSeconds) ||
            parsed.ExpiresAtUtc <= parsed.IssuedAtUtc ||
            parsed.ExpiresAtUtc - parsed.IssuedAtUtc > TimeSpan.FromMinutes(5))
        {
            return await RecordInvalidScanAsync(scanner.Id, purpose, request.ContextId, ipAddress, now, ct);
        }

        var cardEffectiveStatus = EffectiveStatus(card, now);

        string outcome;
        string message;

        if (card.Status == CardStatus.Revoked)
        {
            outcome = OutcomeRevoked;
            message = "This card has been revoked.";
        }
        else if (cardEffectiveStatus == CardStatus.Expired)
        {
            outcome = OutcomeExpired;
            message = "This digital card has expired.";
        }
        else if (parsed.ExpiresAtUtc <= now)
        {
            // Zero post-expiry grace window against the server clock.
            outcome = OutcomeExpired;
            message = "This QR code has expired. Ask the student to refresh their card.";
        }
        else
        {
            // Reject an older rotated token once a newer rotated token for this
            // card has already been scanned. Repeating the same still-valid token
            // remains Valid until it expires or rotates.
            var latestValidTokenIssuedAtUtc =
                await _cards.GetLatestValidTokenIssuedAtUtcAsync(card.Id, ct);

            if (latestValidTokenIssuedAtUtc is { } newestIssuedAt &&
                parsed.IssuedAtUtc < newestIssuedAt)
            {
                outcome = OutcomeExpired;
                message = "This QR code has expired. Ask the student to refresh their card.";
            }
            else
            {
                outcome = OutcomeValid;
                message = "Digital ID verified.";
            }
        }

        var log = new CardScanLog
        {
            DigitalCardId = card.Id,
            ScannedByUserId = scanner.Id,
            Purpose = purpose,
            Outcome = outcome,
            TokenIssuedAtUtc = parsed.IssuedAtUtc,
            ContextId = request.ContextId,
            IpAddress = ipAddress,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await _cards.AddScanLogAsync(log, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        var student = card.Student;
        return new CardScanResult(
            log.Id,
            outcome,
            message,
            card.Id,
            card.CardNumber,
            cardEffectiveStatus.ToString(),
            card.ExpiresAtUtc,
            student.Id,
            student.FullName ?? student.Username,
            student.StudentProfile?.RegNo ?? student.Username,
            student.StudentProfile?.Program,
            student.StudentProfile?.Batch,
            student.Department?.Name,
            purpose.ToString(),
            now);
    }

    public async Task<PublicCardVerifyResult> VerifyPublicAsync(
        string? rawToken,
        Guid? callerUserId,
        string? ipAddress,
        string? userAgent,
        CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;

        // Resolve optional admin caller silently: missing, invalid, inactive, or
        // non-admin callers always fall back to the basic public view, never 401/403.
        User? adminCaller = null;
        if (callerUserId is { } actorId)
        {
            var candidate = await _users.GetByIdAsync(actorId, ct);
            if (candidate is { IsActive: true, MustChangePassword: false } &&
                candidate.Role is Role.SuperAdmin or Role.DepartmentAdmin)
            {
                adminCaller = candidate;
            }
        }

        // Parse both plain CK1 tokens and {base}/verify?t={token} links.
        if (!TryParseToken(rawToken, out var parsed) || parsed is null)
        {
            await LogPublicVerifyAsync(adminCaller?.Id, null, OutcomeInvalid, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(OutcomeInvalid, "This CampusKey verification link is invalid.", now);
        }

        var card = await _cards.GetCardByIdAsync(parsed.CardId, ct);
        if (card is null || card.StudentUserId != parsed.StudentUserId)
        {
            await LogPublicVerifyAsync(adminCaller?.Id, null, OutcomeInvalid, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(OutcomeInvalid, "This CampusKey verification link is invalid.", now);
        }

        // Constant-time HMAC-SHA256 verification before revealing any card or student data.
        var key = ReadSecret(card);
        var provided = Base64UrlDecode(parsed.Signature);
        var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(parsed.Unsigned));
        if (provided is null ||
            provided.Length != expected.Length ||
            !CryptographicOperations.FixedTimeEquals(provided, expected))
        {
            await LogPublicVerifyAsync(adminCaller?.Id, null, OutcomeInvalid, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(OutcomeInvalid, "This CampusKey verification link is invalid.", now);
        }

        if (parsed.IssuedAtUtc > now.AddSeconds(MaxFutureSkewSeconds) ||
            parsed.ExpiresAtUtc <= parsed.IssuedAtUtc ||
            parsed.ExpiresAtUtc - parsed.IssuedAtUtc > TimeSpan.FromMinutes(5))
        {
            await LogPublicVerifyAsync(adminCaller?.Id, null, OutcomeInvalid, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(OutcomeInvalid, "This CampusKey verification link is invalid.", now);
        }

        var cardEffectiveStatus = EffectiveStatus(card, now);
        var canSeeAdminFields = CanSeeAdminVerifyFields(adminCaller, card.Student);

        if (card.Status == CardStatus.Revoked)
        {
            await LogPublicVerifyAsync(adminCaller?.Id, card.Id, OutcomeInvalid, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(
                OutcomeInvalid,
                "This digital ID card is no longer valid.",
                now,
                CardStatus: canSeeAdminFields ? cardEffectiveStatus.ToString() : null);
        }

        if (cardEffectiveStatus == CardStatus.Expired || parsed.ExpiresAtUtc <= now)
        {
            await LogPublicVerifyAsync(adminCaller?.Id, card.Id, OutcomeExpired, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(
                OutcomeExpired,
                "This verification code has expired. Ask the student to refresh their digital ID.",
                now,
                CardStatus: canSeeAdminFields ? cardEffectiveStatus.ToString() : null);
        }

        // Read-only check against existing gate scan replay watermark. Public verify
        // NEVER writes to CardScanLogs and NEVER advances the replay state.
        var latestValidTokenIssuedAtUtc =
            await _cards.GetLatestValidTokenIssuedAtUtcAsync(card.Id, ct);

        if (latestValidTokenIssuedAtUtc is { } newestIssuedAt &&
            parsed.IssuedAtUtc < newestIssuedAt)
        {
            await LogPublicVerifyAsync(adminCaller?.Id, card.Id, OutcomeExpired, ipAddress, userAgent, now, ct);
            return new PublicCardVerifyResult(
                OutcomeExpired,
                "This verification code has expired. Ask the student to refresh their digital ID.",
                now,
                CardStatus: canSeeAdminFields ? cardEffectiveStatus.ToString() : null);
        }

        await LogPublicVerifyAsync(adminCaller?.Id, card.Id, OutcomeValid, ipAddress, userAgent, now, ct);

        var student = card.Student;
        return new PublicCardVerifyResult(
            OutcomeValid,
            "Verified CampusKey student.",
            now,
            FullName: student.FullName ?? student.Username,
            Program: student.StudentProfile?.Program,
            DepartmentName: student.Department?.Name,
            ValidUntilUtc: card.ExpiresAtUtc,
            RegNo: canSeeAdminFields ? (student.StudentProfile?.RegNo ?? student.Username) : null,
            Batch: canSeeAdminFields ? student.StudentProfile?.Batch : null,
            CardStatus: canSeeAdminFields ? cardEffectiveStatus.ToString() : null);
    }

    public async Task<IReadOnlyList<CardScanHistoryItemDto>> ListRecentScansAsync(
        Guid callerId,
        int limit = 20,
        CancellationToken ct = default)
    {
        var caller = await _users.GetByIdAsync(callerId, ct)
            ?? throw AppException.NotFound("User");

        if (!caller.IsActive)
        {
            throw AppException.Forbidden("Your account is not active.");
        }

        Guid? scannerUserId = null;
        Guid? departmentId = null;

        switch (caller.Role)
        {
            case Role.SuperAdmin:
                break;
            case Role.SecurityGuard:
                scannerUserId = caller.Id;
                break;
            case Role.DepartmentAdmin:
                departmentId = caller.DepartmentId
                    ?? throw AppException.Forbidden("Your account is not assigned to a department.");
                break;
            default:
                throw AppException.Forbidden("You do not have permission to view scan history.");
        }

        var clampedLimit = Math.Clamp(limit, 1, 20);
        var now = _clock.GetUtcNow().UtcDateTime;
        var logs = await _cards.ListRecentScansAsync(scannerUserId, departmentId, clampedLimit, ct);

        return logs.Select(log =>
        {
            var card = log.DigitalCard;
            var student = card?.Student;
            return new CardScanHistoryItemDto(
                log.Id,
                string.IsNullOrWhiteSpace(log.Outcome) ? OutcomeValid : log.Outcome,
                student is null ? null : student.FullName ?? student.Username,
                student is null ? null : student.StudentProfile?.RegNo ?? student.Username,
                student?.Department?.Name,
                card?.CardNumber,
                card is null ? null : EffectiveStatus(card, now).ToString(),
                log.Purpose.ToString(),
                log.ScannedBy.FullName ?? log.ScannedBy.Username,
                log.CreatedAtUtc);
        }).ToList();
    }

    private async Task<CardScanResult> RecordInvalidScanAsync(
        Guid scannerId,
        CardScanPurpose purpose,
        Guid? contextId,
        string? ipAddress,
        DateTime now,
        CancellationToken ct)
    {
        var log = new CardScanLog
        {
            DigitalCardId = null,
            ScannedByUserId = scannerId,
            Purpose = purpose,
            Outcome = OutcomeInvalid,
            TokenIssuedAtUtc = null,
            ContextId = contextId,
            IpAddress = ipAddress,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await _cards.AddScanLogAsync(log, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        return new CardScanResult(
            log.Id,
            OutcomeInvalid,
            "This QR code is not valid.",
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            purpose.ToString(),
            now);
    }

    private async Task<User> LoadStudentAsync(Guid studentId, CancellationToken ct)
    {
        var student = await _users.GetByIdAsync(studentId, ct)
            ?? throw AppException.NotFound("Student");

        if (student.Role != Role.Student)
        {
            throw AppException.Forbidden("Only students can use the digital card.");
        }

        return student;
    }

    private async Task<User> LoadReviewerAsync(Guid reviewerId, CancellationToken ct)
    {
        var reviewer = await _users.GetByIdAsync(reviewerId, ct)
            ?? throw AppException.NotFound("Reviewer");

        if (reviewer.Role is not (Role.DepartmentAdmin or Role.SuperAdmin))
        {
            throw AppException.Forbidden(
                "Only Department Admins and Super Admins can review card requests.");
        }

        return reviewer;
    }

    private static void EnsureCanReview(User reviewer, CardRequest request) =>
        EnsureCanManageStudent(reviewer, request.Student);

    private static void EnsureCanManageStudent(User reviewer, User student)
    {
        if (reviewer.Role == Role.SuperAdmin)
        {
            return;
        }

        var studentDepartmentId = student.DepartmentId ?? student.StudentProfile?.DepartmentId;
        if (reviewer.Role == Role.DepartmentAdmin &&
            reviewer.DepartmentId is { } adminDeptId &&
            studentDepartmentId is { } targetDeptId &&
            adminDeptId == targetDeptId)
        {
            return;
        }

        throw AppException.Forbidden(
            "Only Super Admin or the Department Admin for this student's department can manage this card.");
    }

    private async Task<DigitalCard> CreateOrReissueCardAsync(
        User student,
        DigitalCard? existing,
        DateTime now,
        CancellationToken ct)
    {
        if (existing is not null)
        {
            existing.CardNumber = await NewCardNumberAsync(now, ct);
            existing.IssuedAtUtc = now;
            existing.ExpiresAtUtc = now.AddYears(CardLifetimeYears);
            existing.Status = CardStatus.Active;
            existing.RevokedAtUtc = null;
            existing.RevocationReason = null;
            existing.QrSecretProtected = NewQrSecretHash();
            existing.UpdatedAtUtc = now;
            _cards.UpdateCard(existing);
            return existing;
        }

        var card = new DigitalCard
        {
            StudentUserId = student.Id,
            Student = student,
            CardNumber = await NewCardNumberAsync(now, ct),
            IssuedAtUtc = now,
            ExpiresAtUtc = now.AddYears(CardLifetimeYears),
            Status = CardStatus.Active,
            QrSecretProtected = NewQrSecretHash(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        await _cards.AddCardAsync(card, ct);
        return card;
    }

    private AdminStudentCardPreviewDto MapAdminPreview(
        User student,
        DigitalCard? card,
        CardRequest? pendingRequest,
        bool hasFace,
        DateTime now)
    {
        var effectiveStatus = card is not null
            ? EffectiveStatus(card, now)
            : (CardStatus?)null;

        var cardStatus = effectiveStatus.HasValue
            ? effectiveStatus.Value.ToString()
            : pendingRequest is not null
                ? "Pending"
                : "None";

        string? qrImageDataUrl = null;
        DateTime? qrExpiresAtUtc = null;
        if (card is not null && effectiveStatus == CardStatus.Active)
        {
            var (token, expiresAt) = CreateToken(card, now);
            var verifyUrl = $"{_options.NormalizedVerifyBaseUrl}/verify?t={Uri.EscapeDataString(token)}";
            qrImageDataUrl = _qr.GeneratePngDataUrl(verifyUrl);
            qrExpiresAtUtc = expiresAt;
        }

        return new AdminStudentCardPreviewDto(
            student.Id,
            student.FullName ?? student.Username,
            student.StudentProfile?.RegNo ?? student.Username,
            student.Department?.Name,
            student.StudentProfile?.Program,
            student.StudentProfile?.Batch,
            card?.CardNumber,
            cardStatus,
            card?.IssuedAtUtc,
            card?.ExpiresAtUtc,
            hasFace,
            qrImageDataUrl,
            qrExpiresAtUtc);
    }

    private async Task<string> NewCardNumberAsync(DateTime now, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var suffix = RandomNumberGenerator.GetString(CardNumberAlphabet, 8);
            var number = $"CK-{now:yyyy}-{suffix}";
            if (!await _cards.CardNumberExistsAsync(number, ct))
            {
                return number;
            }
        }

        throw new AppException(
            "CARD_NUMBER_EXHAUSTED",
            "Could not allocate a unique card number. Try again.",
            500);
    }

    private static string NewQrSecretHash()
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(SHA256.HashData(secret));
    }

    private (string Token, DateTime ExpiresAtUtc) CreateToken(DigitalCard card, DateTime now)
    {
        var issued = new DateTimeOffset(now).ToUnixTimeSeconds();
        var expires = new DateTimeOffset(now.AddSeconds(QrLifetimeSeconds)).ToUnixTimeSeconds();
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        var unsigned = $"CK1.{card.Id:N}.{card.StudentUserId:N}.{issued}.{expires}.{nonce}";
        var signature = Base64UrlEncode(
            HMACSHA256.HashData(ReadSecret(card), Encoding.UTF8.GetBytes(unsigned)));

        return ($"{unsigned}.{signature}", now.AddSeconds(QrLifetimeSeconds));
    }

    private async Task LogPublicVerifyAsync(
        Guid? callerUserId,
        Guid? cardId,
        string result,
        string? ipAddress,
        string? userAgent,
        DateTime now,
        CancellationToken ct)
    {
        // Log only to AuditLogs (never CardScanLogs) with result and timestamp only.
        // Never persist the token or full verification URL.
        await _audit.AddAsync(new AuditLog
        {
            UserId = callerUserId,
            Action = "card.verify.public",
            Entity = nameof(DigitalCard),
            EntityId = cardId?.ToString(),
            MetadataJson = JsonSerializer.Serialize(new
            {
                result,
                checkedAtUtc = now,
            }),
            IpAddress = ipAddress,
            UserAgent = userAgent,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        }, ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private static bool CanSeeAdminVerifyFields(User? caller, User student)
    {
        if (caller is null)
        {
            return false;
        }

        if (caller.Role == Role.SuperAdmin)
        {
            return true;
        }

        var studentDeptId = student.DepartmentId ?? student.StudentProfile?.DepartmentId;
        return caller.Role == Role.DepartmentAdmin &&
            caller.DepartmentId is { } adminDeptId &&
            studentDeptId is { } targetDeptId &&
            adminDeptId == targetDeptId;
    }

    private static string? ExtractRawToken(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var trimmed = input.Trim();
        if (trimmed.StartsWith("CK1.", StringComparison.Ordinal))
        {
            return trimmed;
        }

        string? query = null;
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var absoluteUri) &&
            absoluteUri.AbsolutePath.TrimEnd('/').EndsWith("/verify", StringComparison.OrdinalIgnoreCase))
        {
            query = absoluteUri.Query;
        }
        else if (trimmed.StartsWith("/verify?", StringComparison.OrdinalIgnoreCase))
        {
            query = trimmed["/verify".Length..];
        }

        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        var trimmedQuery = query.TrimStart('?');
        foreach (var segment in trimmedQuery.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eqIndex = segment.IndexOf('=');
            if (eqIndex <= 0)
            {
                continue;
            }

            var key = segment[..eqIndex];
            if (string.Equals(key, "t", StringComparison.Ordinal))
            {
                var rawValue = segment[(eqIndex + 1)..];
                try
                {
                    return Uri.UnescapeDataString(rawValue.Replace('+', ' ')).Trim();
                }
                catch (UriFormatException)
                {
                    return null;
                }
            }
        }

        return null;
    }

    private static bool TryParseToken(string? token, out ParsedCardToken? parsed)
    {
        parsed = null;
        var extracted = ExtractRawToken(token);
        if (string.IsNullOrWhiteSpace(extracted))
        {
            return false;
        }

        var parts = extracted.Split('.');
        if (parts.Length != 7 || !string.Equals(parts[0], "CK1", StringComparison.Ordinal))
        {
            return false;
        }

        if (!Guid.TryParseExact(parts[1], "N", out var cardId) ||
            !Guid.TryParseExact(parts[2], "N", out var studentId) ||
            !long.TryParse(parts[3], out var issued) ||
            !long.TryParse(parts[4], out var expires) ||
            string.IsNullOrWhiteSpace(parts[5]) ||
            string.IsNullOrWhiteSpace(parts[6]))
        {
            return false;
        }

        try
        {
            parsed = new ParsedCardToken(
                cardId,
                studentId,
                DateTimeOffset.FromUnixTimeSeconds(issued).UtcDateTime,
                DateTimeOffset.FromUnixTimeSeconds(expires).UtcDateTime,
                string.Join('.', parts, 0, 6),
                parts[6]);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static byte[] ReadSecret(DigitalCard card)
    {
        try
        {
            return Convert.FromBase64String(card.QrSecretProtected);
        }
        catch (FormatException)
        {
            throw new AppException(
                "CARD_SECRET_INVALID",
                "The card secret is not valid. Ask an administrator to reissue the card.",
                500);
        }
    }

    private static string Base64UrlEncode(byte[] value) =>
        Convert.ToBase64String(value)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static byte[]? Base64UrlDecode(string value)
    {
        try
        {
            var padded = value.Replace('-', '+').Replace('_', '/');
            padded += (padded.Length % 4) switch
            {
                2 => "==",
                3 => "=",
                _ => string.Empty,
            };
            return Convert.FromBase64String(padded);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static CardStatus EffectiveStatus(DigitalCard card, DateTime now) =>
        card.Status == CardStatus.Active && card.ExpiresAtUtc <= now
            ? CardStatus.Expired
            : card.Status;

    private static CardRequestDto MapRequest(
        CardRequest request,
        DigitalCard? card,
        DateTime now) => new(
        request.Id,
        request.StudentUserId,
        request.Student.FullName ?? request.Student.Username,
        request.Student.StudentProfile?.RegNo ?? request.Student.Username,
        request.Student.Department?.Name,
        request.Status.ToString(),
        request.CreatedAtUtc,
        request.ReviewedAtUtc,
        request.RejectionReason,
        card is null ? null : MapCard(card, now));

    private static CardDto MapCard(DigitalCard card, DateTime now) => new(
        card.Id,
        card.CardNumber,
        EffectiveStatus(card, now).ToString(),
        card.IssuedAtUtc,
        card.ExpiresAtUtc,
        EffectiveStatus(card, now) == CardStatus.Expired);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static AuditLog Audit(
        Guid? userId,
        string action,
        Guid entityId,
        string? ipAddress,
        string? userAgent,
        DateTime now) => new()
    {
        UserId = userId,
        Action = action,
        Entity = nameof(CardRequest),
        EntityId = entityId.ToString(),
        IpAddress = ipAddress,
        UserAgent = userAgent,
        CreatedAtUtc = now,
        UpdatedAtUtc = now,
    };

    private sealed record ParsedCardToken(
        Guid CardId,
        Guid StudentUserId,
        DateTime IssuedAtUtc,
        DateTime ExpiresAtUtc,
        string Unsigned,
        string Signature);
}
