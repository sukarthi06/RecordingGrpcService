using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.DataProtection;

namespace RecordingService.Api.Security;

public static class DataProtectionExtensions
{
    // Keys that protect the audio cookie. Kept in blob storage so they survive
    // restarts and are shared by every copy of the API.
    public static async Task AddBlobDataProtectionAsync(this IHostApplicationBuilder builder)
    {
        var connectionString = builder.Configuration["Azure:StorageConnectionString"]
            ?? throw new InvalidOperationException("Azure:StorageConnectionString is not configured.");
        var containerName = builder.Configuration["Azure:DataProtectionContainer"]
            ?? throw new InvalidOperationException("Azure:DataProtectionContainer is not configured.");

        var keyId = builder.Configuration["KeyVault:DataProtectionKeyId"]
            ?? throw new InvalidOperationException("KeyVault:DataProtectionKeyId is not configured.");

        var container = new BlobContainerClient(connectionString, containerName);
        await container.CreateIfNotExistsAsync();

        builder.Services.AddDataProtection()
            .SetApplicationName("RecordingService.Api")
            .PersistKeysToAzureBlobStorage(container.GetBlobClient("recording-service-api/keys.xml"))
            .ProtectKeysWithAzureKeyVault(new Uri(keyId), new DefaultAzureCredential());
    }
}