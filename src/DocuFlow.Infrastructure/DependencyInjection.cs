using DocuFlow.Application.Abstractions;
using DocuFlow.Application.Configuration;
using DocuFlow.Infrastructure.AI;
using DocuFlow.Infrastructure.BackgroundJobs;
using DocuFlow.Infrastructure.Documents;
using DocuFlow.Infrastructure.Persistence;
using DocuFlow.Infrastructure.Seeding;
using DocuFlow.Infrastructure.Services;
using DocuFlow.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DocuFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureLayer(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<DbContextOptionsBuilder>? customDbConfigurator = null)
    {
        services.Configure<DocumentProcessingOptions>(configuration.GetSection(DocumentProcessingOptions.SectionName));
        services.Configure<DemoModeOptions>(configuration.GetSection(DemoModeOptions.SectionName));
        services.Configure<BackgroundWorkerOptions>(configuration.GetSection(BackgroundWorkerOptions.SectionName));
        services.Configure<GroqOptions>(configuration.GetSection(GroqOptions.SectionName));
        services.Configure<SupabaseStorageOptions>(configuration.GetSection(SupabaseStorageOptions.SectionName));

        var dbProvider = configuration["Database:Provider"] ?? "PostgreSQL";
        if (customDbConfigurator is not null)
        {
            services.AddDbContext<DocuFlowDbContext>(customDbConfigurator);
        }
        else if (!string.Equals(dbProvider, "TestingCustom", StringComparison.OrdinalIgnoreCase))
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? "Host=localhost;Port=5432;Database=docuflow;Username=docuflow;Password=docuflow_dev";

            services.AddDbContext<DocuFlowDbContext>(options =>
            {
                options.UseNpgsql(connectionString, npgsql =>
                {
                    npgsql.MigrationsAssembly(typeof(DocuFlowDbContext).Assembly.FullName);
                    npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
                });
            });
        }

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IDemoQuotaService, DemoQuotaService>();

        var supabaseSection = configuration.GetSection(SupabaseStorageOptions.SectionName).Get<SupabaseStorageOptions>();
        if (supabaseSection?.IsConfigured == true)
        {
            services.AddHttpClient<IDocumentStorage, SupabaseDocumentStorage>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<SupabaseStorageOptions>>().Value;
                var baseUrl = opts.Url!.TrimEnd('/') + "/";
                client.BaseAddress = new Uri(baseUrl);
                client.Timeout = TimeSpan.FromSeconds(60);
            });
        }
        else
        {
            services.AddSingleton<IDocumentStorage, LocalDocumentStorage>();
        }
        services.AddSingleton<IDocumentContentExtractor, DocumentContentExtractor>();
        services.AddSingleton<IBenchmarkReportReader, FileBenchmarkReportReader>();
        services.AddSingleton<RecordedDemoExtractionProvider>();

        services.AddHttpClient<GroqExtractionProvider>((sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<GroqOptions>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(opts.BaseUrl)
                ? "https://api.groq.com/openai/v1/"
                : opts.BaseUrl.TrimEnd('/') + "/";

            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(opts.TimeoutSeconds, 5, 180));
        });

        services.AddScoped<IDocumentExtractionProvider, AdaptiveDocumentExtractionProvider>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IExtractionRepository, ExtractionRepository>();
        services.AddScoped<IExtractionQueue, PostgresExtractionQueue>();
        services.AddScoped<DemoDatabaseSeeder>();

        services.AddHostedService<ExtractionWorkerService>();

        return services;
    }
}
