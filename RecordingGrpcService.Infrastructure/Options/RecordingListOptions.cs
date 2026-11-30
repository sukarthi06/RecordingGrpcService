namespace RecordingGrpcService.Infrastructure.Options;

public sealed class RecordingListOptions
{
    public const string SectionName = "RecordingList";
    public int MaxResults { get; init; } = 500;
}