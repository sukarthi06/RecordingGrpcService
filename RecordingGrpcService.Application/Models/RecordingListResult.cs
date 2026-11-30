using RecordingGrpcService.Infrastructure.Models;

namespace RecordingGrpcService.Application.Models;

public sealed record RecordingListResult(
    IReadOnlyList<RecordingSummary> Recordings, bool IsTruncated);