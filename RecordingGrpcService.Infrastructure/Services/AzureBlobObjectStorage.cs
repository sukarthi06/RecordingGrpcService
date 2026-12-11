using Azure;
using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RecordingGrpcService.Infrastructure.Interfaces;
using RecordingGrpcService.Infrastructure.Options;
using System.Text.Json;

namespace RecordingGrpcService.Infrastructure.Services;

public sealed class AzureBlobObjectStorage(
    [FromKeyedServices(BlobEncryptionOptions.PhiClientKey)] BlobServiceClient phiBlobServiceClient,
    ILogger<AzureBlobObjectStorage> logger) : IBlobObjectStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        PropertyNameCaseInsensitive = true
    };

    public async Task<T?> DownloadJsonAsync<T>(string container, string path, CancellationToken cancellationToken) where T : class
    {
        var blobClient = phiBlobServiceClient
            .GetBlobContainerClient(container)
            .GetBlobClient(path);

        try
        {
            if (!await blobClient.ExistsAsync(cancellationToken))
            {
                logger.LogWarning("Blob not found. Container: {Container}, Path: {Path}", container, path);
                return null;
            }

            var response = await blobClient.DownloadContentAsync(cancellationToken);
            return response.Value.Content.ToObjectFromJson<T>(JsonOptions);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Failed to deserialize blob {Container}/{Path} as {Type}", container, path, typeof(T).Name);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to download blob {Container}/{Path}", container, path);
            return null;
        }
    }

    public async Task<Stream?> OpenReadStreamAsync(
    string container, string path, CancellationToken cancellationToken)
    {
        // PHI client decrypts client-side encrypted WAVs; plain WAVs written earlier still read normally.
        var blobClient = phiBlobServiceClient
            .GetBlobContainerClient(container)
            .GetBlobClient(path);

        try
        {
            var properties = await blobClient.GetPropertiesAsync(cancellationToken: cancellationToken);

            // Work out the plaintext length before opening the stream, so a failure here leaves nothing to dispose.
            var plaintextLength = DecryptedLengthStream.GetPlaintextLength(properties.Value);

            // Downloads in blocks as the stream is read, not the whole file at once.
            var stream = await blobClient.OpenReadAsync(cancellationToken: cancellationToken);

            // Report the plaintext length so HTTP range responses (audio seeking) stay correct.
            return new DecryptedLengthStream(stream, plaintextLength);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            logger.LogWarning("Blob not found. Container: {Container}, Path: {Path}", container, path);
            return null;
        }
    }
}