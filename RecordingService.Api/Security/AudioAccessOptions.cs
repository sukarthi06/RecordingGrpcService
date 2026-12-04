namespace RecordingService.Api.Security;

public sealed class AudioAccessOptions
{
    public const string SectionName = "AudioAccess";

    public int CookieLifetimeMinutes { get; init; }
}