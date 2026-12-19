namespace CampusKey.Application.Face;

public sealed record FaceReenrollmentRequestDto(
    Guid Id,
    Guid StudentUserId,
    string StudentName,
    string RegNo,
    Guid? DepartmentId,
    string? DepartmentName,
    string Status,
    string? Reason,
    DateTime RequestedAtUtc,
    string? ReviewedByName,
    DateTime? ReviewedAtUtc,
    string? RejectionReason,
    DateTime? CompletedAtUtc);

public sealed record CreateFaceReenrollmentRequest(string? Reason = null);

public sealed record RejectFaceReenrollmentRequest(string? Reason = null);

public sealed record FaceStatusResponse(
    bool IsRegistered,
    bool EngineReady,
    string? ModelName,
    string? ModelVersion,
    DateTime? RegisteredAtUtc,
    double? EnrollmentLivenessScore,
    double? EnrollmentQualityScore,
    int FailedAttemptsLast24Hours,
    bool IsVerificationLocked,
    DateTime? LastAttemptAtUtc,
    bool? LastAttemptSucceeded,
    string? LastFailureReason,
    bool CanReenroll = false,
    FaceReenrollmentRequestDto? ReenrollmentRequest = null);

public sealed record FaceChallengeResponse(
    string Nonce,
    string ChallengeType,
    DateTime IssuedAtUtc,
    DateTime ExpiresAtUtc);

public sealed record RegisterFaceRequest(
    string ImageBase64,
    bool Consent,
    string? ChallengeNonce = null);

public sealed record VerifyFaceRequest(
    string ImageBase64,
    string? Purpose = null,
    string? ChallengeNonce = null);

public sealed record FaceRegisterResult(
    Guid EmbeddingId,
    string ModelName,
    string ModelVersion,
    double DetectionScore,
    double LivenessScore,
    double QualityScore,
    DateTime RegisteredAtUtc);

public sealed record FaceVerifyResult(
    bool Success,
    double Similarity,
    double CosineDistance,
    double DetectionScore,
    double LivenessScore,
    double QualityScore,
    string? FailureReason,
    string Purpose,
    DateTime VerifiedAtUtc,
    string? FailureMessage = null);

public sealed record FaceAttemptDto(
    Guid Id,
    string Purpose,
    bool Success,
    double? CosineDistance,
    double? LivenessScore,
    string? FailureReason,
    DateTime AttemptedAtUtc);
