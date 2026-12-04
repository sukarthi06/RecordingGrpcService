namespace RecordingService.Api.Contracts;

public sealed record AudioAccessResponse(string Status, int? ExpiresInSeconds = null);