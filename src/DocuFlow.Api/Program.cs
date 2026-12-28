using System.Text.Json;
using System.Threading.RateLimiting;
using DocuFlow.Api.Middleware;
using DocuFlow.Api.Security;
using DocuFlow.Application;
using DocuFlow.Application.Abstractions;
using DocuFlow.Infrastructure;
using DocuFlow.Infrastructure.Persistence;
using DocuFlow.Infrastructure.Seeding;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// Clean Architecture DI registration
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddApplicationLayer();
builder.Services.AddInfrastructureLayer(builder.Configuration);

// Controllers & JSON Serialization
builder.Services.AddControllers()
    .AddJsonOptions(opts =>
    {
        opts.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    });

// ProblemDetails & Global Exception Handler
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// OpenAPI Documentation
builder.Services.AddOpenApi();

// Restricted CORS Configuration (normalize trailing slashes so Portal URLs match browser Origin headers)
var configuredOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:3000"];

var allowedOrigins = configuredOrigins
    .Where(o => !string.IsNullOrWhiteSpace(o))
    .Select(o => o.Trim().TrimEnd('/'))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy("RestrictedFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// Per-IP Rate Limiting
var apiPermitLimit = builder.Configuration.GetValue("RateLimiting:ApiRequestsPerMinute", 180);
var uploadPermitLimit = builder.Configuration.GetValue("RateLimiting:UploadsPerMinute", 20);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Rate Limit Exceeded",
            Detail = "Too many requests from your IP address. Please wait before trying again.",
            Instance = context.HttpContext.Request.Path
        }, token);
    };

    options.AddPolicy("api", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "local";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = apiPermitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });

    options.AddPolicy("upload", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "local";
        return RateLimitPartition.GetFixedWindowLimiter($"upload:{ip}", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = uploadPermitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

// OpenTelemetry-compatible Observability
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("DocuFlow.Api"))
    .WithTracing(tracing =>
    {
        tracing.AddAspNetCoreInstrumentation();
        tracing.AddHttpClientInstrumentation();
    })
    .WithMetrics(metrics =>
    {
        metrics.AddAspNetCoreInstrumentation();
        metrics.AddHttpClientInstrumentation();
    });

// Database-aware Health Checks
builder.Services.AddHealthChecks()
    .AddCheck("database", () => HealthCheckResult.Healthy("API and persistence configured."));

var app = builder.Build();

// CORS must run before UseExceptionHandler so error responses (4xx/5xx) retain Access-Control-Allow-Origin headers
app.UseCors("RestrictedFrontend");
app.UseExceptionHandler();

// Security headers
var frameAncestors = allowedOrigins.Length > 0
    ? $"'self' {string.Join(' ', allowedOrigins)}"
    : "'self'";

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

    if (context.Request.Path.StartsWithSegments("/api/documents") &&
        context.Request.Path.Value?.EndsWith("/file", StringComparison.OrdinalIgnoreCase) == true)
    {
        context.Response.Headers["Content-Security-Policy"] = $"frame-ancestors {frameAncestors}";
    }
    else
    {
        context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    }

    await next();
});

app.UseRateLimiter();

if (app.Environment.IsDevelopment() || builder.Configuration.GetValue("OpenApi:Enabled", false))
{
    app.MapOpenApi();
}

app.MapControllers();

app.MapHealthChecks("/api/health", new HealthCheckOptions
{
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        using var scope = context.RequestServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DocuFlowDbContext>();
        var provider = scope.ServiceProvider.GetRequiredService<IDocumentExtractionProvider>();
        bool dbReachable = false;
        try
        {
            dbReachable = await db.Database.CanConnectAsync(context.RequestAborted);
        }
        catch
        {
            dbReachable = false;
        }

        context.Response.StatusCode = dbReachable ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            status = dbReachable ? report.Status.ToString() : "Degraded",
            database = dbReachable ? "Connected" : "Unreachable",
            aiProvider = provider.ProviderName,
            liveAiConfigured = provider.IsLiveConfigured,
            model = provider.ConfiguredModel,
            timestamp = DateTimeOffset.UtcNow
        });
    }
});

// Startup database migration & optional synthetic demo seeding
var applyMigrations = builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true);
if (applyMigrations)
{
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<DemoDatabaseSeeder>();
    await seeder.InitializeAndSeedAsync(applyMigrations: true);
}

app.Run();

public partial class Program;
