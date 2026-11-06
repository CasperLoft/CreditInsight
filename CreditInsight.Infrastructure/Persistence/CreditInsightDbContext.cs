using CreditInsight.Application.Analysis;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

public sealed class CreditInsightDbContext(DbContextOptions<CreditInsightDbContext> options) : DbContext(options)
{
    public DbSet<AnalysisInputEntity> AnalysisInputs => Set<AnalysisInputEntity>();

    public DbSet<RawProviderResponsePageEntity> RawProviderResponsePages => Set<RawProviderResponsePageEntity>();

    public DbSet<AnalysisResultEntity> AnalysisResults => Set<AnalysisResultEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var usesSqlServer = Database.IsSqlServer();

        modelBuilder.Entity<AnalysisInputEntity>(entity =>
        {
            entity.ToTable("AnalysisInputs");
            entity.HasKey(x => x.AnalysisId);
            entity.Property(x => x.ProviderName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ProviderSessionId).HasMaxLength(256);
            var rawProviderSessionJson = entity.Property(x => x.RawProviderSessionJson).IsRequired();
            if (usesSqlServer)
            {
                rawProviderSessionJson.HasColumnType("nvarchar(max)");
            }
            entity.Property(x => x.RetrievedAtUtc).IsRequired();
            entity.HasMany(x => x.RawProviderResponsePages)
                .WithOne(x => x.AnalysisInput)
                .HasForeignKey(x => x.AnalysisId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RawProviderResponsePageEntity>(entity =>
        {
            entity.ToTable("RawProviderResponsePages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.AccountId).HasMaxLength(256).IsRequired();
            var rawJson = entity.Property(x => x.RawJson).IsRequired();
            if (usesSqlServer)
            {
                rawJson.HasColumnType("nvarchar(max)");
            }
            entity.Property(x => x.RetrievedAtUtc).IsRequired();
            entity.HasIndex(x => new { x.AnalysisId, x.AccountId, x.PageOrder }).IsUnique();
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
    public string RawProviderSessionJson { get; set; } = null!;
    public DateTimeOffset RetrievedAtUtc { get; set; }
    public List<RawProviderResponsePageEntity> RawProviderResponsePages { get; set; } = [];
}

public sealed class RawProviderResponsePageEntity
{
    public long Id { get; set; }
    public Guid AnalysisId { get; set; }
    public string AccountId { get; set; } = null!;
    public int PageOrder { get; set; }
    public string RawJson { get; set; } = null!;
    public DateTimeOffset RetrievedAtUtc { get; set; }
    public AnalysisInputEntity AnalysisInput { get; set; } = null!;
}

public sealed class AnalysisResultEntity
{
    public Guid AnalysisId { get; set; }
    public AnalysisStatus Status { get; set; }
    public DateTimeOffset AnalysedAtUtc { get; set; }
    public string ResultJson { get; set; } = null!;
    public AnalysisInputEntity AnalysisInput { get; set; } = null!;
}
