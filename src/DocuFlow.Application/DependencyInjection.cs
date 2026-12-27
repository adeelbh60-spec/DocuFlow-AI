using DocuFlow.Application.UseCases;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace DocuFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationLayer(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<UploadDocumentUseCase>();
        services.AddScoped<ProcessDocumentUseCase>();
        services.AddScoped<GetDocumentUseCase>();
        services.AddScoped<GetDocumentsUseCase>();
        services.AddScoped<RetryExtractionUseCase>();
        services.AddScoped<ReviewExtractionUseCase>();
        services.AddScoped<DeleteDocumentUseCase>();
        services.AddScoped<ExportExtractionUseCase>();
        services.AddScoped<GetDashboardSummaryUseCase>();
        services.AddScoped<GetAnalyticsAndHistoryUseCase>();

        return services;
    }
}
