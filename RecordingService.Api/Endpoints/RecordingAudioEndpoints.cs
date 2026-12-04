using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using RecordingGrpcService.Application.Models;
using RecordingGrpcService.Application.RepoServices;
using RecordingGrpcService.Domain.ValueObjects;
using RecordingService.Api.Contracts;
using RecordingService.Api.Security;
using RecordingService.Api.Validation;

namespace RecordingService.Api.Endpoints;

public static class RecordingAudioEndpoints
{
    private const string AudioCookieName = "audio-access";

    public static IEndpointRouteBuilder MapRecordingAudioEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/recordings").WithTags("Recording audio");

        group.MapGet("/{recordingId:guid}/audio-access", GetAudioAccessAsync)
            .WithName("GetAudioAccess")
            .WithSummary("Allows the signed-in user to play a recording's audio for a short time.")
            .Produces<AudioAccessResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithValidation<GetAudioAccessRequest>();

        group.MapDelete("/{recordingId:guid}/audio-access", EndAudioAccess)
            .WithName("EndAudioAccess")
            .WithSummary("Removes the audio cookie for a recording.")
            .Produces(StatusCodes.Status204NoContent);

        group.MapGet("/{recordingId:guid}/audio", GetAudioAsync)
            .WithName("GetAudio")
            .WithSummary("Streams a recording's audio. Needs the cookie from audio-access.")
            .Produces(StatusCodes.Status200OK, contentType: "audio/wav")
            .Produces(StatusCodes.Status206PartialContent, contentType: "audio/wav")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .WithValidation<GetAudioRequest>();

        return app;
    }

    private static async Task<Results<Ok<AudioAccessResponse>, UnauthorizedHttpResult>> GetAudioAccessAsync(
        [AsParameters] GetAudioAccessRequest request,
        [FromHeader(Name = "X-User-Id")] string? userId,
        HttpContext httpContext,
        IRecordingAudioService audioService,
        AudioAccessProtector protector,
        ILogger<Program> logger,
        CancellationToken cancellationToken)
    {
        // The gateway sets this header from the signed-in user's token.
        if (string.IsNullOrWhiteSpace(userId))
            return TypedResults.Unauthorized();

        var audio = await audioService.OpenAudioAsync(RecordingId.Of(request.RecordingId), cancellationToken);
        audio.Content?.Dispose(); // only the status is needed here

        logger.LogInformation(
            "Audio access requested. UserId: {UserId}, RecordingId: {RecordingId}, Status: {Status}",
            userId, request.RecordingId, audio.Status);

        httpContext.Response.Headers.CacheControl = "no-store";

        if (audio.Status != RecordingAudioStatus.Available)
            return TypedResults.Ok(new AudioAccessResponse(audio.Status.ToString()));

        var cookieOptions = CreateCookieOptions(request.RecordingId);
        cookieOptions.MaxAge = protector.Lifetime;

        httpContext.Response.Cookies.Append(
            AudioCookieName, protector.Create(userId, request.RecordingId), cookieOptions);

        return TypedResults.Ok(new AudioAccessResponse(
            audio.Status.ToString(), (int)protector.Lifetime.TotalSeconds));
    }

    private static async Task<Results<FileStreamHttpResult, UnauthorizedHttpResult, NotFound>> GetAudioAsync(
        [AsParameters] GetAudioRequest request,
        HttpContext httpContext,
        IRecordingAudioService audioService,
        AudioAccessProtector protector,
        ILogger<Program> logger,
        CancellationToken cancellationToken)
    {
        // The <audio> tag sends no token, so the cookie is the proof of sign-in.
        var cookie = httpContext.Request.Cookies[AudioCookieName];
        if (cookie is null || protector.ReadUserId(cookie, request.RecordingId) is null)
        {
            logger.LogWarning(
                "Audio rejected: missing or invalid cookie. RecordingId: {RecordingId}", request.RecordingId);
            return TypedResults.Unauthorized();
        }

        var audio = await audioService.OpenAudioAsync(RecordingId.Of(request.RecordingId), cancellationToken);
        if (audio.Content is null)
            return TypedResults.NotFound();

        httpContext.Response.Headers.CacheControl = "no-store";

        // Range processing lets the player fetch parts and jump to any point.
        return TypedResults.Stream(audio.Content, "audio/wav", enableRangeProcessing: true);
    }

    // Needs no sign-in: it only removes the caller's own cookie, and it must still work
    // right after the user signs out.
    private static NoContent EndAudioAccess(Guid recordingId, HttpContext httpContext)
    {
        httpContext.Response.Cookies.Delete(AudioCookieName, CreateCookieOptions(recordingId));
        return TypedResults.NoContent();
    }

    // Setting and removing must use the same path, or the browser keeps the cookie.
    private static CookieOptions CreateCookieOptions(Guid recordingId) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = $"/api/recordings/{recordingId}/audio"
    };
}