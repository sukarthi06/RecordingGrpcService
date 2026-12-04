using Microsoft.Extensions.Options;
using RecordingGrpcService.Application.Models;
using RecordingGrpcService.Application.RepoServices;
using RecordingGrpcService.Domain.ValueObjects;
using RecordingGrpcService.Infrastructure.Interfaces;
using RecordingGrpcService.Infrastructure.Options;

namespace RecordingGrpcService.Application.Services;

public sealed class RecordingAudioService(
    IRecordingRepo recordingRepo,
    IBlobObjectStorage blobObjectStorage,
    IOptions<AzureBlobStorageOptions> storageOptions) : IRecordingAudioService
{
    public async Task<RecordingAudio> OpenAudioAsync(RecordingId recordingId, CancellationToken cancellationToken)
    {
        var recordingSession = await recordingRepo.GetRecordingSessionAsync(recordingId, cancellationToken);
        if (string.IsNullOrWhiteSpace(recordingSession?.WavPath))
            return new RecordingAudio(RecordingAudioStatus.NotReady);

        var content = await blobObjectStorage.OpenReadStreamAsync(
            storageOptions.Value.WavContainer, recordingSession.WavPath, cancellationToken);

        return content is null
            ? new RecordingAudio(RecordingAudioStatus.Deleted)
            : new RecordingAudio(RecordingAudioStatus.Available, content);
    }
}