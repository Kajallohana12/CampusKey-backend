namespace CampusKey.Application.Cards;

public sealed record CardRequestDto(
    Guid Id,
    Guid StudentUserId,
    string StudentName,
    string RegNo,
    string? DepartmentName,
    string Status,
    DateTime RequestedAtUtc,
    DateTime? ReviewedAtUtc,
    string? RejectionReason,
    CardDto? Card);

public sealed record CardDto(
    Guid Id,
    string CardNumber,
    string Status,
    DateTime IssuedAtUtc,
    DateTime ExpiresAtUtc,
    bool IsExpired);

public sealed record MyCardResponse(
    string Status,
    CardRequestDto? LatestRequest,
    CardDto? Card,
    bool CanRequest,
    string? StudentName,
    string? RegNo,
    string? DepartmentName);

public sealed record CardQrResponse(
    string Token,
    DateTime ExpiresAtUtc,
    string ImageDataUrl,
    string CardNumber);

public sealed record ScanCardRequest(
    string QrToken,
    string? Purpose = null,
    Guid? ContextId = null);

public sealed record CardScanResult(
    Guid ScanLogId,
    string Status,
    string Message,
    Guid? CardId,
    string? CardNumber,
    string? CardStatus,
    DateTime? CardExpiresAtUtc,
    Guid? StudentUserId,
    string? StudentName,
    string? RegNo,
    string? Program,
    string? Batch,
    string? DepartmentName,
    string Purpose,
    DateTime ScannedAtUtc);

public sealed record CardScanHistoryItemDto(
    Guid ScanLogId,
    string Status,
    string? StudentName,
    string? RegNo,
    string? DepartmentName,
    string? CardNumber,
    string? CardStatus,
    string Purpose,
    string? ScannerName,
    DateTime ScannedAtUtc);

public sealed record RejectCardRequest(string Reason);

public sealed record RevokeCardRequest(string Reason);

/// <summary>
/// Admin preview of a student's card for Super Admin or the student's
/// Department Admin. Includes a live 60-second rotating verification QR image
/// whenever the student's card is Active, while never exposing signing secrets,
/// face embeddings, raw photo file paths, or account credentials.
/// </summary>
public sealed record AdminStudentCardPreviewDto(
    Guid StudentId,
    string FullName,
    string RegNo,
    string? DepartmentName,
    string? Program,
    string? Batch,
    string? CardNumber,
    string CardStatus,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    bool HasFaceRegistered,
    string? QrImageDataUrl = null,
    DateTime? QrExpiresAtUtc = null);

public sealed record PublicVerifyCardRequest(string? Token);

/// <summary>
/// Result returned by the public card verification endpoint. Basic fields are
/// returned for valid cards; RegNo, Batch and CardStatus are populated ONLY
/// when the caller is authenticated as SuperAdmin or the student's
/// DepartmentAdmin. Never exposes tokens, phone, email, face data or passwords.
/// </summary>
public sealed record PublicCardVerifyResult(
    string Status,
    string Message,
    DateTime CheckedAtUtc,
    string? FullName = null,
    string? Program = null,
    string? DepartmentName = null,
    DateTime? ValidUntilUtc = null,
    string? RegNo = null,
    string? Batch = null,
    string? CardStatus = null);
