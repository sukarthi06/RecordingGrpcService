using Azure;
using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RecordingGrpcService.Infrastructure.Interfaces;
using RecordingGrpcService.Infrastructure.Options;
using System.Text.Json;

namespace RecordingGrpcService.Infrastructure.Services;

public sealed class AzureBlobObjectStorage(
    BlobServiceClient blobServiceClient,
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
        var blobClient = blobServiceClient
            .GetBlobContainerClient(container)
            .GetBlobClient(path);

        try
        {
            // Downloads in blocks as the stream is read, not the whole file at once.
            return await blobClient.OpenReadAsync(cancellationToken: cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            logger.LogWarning("Blob not found. Container: {Container}, Path: {Path}", container, path);
            return null;
        }
    }
}