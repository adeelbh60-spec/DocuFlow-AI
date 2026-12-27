using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DocuFlow.Infrastructure.Persistence;

public sealed class DocuFlowDbContextFactory : IDesignTimeDbContextFactory<DocuFlowDbContext>
{
    public DocuFlowDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<DocuFlowDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=localhost;Port=5432;Database=docuflow;Username=docuflow;Password=docuflow_dev";

        optionsBuilder.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsAssembly(typeof(DocuFlowDbContext).Assembly.FullName);
        });

        return new DocuFlowDbContext(optionsBuilder.Options);
    }
}
