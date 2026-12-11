using Azure.Identity;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using Azure.Storage;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Specialized;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RecordingGrpcService.Infrastructure.Interfaces;
using RecordingGrpcService.Infrastructure.Options;
using RecordingGrpcService.Infrastructure.Services;
using Serilog;
using Serilog.Sinks.OpenTelemetry;

namespace RecordingGrpcService.Infrastructure;

public static class DependencyInjection
{
    public static async Task<IServiceCollection> AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)    
    {
        services.AddDbContext<ApplicationDbContext>(options =>
        {
            options.UseNpgsql(
                configuration.GetConnectionString("RecordingDb"),
                npgsqlOptions =>
                {
                    npgsqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 5,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorCodesToAdd: null);
                });

            if (configuration.GetValue<bool>("Logging:LogEfSql"))
            {
                options
                    .EnableDetailedErrors()
                    .EnableSensitiveDataLogging();
            }
        });

        services.AddScoped<IRecordingRepo, RecordingRepo>();
        services.AddScoped<IRecordingChunkRepo, RecordingChunkRepo>();

        #region Blob

        services.Configure<AzureBlobStorageOptions>(
            configuration.GetSection(AzureBlobStorageOptions.SectionName));
            services.AddSingleton(_ =>
            new BlobServiceClient(configuration["Azure:StorageConnectionString"]));

        services.AddOptions<BlobEncryptionOptions>()
            .Bind(configuration.GetSection(BlobEncryptionOptions.SectionName))
            .Validate<IHostEnvironment>(
                (options, env) => !IsEncryptionOn(options, env) || !string.IsNullOrWhiteSpace(options.KeyId),
                "BlobEncryption:KeyId is required. Encryption is always on outside Local, and on in Local when BlobEncryption:Enabled is true.")
            .ValidateOnStart();

        // Blob client for PHI files (transcripts, diarization). Encrypts on upload and decrypts on download
        // when BlobEncryption:Enabled is true; plain blobs written earlier still read normally.
        services.AddKeyedSingleton<BlobServiceClient>(BlobEncryptionOptions.PhiClientKey, (sp, _) =>
        {
            var connectionString = configuration["Azure:StorageConnectionString"];
            var encryption = sp.GetRequiredService<IOptions<BlobEncryptionOptions>>().Value;
            var env = sp.GetRequiredService<IHostEnvironment>();

            if (!IsEncryptionOn(encryption, env))
                return new BlobServiceClient(connectionString); // Local with Enabled=false only

            var credential = new DefaultAzureCredential();

            return new BlobServiceClient(connectionString, new SpecializedBlobClientOptions
            {
                ClientSideEncryption = new ClientSideEncryptionOptions(ClientSideEncryptionVersion.V2_0)
                {
                    KeyEncryptionKey = new CryptographyClient(ResolveVersionedKeyId(encryption.KeyId, credential), credential),
                    KeyResolver = new KeyResolver(credential),
                    KeyWrapAlgorithm = KeyWrapAlgorithm.RsaOaep256.ToString()
                }
            });
        });

        services.AddSingleton<IBlobObjectStorage, AzureBlobObjectStorage>();

        #endregion

        services.Configure<RecordingListOptions>(configuration.GetSection(RecordingListOptions.SectionName));

        return services;
    }

    // Local: follows BlobEncryption:Enabled (on/off for local testing).
    // Every other environment: always encrypts; BlobEncryption:Enabled is ignored even if present.
    private static bool IsEncryptionOn(BlobEncryptionOptions options, IHostEnvironment env)
        => env.IsEnvironment("Local") ? options.Enabled : true;


    // Resolves the key's current version once at startup, so every blob records the exact
    // versioned key id that wrapped its data key. Old blobs stay decryptable after rotation.
    private static Uri ResolveVersionedKeyId(string keyId, DefaultAzureCredential credential)
    {
        var keyIdentifier = new KeyVaultKeyIdentifier(new Uri(keyId));
        var keyClient = new KeyClient(keyIdentifier.VaultUri, credential);
        return keyClient.GetKey(keyIdentifier.Name, keyIdentifier.Version).Value.Id;
    }

    public static void AddHostInfrastructure(
        this IHostBuilder hostBuilder,
        IConfiguration configuration)
    {
        var otlpEndpoint = configuration["Otlp:Endpoint"] ?? "http://localhost:4317";
        var otlpProtocol = configuration["Otlp:Protocol"] ?? "grpc";
        var otlpHeaders = configuration["Otlp:Headers"];
        var serviceName = configuration["Serilog:Properties:Application"] ?? "RecordingGrpcService";
        var serilogProtocol = otlpProtocol.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase)
            ? OtlpProtocol.HttpProtobuf
            : OtlpProtocol.Grpc;

        hostBuilder.UseSerilog((context, services, loggerConfiguration) =>
        {
            loggerConfiguration
                .ReadFrom.Configuration(configuration)
                .ReadFrom.Services(services);

            if (context.HostingEnvironment.IsEnvironment("Local"))
                return;

            loggerConfiguration.WriteTo.OpenTelemetry(options =>
            {
                options.Endpoint = otlpEndpoint;
                options.Protocol = serilogProtocol;
                options.ResourceAttributes = new Dictionary<string, object>
                {
                    ["service.name"] = serviceName
                };
                if (!string.IsNullOrEmpty(otlpHeaders))
                {
                    options.Headers = otlpHeaders
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(kv => kv.Split('=', 2))
                        .ToDictionary(parts => parts[0].Trim(), parts => Uri.UnescapeDataString(parts[1].Trim()));
                }
            });
        });
    }

    public static IServiceCollection AddObservability(
    this IServiceCollection services,
    IConfiguration configuration)
    {
        var otlpEndpoint = configuration["Otlp:Endpoint"] ?? "http://localhost:4317";
        var otlpProtocol = configuration["Otlp:Protocol"] ?? "grpc";
        var otlpHeaders = configuration["Otlp:Headers"];
        var serviceName = configuration["Serilog:Properties:Application"] ?? "RecordingGrpcService";
        var exportProtocol = otlpProtocol.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.HttpProtobuf
            : OtlpExportProtocol.Grpc;

        var tracesEndpoint = new Uri(configuration["Otlp:TracesEndpoint"] ?? otlpEndpoint);
        var metricsEndpoint = new Uri(configuration["Otlp:MetricsEndpoint"] ?? otlpEndpoint);

        void ConfigureTraceExporter(OtlpExporterOptions otlp)
        {
            otlp.Endpoint = tracesEndpoint;
            otlp.Protocol = exportProtocol;
            if (!string.IsNullOrEmpty(otlpHeaders))
                otlp.Headers = otlpHeaders;
        }

        void ConfigureMetricExporter(OtlpExporterOptions otlp)
        {
            otlp.Endpoint = metricsEndpoint;
            otlp.Protocol = exportProtocol;
            if (!string.IsNullOrEmpty(otlpHeaders))
                otlp.Headers = otlpHeaders;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName: serviceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = httpContext => httpContext.Request.Path != "/")
                .AddHttpClientInstrumentation()
                .AddSource("RecordingGrpcService.Repository")
                .AddOtlpExporter(ConfigureTraceExporter))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter(ConfigureMetricExporter));

        return services;
    }
}
