namespace RecordingGrpcService.Application.Models;

// Content is set only when Status is Available; whoever receives it must dispose it.
public sealed record RecordingAudio(RecordingAudioStatus Status, Stream? Content = null);