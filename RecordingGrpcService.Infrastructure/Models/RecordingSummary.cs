using RecordingGrpcService.Domain.ValueObjects;

namespace RecordingGrpcService.Infrastructure.Models;

public sealed record RecordingSummary(
    RecordingId RecordingId,
    DateTime StartedAt,
    DateTime? StoppedAt,
    string? StoragePath,
    string? WavPath,
    string? TranscriptPath,
    string? DiarizationPath);