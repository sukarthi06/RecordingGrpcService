using FluentValidation;
using RecordingGrpcService.Application;
using RecordingGrpcService.Infrastructure;
using RecordingGrpcService.Infrastructure.Extensions;
using RecordingService.Api.Endpoints;
using RecordingService.Api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.AddGatewayKeyVault();
builder.AddServiceDefaults();

if (builder.Environment.IsEnvironment("Local"))
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
    builder.Configuration.AddEnvironmentVariables();
}

builder.Host.AddHostInfrastructure(builder.Configuration);
await builder.Services.AddInfrastructure(builder.Configuration);
if (!builder.Environment.IsEnvironment("Local"))
{
    builder.Services.AddObservability(builder.Configuration);
}

builder.Services.AddApplication();
await builder.AddBlobDataProtectionAsync();

builder.Services.AddOptions<AudioAccessOptions>()
    .Bind(builder.Configuration.GetSection(AudioAccessOptions.SectionName))
    .Validate(o => o.CookieLifetimeMinutes > 0, "AudioAccess:CookieLifetimeMinutes must be greater than 0.")
    .ValidateOnStart();
builder.Services.AddSingleton<AudioAccessProtector>();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

builder.Services.AddValidatorsFromAssemblyContaining<Program>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseMiddleware<GatewaySecretMiddleware>();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Local"))
{
    app.MapOpenApi();
}

app.MapDefaultEndpoints();

app.MapGet("/", () => "RecordingService.Api is running.");
app.MapRecordingEndpoints();
app.MapRecordingAudioEndpoints();

// Runs before the app starts accepting requests.
await app.Services.WarmUpDatabaseAsync();

app.Run();