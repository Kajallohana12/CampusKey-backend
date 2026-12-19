using CampusKey.Application.Abstractions;
using CampusKey.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CampusKey.Infrastructure.Persistence.Repositories;

public class FaceRepository : IFaceRepository
{
    private readonly CampusKeyDbContext _db;

    public FaceRepository(CampusKeyDbContext db) => _db = db;

    public Task<FaceEmbedding?> GetActiveEmbeddingAsync(
        Guid userId,
        CancellationToken ct = default) =>
        _db.FaceEmbeddings.FirstOrDefaultAsync(
            x => x.UserId == userId && x.IsActive,
            ct);

    public Task<bool> HasActiveEmbeddingAsync(
        Guid userId,
        CancellationToken ct = default) =>
        _db.FaceEmbeddings
            .AsNoTracking()
            .AnyAsync(x => x.UserId == userId && x.IsActive, ct);

    public async Task<IReadOnlyList<FaceEmbedding>> GetEmbeddingHistoryAsync(
        Guid userId,
        CancellationToken ct = default) =>
        await _db.FaceEmbeddings
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.RegisteredAtUtc)
            .ToListAsync(ct);

    public async Task AddEmbeddingAsync(
        FaceEmbedding embedding,
        CancellationToken ct = default) =>
        await _db.FaceEmbeddings.AddAsync(embedding, ct);

    public void UpdateEmbedding(FaceEmbedding embedding) =>
        _db.FaceEmbeddings.Update(embedding);

    public async Task AddChallengeAsync(
        FaceLivenessChallenge challenge,
        CancellationToken ct = default) =>
        await _db.FaceLivenessChallenges.AddAsync(challenge, ct);

    public Task<FaceLivenessChallenge?> GetChallengeByNonceAsync(
        string nonce,
        CancellationToken ct = default) =>
        _db.FaceLivenessChallenges.FirstOrDefaultAsync(x => x.Nonce == nonce, ct);

    public void UpdateChallenge(FaceLivenessChallenge challenge) =>
        _db.FaceLivenessChallenges.Update(challenge);

    public async Task AddAttemptAsync(
        FaceVerificationAttempt attempt,
        CancellationToken ct = default) =>
        await _db.FaceVerificationAttempts.AddAsync(attempt, ct);

    public Task<FaceVerificationAttempt?> GetLastAttemptAsync(
        Guid userId,
        CancellationToken ct = default) =>
        _db.FaceVerificationAttempts
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

    public Task<int> CountFailedAttemptsAsync(
        Guid userId,
        DateTime sinceUtc,
        CancellationToken ct = default) =>
        _db.FaceVerificationAttempts.CountAsync(
            x => x.UserId == userId && !x.Success && x.CreatedAtUtc >= sinceUtc,
            ct);

    public async Task<IReadOnlyList<FaceVerificationAttempt>> GetRecentAttemptsAsync(
        Guid userId,
        int limit,
        CancellationToken ct = default) =>
        await _db.FaceVerificationAttempts
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 50))
            .ToListAsync(ct);

    public Task<SystemSetting?> GetReenrollmentSettingAsync(
        Guid userId,
        CancellationToken ct = default)
    {
        var key = $"face-reenroll:{userId:N}";
        return _db.SystemSettings.FirstOrDefaultAsync(x => x.Key == key, ct);
    }

    public async Task<IReadOnlyList<SystemSetting>> ListReenrollmentSettingsAsync(
        CancellationToken ct = default) =>
        await _db.SystemSettings
            .AsNoTracking()
            .Where(x => x.Key.StartsWith("face-reenroll:"))
            .OrderByDescending(x => x.UpdatedAtUtc)
            .ToListAsync(ct);

    public async Task AddReenrollmentSettingAsync(
        SystemSetting setting,
        CancellationToken ct = default) =>
        await _db.SystemSettings.AddAsync(setting, ct);

    public void UpdateReenrollmentSetting(SystemSetting setting) =>
        _db.SystemSettings.Update(setting);
}
