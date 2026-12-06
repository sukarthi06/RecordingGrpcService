using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RecordingGrpcService.Domain.Entities;
using RecordingGrpcService.Domain.Enums;
using RecordingGrpcService.Domain.ValueObjects;
using RecordingGrpcService.Infrastructure.Interfaces;
using RecordingGrpcService.Infrastructure.Models;
using System.Diagnostics;

namespace RecordingGrpcService.Infrastructure.Services;

public class RecordingRepo(
    ApplicationDbContext dbContext,
    ILogger<RecordingRepo> logger) : IRecordingRepo
{
    private static readonly ActivitySource ActivitySource = new("RecordingGrpcService.Repository");

    public async Task<RecordingSession?> GetRecordingSessionAsync(RecordingId recordingId, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(GetRecordingSessionAsync));

        var recordingSession = await dbContext.RecordingSessions            
            .Include(rs => rs.RecordingMetadata)
            .AsNoTracking()
            .FirstOrDefaultAsync(rs => rs.RecordingId == recordingId, cancellationToken);
        return recordingSession;
    }

    public async Task<RecordingSession> SaveRecordingSessionAsync(RecordingSession recordingSession,
        CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(SaveRecordingSessionAsync));

        await dbContext.RecordingSessions.AddAsync(recordingSession, cancellationToken);
        var result = await dbContext.SaveChangesAsync(cancellationToken);

        if (result == 0)
            logger.LogWarning("Failed to save recording session in database for RecordingId: {RecordingId}", recordingSession.RecordingId);
        else
            logger.LogInformation("Recording session saved in database for RecordingId: {RecordingId}", recordingSession.RecordingId);

        return recordingSession;
    }

    public async Task<bool> UpdateRecordingSessionAsync(RecordingSession recordingSession, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(UpdateRecordingSessionAsync));

        var existingSession = await dbContext.RecordingSessions.FindAsync(recordingSession.RecordingId, cancellationToken);
        if (existingSession == null)
        {
            logger.LogWarning("Failed to update recording session for RecordingId: {RecordingId} in database",
                recordingSession.RecordingId);
            return false;
        }

        // Update the existing session with the new values
        existingSession.Status = recordingSession.Status;
        existingSession.StoppedAt = recordingSession.StoppedAt;
        existingSession.RecordingMetadata = recordingSession.RecordingMetadata;
        existingSession.LastModifiedAt = DateTime.UtcNow;

        var result = await dbContext.SaveChangesAsync(cancellationToken);
        if (result == 0)
        {
            logger.LogWarning("Failed to update recording session for RecordingId: {RecordingId} in database",
                recordingSession.RecordingId);
            return false;
        }

        logger.LogInformation("Recording session for RecordingId: {RecordingId} updated in database", recordingSession.RecordingId);
        return true;
    }

    public async Task<bool> UpdateRecordingMetadataAsync(RecordingId recordingId, RecordingMetadata metadata,
        CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(UpdateRecordingMetadataAsync));

        var recordingSession = await dbContext.RecordingSessions.FindAsync(recordingId, cancellationToken);
        if (recordingSession == null)
        {
            logger.LogWarning("Recording session not found for RecordingId: {RecordingId} in database", recordingId);
            return false;
        }

        recordingSession.RecordingMetadata = metadata;
        recordingSession.LastModifiedAt = DateTime.UtcNow;
        var result = await dbContext.SaveChangesAsync(cancellationToken);
        if (result == 0)
        {
            logger.LogWarning("Failed to update recording metadata for RecordingId: {RecordingId} in database", recordingId);
            return false;
        }
        logger.LogInformation("Recording metadata updated for RecordingId: {RecordingId} in database",
            recordingSession.RecordingId);
        return true;
    }

    public async Task<bool> UpdateStoragePathAsync(RecordingId recordingId, string storagePath,
        CancellationToken cancellationToken = default)
    {
        using var activity = ActivitySource.StartActivity(nameof(UpdateStoragePathAsync));

        var recordingSession = await dbContext.RecordingSessions
            .FirstOrDefaultAsync(rs => rs.RecordingId == recordingId, cancellationToken);
        if (recordingSession == null)
        {
            logger.LogWarning("Recording session not found for RecordingId: {RecordingId} in database while updating storage path",
                recordingId);
            return false;
        }

        recordingSession.StoragePath = storagePath;
        recordingSession.Status = RecordingStatus.Completed;
        recordingSession.LastModifiedAt = DateTime.UtcNow;
        var result = await dbContext.SaveChangesAsync(cancellationToken);
        if (result == 0)
        {
            logger.LogWarning("Failed to update storage path for RecordingId: {RecordingId} in database", recordingId);
            return false;
        }
        logger.LogInformation("Storage path updated for RecordingId: {RecordingId} in database", recordingId);
        return true;
    }

    public async Task<bool> UpdateWavPathAsync(RecordingId recordingId, string wavPath, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(UpdateWavPathAsync));

        var recordingSession = await dbContext.RecordingSessions
            .FirstOrDefaultAsync(rs => rs.RecordingId == recordingId, cancellationToken);

        if (recordingSession == null)
        {
            logger.LogWarning("Recording session not found for RecordingId: {RecordingId} in database while updating wav path",
                recordingId);
            return false;
        }

        recordingSession.WavPath = wavPath;
        recordingSession.LastModifiedAt = DateTime.UtcNow;
        var result = await dbContext.SaveChangesAsync(cancellationToken);
        if (result == 0)
        {
            logger.LogWarning("Failed to update wav path for RecordingId: {RecordingId} in database", recordingId);
            return false;
        }
        logger.LogInformation("Wav path updated for RecordingId: {RecordingId} in database", recordingId);
        return true;
    }

    public async Task<bool> IsRecordingCompletedAsync(RecordingId recordingId, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(IsRecordingCompletedAsync));

        var result = await dbContext.RecordingSessions
            .AsNoTracking()            
            .Where(rs => rs.RecordingId == recordingId && rs.Status == RecordingStatus.Completed)            
            .CountAsync(cancellationToken);
        return result == 1;
    }

    public async Task<bool> UpdateTranscriptPathAsync(RecordingId recordingId, string transcriptPath, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(UpdateTranscriptPathAsync));

        var recordingSession = await dbContext.RecordingSessions
            .FirstOrDefaultAsync(rs => rs.RecordingId == recordingId, cancellationToken);

        if (recordingSession == null)
        {
            logger.LogWarning("Recording session not found for RecordingId: {RecordingId} in database while updating transcript path",
                recordingId);
            return false;
        }

        recordingSession.TranscriptPath = transcriptPath;
        recordingSession.LastModifiedAt = DateTime.UtcNow;
        var result = await dbContext.SaveChangesAsync(cancellationToken);
        if (result == 0)
        {
            logger.LogWarning("Failed to update transcript path for RecordingId: {RecordingId} in database", recordingId);
            return false;
        }
        logger.LogInformation("Transcript path updated for RecordingId: {RecordingId} in database", recordingId);
        return true;
    }

    public async Task<bool> UpdateDiarizationPathAsync(RecordingId recordingId, string diarizationPath, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(UpdateDiarizationPathAsync));

        var recordingSession = await dbContext.RecordingSessions
            .FirstOrDefaultAsync(rs => rs.RecordingId == recordingId, cancellationToken);

        if (recordingSession == null)
        {
            logger.LogWarning("Recording session not found for RecordingId: {RecordingId} in database while updating diarization path",
                recordingId);
            return false;
        }

        recordingSession.DiarizationPath = diarizationPath;
        recordingSession.LastModifiedAt = DateTime.UtcNow;
        var result = await dbContext.SaveChangesAsync(cancellationToken);
        if (result == 0)
        {
            logger.LogWarning("Failed to update diarization path for RecordingId: {RecordingId} in database", recordingId);
            return false;
        }
        logger.LogInformation("Diarization path updated for RecordingId: {RecordingId} in database", recordingId);
        return true;
    }

    public async Task<bool> IsDiarizedAsync(RecordingId recordingId, CancellationToken cancellationToken)
    {
        var activity = ActivitySource.StartActivity(nameof(IsDiarizedAsync));
        return await dbContext.RecordingSessions
        .AsNoTracking()
        .AnyAsync(rs => rs.RecordingId == recordingId && !string.IsNullOrEmpty(rs.DiarizationPath), cancellationToken);
    }

    public async Task<IReadOnlyList<RecordingSummary>> ListRecordingsByUserAsync(
        Guid userId, int take, CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity(nameof(ListRecordingsByUserAsync));

        return await dbContext.RecordingSessions
            .Where(rs => rs.UserId == userId && rs.RecordStatus == 1
                && rs.Status == RecordingStatus.Completed)
            .OrderByDescending(rs => rs.StartedAt)
            .Take(take)
            .Select(rs => new RecordingSummary(
                rs.RecordingId, rs.StartedAt, rs.StoppedAt,
                rs.StoragePath, rs.WavPath, rs.TranscriptPath, rs.DiarizationPath))
            .ToListAsync(cancellationToken);
    }
}

