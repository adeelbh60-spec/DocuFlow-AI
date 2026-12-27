using System.Text.Json;
using DocuFlow.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DocuFlow.Infrastructure.Persistence;

public sealed class DocuFlowDbContext(DbContextOptions<DocuFlowDbContext> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<ExtractionResult> ExtractionResults => Set<ExtractionResult>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLineItem> InvoiceLineItems => Set<InvoiceLineItem>();
    public DbSet<ValidationFinding> ValidationFindings => Set<ValidationFinding>();
    public DbSet<ExtractionJob> ExtractionJobs => Set<ExtractionJob>();
    public DbSet<ProcessingAttempt> ProcessingAttempts => Set<ProcessingAttempt>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        var stringListConverter = new ValueConverter<List<string>, string>(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
            v => string.IsNullOrWhiteSpace(v)
                ? new List<string>()
                : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>());

        var stringListComparer = new ValueComparer<List<string>>(
            (a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()),
            c => c.Aggregate(0, (acc, item) => HashCode.Combine(acc, item.GetHashCode())),
            c => c.ToList());

        // Document
        modelBuilder.Entity<Document>(b =>
        {
            b.ToTable("documents");
            b.HasKey(x => x.Id);
            b.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
            b.Property(x => x.StoredFileName).HasMaxLength(120).IsRequired();
            b.Property(x => x.StoragePath).HasMaxLength(500).IsRequired();
            b.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
            b.Property(x => x.FileHashSha256).HasMaxLength(64).IsRequired();
            b.Property(x => x.DocumentType).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.FailureReason).HasMaxLength(1000);
            b.Property(x => x.UploadedBy).HasMaxLength(120).IsRequired();

            b.HasIndex(x => x.FileHashSha256);
            b.HasIndex(x => x.Status);
            b.HasIndex(x => x.DocumentType);
            b.HasIndex(x => x.CreatedAt);
            b.HasIndex(x => x.ExpiresAt);

            b.HasOne(x => x.ExtractionResult)
                .WithOne()
                .HasForeignKey<ExtractionResult>(x => x.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasMany(x => x.Jobs)
                .WithOne()
                .HasForeignKey(x => x.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasMany(x => x.ProcessingAttempts)
                .WithOne()
                .HasForeignKey(x => x.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasMany(x => x.AuditEntries)
                .WithOne()
                .HasForeignKey(x => x.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // ExtractionResult
        modelBuilder.Entity<ExtractionResult>(b =>
        {
            b.ToTable("extraction_results");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.DocumentId).IsUnique();

            b.Property(x => x.DetectedDocumentType).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.ValidationOutcome).HasConversion<string>().HasMaxLength(40);
            b.Property(x => x.ProviderName).HasMaxLength(80).IsRequired();
            b.Property(x => x.ModelName).HasMaxLength(140).IsRequired();
            b.Property(x => x.ReviewedBy).HasMaxLength(120);
            b.Property(x => x.ReviewNotes).HasMaxLength(2000);
            b.Property(x => x.RawAiResponseJson).IsRequired();

            b.Property(x => x.AiMissingFields)
                .HasConversion(stringListConverter)
                .Metadata.SetValueComparer(stringListComparer);

            b.Property(x => x.AiWarnings)
                .HasConversion(stringListConverter)
                .Metadata.SetValueComparer(stringListComparer);

            b.Property(x => x.CorrectedFields)
                .HasConversion(stringListConverter)
                .Metadata.SetValueComparer(stringListComparer);

            b.HasOne(x => x.Invoice)
                .WithOne()
                .HasForeignKey<Invoice>(x => x.ExtractionResultId)
                .OnDelete(DeleteBehavior.Cascade);

            b.HasMany(x => x.ValidationFindings)
                .WithOne()
                .HasForeignKey(x => x.ExtractionResultId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Invoice
        modelBuilder.Entity<Invoice>(b =>
        {
            b.ToTable("invoices");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.ExtractionResultId).IsUnique();
            b.HasIndex(x => x.InvoiceNumber);

            b.Property(x => x.InvoiceNumber).HasMaxLength(120);
            b.Property(x => x.RawInvoiceDate).HasMaxLength(80);
            b.Property(x => x.RawDueDate).HasMaxLength(80);
            b.Property(x => x.Currency).HasMaxLength(10);
            b.Property(x => x.PaymentTerms).HasMaxLength(200);
            b.Property(x => x.PaymentReference).HasMaxLength(200);

            b.Property(x => x.Subtotal).HasPrecision(18, 4);
            b.Property(x => x.TaxAmount).HasPrecision(18, 4);
            b.Property(x => x.Discount).HasPrecision(18, 4);
            b.Property(x => x.Total).HasPrecision(18, 4);

            b.OwnsOne(x => x.Supplier, sb =>
            {
                sb.Property(p => p.Name).HasColumnName("supplier_name").HasMaxLength(250);
                sb.Property(p => p.Address).HasColumnName("supplier_address").HasMaxLength(500);
                sb.Property(p => p.TaxId).HasColumnName("supplier_tax_id").HasMaxLength(100);
                sb.Property(p => p.Email).HasColumnName("supplier_email").HasMaxLength(200);
                sb.HasIndex(p => p.Name);
            });

            b.OwnsOne(x => x.Customer, cb =>
            {
                cb.Property(p => p.Name).HasColumnName("customer_name").HasMaxLength(250);
                cb.Property(p => p.Address).HasColumnName("customer_address").HasMaxLength(500);
                cb.Property(p => p.TaxId).HasColumnName("customer_tax_id").HasMaxLength(100);
                cb.Property(p => p.Email).HasColumnName("customer_email").HasMaxLength(200);
            });

            b.HasMany(x => x.LineItems)
                .WithOne()
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // InvoiceLineItem
        modelBuilder.Entity<InvoiceLineItem>(b =>
        {
            b.ToTable("invoice_line_items");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.InvoiceId, x.LineNumber });

            b.Property(x => x.Description).HasMaxLength(500);
            b.Property(x => x.Quantity).HasPrecision(18, 4);
            b.Property(x => x.UnitPrice).HasPrecision(18, 4);
            b.Property(x => x.TaxRate).HasPrecision(9, 4);
            b.Property(x => x.TaxAmount).HasPrecision(18, 4);
            b.Property(x => x.Total).HasPrecision(18, 4);
        });

        // ValidationFinding
        modelBuilder.Entity<ValidationFinding>(b =>
        {
            b.ToTable("validation_findings");
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.ExtractionResultId);
            b.HasIndex(x => x.RuleCode);

            b.Property(x => x.RuleCode).HasMaxLength(80).IsRequired();
            b.Property(x => x.FieldPath).HasMaxLength(140);
            b.Property(x => x.Severity).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.Message).HasMaxLength(1000).IsRequired();
        });

        // ExtractionJob
        modelBuilder.Entity<ExtractionJob>(b =>
        {
            b.ToTable("extraction_jobs");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.Status, x.NextAttemptAt });
            b.HasIndex(x => x.DocumentId);

            b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            b.Property(x => x.LockedByWorker).HasMaxLength(120);
            b.Property(x => x.LastError).HasMaxLength(1000);
        });

        // ProcessingAttempt
        modelBuilder.Entity<ProcessingAttempt>(b =>
        {
            b.ToTable("processing_attempts");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.DocumentId, x.StartedAt });
            b.HasIndex(x => x.StartedAt);

            b.Property(x => x.ProviderName).HasMaxLength(80).IsRequired();
            b.Property(x => x.ModelName).HasMaxLength(140).IsRequired();
            b.Property(x => x.ErrorMessage).HasMaxLength(1000);
            b.Property(x => x.ValidationOutcome).HasConversion<string>().HasMaxLength(40);
        });

        // AuditEntry
        modelBuilder.Entity<AuditEntry>(b =>
        {
            b.ToTable("audit_entries");
            b.HasKey(x => x.Id);
            b.HasIndex(x => new { x.DocumentId, x.CreatedAt });

            b.Property(x => x.Action).HasMaxLength(80).IsRequired();
            b.Property(x => x.Actor).HasMaxLength(120).IsRequired();
            b.Property(x => x.Summary).HasMaxLength(1000).IsRequired();
        });

        // SQLite test provider compatibility for DateTimeOffset ordering & range comparisons
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var dtoConverter = new DateTimeOffsetToBinaryConverter();
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                var properties = entityType.ClrType.GetProperties()
                    .Where(p => p.PropertyType == typeof(DateTimeOffset) || p.PropertyType == typeof(DateTimeOffset?));
                foreach (var property in properties)
                {
                    if (!entityType.IsOwned())
                    {
                        modelBuilder.Entity(entityType.Name).Property(property.Name).HasConversion(dtoConverter);
                    }
                }
            }
        }
    }
}
