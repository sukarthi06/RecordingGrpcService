namespace RecordingGrpcService.Infrastructure.Interfaces;

public interface IBlobObjectStorage
{
    Task<T?> DownloadJsonAsync<T>(string container, string path, CancellationToken cancellationToken) where T : class;
    /// <summary>Seekable read stream over a blob, or null if the blob doesn't exist.</summary>
    Task<Stream?> OpenReadStreamAsync(string container, string path, CancellationToken cancellationToken);
}