using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace RecordingService.Api.Security;

// Creates and checks the value of the audio cookie. It holds the user ID,
// works for one recording only and expires on its own.
public sealed class AudioAccessProtector(
    IDataProtectionProvider provider,
    IOptions<AudioAccessOptions> options)
{
    public TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(options.Value.CookieLifetimeMinutes);

    public string Create(string userId, Guid recordingId) =>
        ProtectorFor(recordingId).Protect(userId, Lifetime);

    // Null if the value has expired, was altered or belongs to another recording.
    public string? ReadUserId(string value, Guid recordingId)
    {
        try
        {
            return ProtectorFor(recordingId).Unprotect(value);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private ITimeLimitedDataProtector ProtectorFor(Guid recordingId) =>
        provider.CreateProtector("AudioAccess", recordingId.ToString())
            .ToTimeLimitedDataProtector();
}