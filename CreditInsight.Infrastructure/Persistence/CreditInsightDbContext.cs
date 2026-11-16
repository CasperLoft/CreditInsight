using CreditInsight.Application.Analysis;
using CreditInsight.Infrastructure.RawData;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

public sealed class CreditInsightDbContext(DbContextOptions<CreditInsightDbContext> options) : DbContext(options)
{
    public DbSet<AnalysisInputEntity> AnalysisInputs => Set<AnalysisInputEntity>();

    public DbSet<AnalysisResultEntity> AnalysisResults => Set<AnalysisResultEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var usesSqlServer = Database.IsSqlServer();

        // The raw provider data lives only in blob storage, in the blob named after AnalysisId.
        modelBuilder.Entity<AnalysisInputEntity>(entity =>
        {
            entity.ToTable("AnalysisInputs");
            entity.HasKey(x => x.AnalysisId);
            entity.Property(x => x.ProviderName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ProviderSessionId).HasMaxLength(256);
            entity.Property(x => x.RetrievedAtUtc).IsRequired();
            // SHA-256 of the blob as uploaded. Kept apart from the blob, so a changed blob is detected on read.
            entity.Property(x => x.RawDataSha256).HasMaxLength(RawDataHash.Length).IsFixedLength().IsRequired();
        });

        // One result per stored input. The whole result is kept as JSON: for the POC it is only read back whole.
        modelBuilder.Entity<AnalysisResultEntity>(entity =>
        {
            entity.ToTable("AnalysisResults");
            entity.HasKey(x => x.AnalysisId);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.AnalysedAtUtc).IsRequired();
            var resultJson = entity.Property(x => x.ResultJson).IsRequired();
            if (usesSqlServer)
            {
                resultJson.HasColumnType("nvarchar(max)");
            }
            entity.HasOne(x => x.AnalysisInput)
                .WithOne()
                .HasForeignKey<AnalysisResultEntity>(x => x.AnalysisId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

public sealed class AnalysisInputEntity
{
    public Guid AnalysisId { get; set; }
    public string ProviderName { get; set; } = null!;
    public string? ProviderSessionId { get; set; }
    public DateTimeOffset RetrievedAtUtc { get; set; }
    public byte[] RawDataSha256 { get; set; } = null!;
}

public sealed class AnalysisResultEntity
{
    public Guid AnalysisId { get; set; }
    public AnalysisStatus Status { get; set; }
    public DateTimeOffset AnalysedAtUtc { get; set; }
    public string ResultJson { get; set; } = null!;
    public AnalysisInputEntity AnalysisInput { get; set; } = null!;
}
