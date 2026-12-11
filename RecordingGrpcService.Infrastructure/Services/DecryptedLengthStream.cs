using System.Text.Json;
using Azure.Storage.Blobs.Models;

namespace RecordingGrpcService.Infrastructure.Services;

/// <summary>
/// Wraps a decrypting blob read stream so Length reports the plaintext size.
/// The SDK's decrypting stream reads and seeks in plaintext positions, but its
/// Length is the stored (encrypted) size, which is larger by a nonce and tag per
/// encrypted region. HTTP range responses rely on Length, so it must be the plaintext size.
/// </summary>
internal sealed class DecryptedLengthStream(Stream inner, long plaintextLength) : Stream
{
    // AES-GCM authentication tag size used by Azure Storage client-side encryption v2.
    private const int TagLength = 16;

    /// <summary>
    /// Plaintext length of a blob from its properties. Returns the stored length
    /// unchanged for blobs without client-side encryption metadata (plain blobs).
    /// </summary>
    public static long GetPlaintextLength(BlobProperties properties)
    {
        if (!properties.Metadata.TryGetValue("encryptiondata", out var json))
            return properties.ContentLength;

        using var doc = JsonDocument.Parse(json);
        var region = doc.RootElement.GetProperty("EncryptedRegionInfo");
        long dataLength = region.GetProperty("DataLength").GetInt64();
        long nonceLength = region.GetProperty("NonceLength").GetInt64();

        long encryptedRegionLength = nonceLength + dataLength + TagLength;
        long regions = (properties.ContentLength + encryptedRegionLength - 1) / encryptedRegionLength;
        return properties.ContentLength - regions * (nonceLength + TagLength);
    }

    public override long Length => plaintextLength;
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => false;
    public override long Position { get => inner.Position; set => inner.Position = value; }

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => inner.Read(buffer);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => inner.ReadAsync(buffer, offset, count, ct);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => inner.ReadAsync(buffer, ct);
    public override long Seek(long offset, SeekOrigin origin) => origin == SeekOrigin.End
        ? inner.Seek(plaintextLength + offset, SeekOrigin.Begin)
        : inner.Seek(offset, origin);

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    public override ValueTask DisposeAsync() => inner.DisposeAsync();
}