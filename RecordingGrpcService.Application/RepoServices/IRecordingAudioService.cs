using RecordingGrpcService.Application.Models;
using RecordingGrpcService.Domain.ValueObjects;

namespace RecordingGrpcService.Application.RepoServices;
public interface IRecordingAudioService
{
    Task<RecordingAudio> OpenAudioAsync(RecordingId recordingId, CancellationToken cancellationToken);
}