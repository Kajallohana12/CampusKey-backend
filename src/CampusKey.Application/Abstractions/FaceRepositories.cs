using CampusKey.Domain.Entities;

namespace CampusKey.Application.Abstractions;

public interface IFaceRepository
{
    Task<FaceEmbedding?> GetActiveEmbeddingAsync(Guid userId, CancellationToken ct = default);

    Task<bool> HasActiveEmbeddingAsync(Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<FaceEmbedding>> GetEmbeddingHistoryAsync(
        Guid userId,
        CancellationToken ct = default);

    Task AddEmbeddingAsync(FaceEmbedding embedding, CancellationToken ct = default);

    void UpdateEmbedding(FaceEmbedding embedding);

    Task AddChallengeAsync(FaceLivenessChallenge challenge, CancellationToken ct = default);

    Task<FaceLivenessChallenge?> GetChallengeByNonceAsync(
        string nonce,
        CancellationToken ct = default);

    void UpdateChallenge(FaceLivenessChallenge challenge);

    Task AddAttemptAsync(FaceVerificationAttempt attempt, CancellationToken ct = default);

    Task<FaceVerificationAttempt?> GetLastAttemptAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<int> CountFailedAttemptsAsync(
        Guid userId,
        DateTime sinceUtc,
        CancellationToken ct = default);

    Task<IReadOnlyList<FaceVerificationAttempt>> GetRecentAttemptsAsync(
        Guid userId,
        int limit,
        CancellationToken ct = default);

    Task<SystemSetting?> GetReenrollmentSettingAsync(
        Guid userId,
        CancellationToken ct = default);

    Task<IReadOnlyList<SystemSetting>> ListReenrollmentSettingsAsync(
        CancellationToken ct = default);

    Task AddReenrollmentSettingAsync(
        SystemSetting setting,
        CancellationToken ct = default);

    void UpdateReenrollmentSetting(SystemSetting setting);
}
