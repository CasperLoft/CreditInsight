using CreditInsight.Application.Analysis;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure.RawData;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

public sealed class CreditInsightDbContext(DbContextOptions<CreditInsightDbContext> options) : DbContext(options)
{
    public DbSet<AnalysisInputEntity> AnalysisInputs => Set<AnalysisInputEntity>();

    public DbSet<AnalysisResultEntity> AnalysisResults => Set<AnalysisResultEntity>();

    public DbSet<TransactionEntity> Transactions => Set<TransactionEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var usesSqlServer = Database.IsSqlServer();

        // One row per normalized transaction. The Source* columns point into the raw blob for audit only; nothing
        // downstream (Analyser, flags) may use them.
        modelBuilder.Entity<TransactionEntity>(entity =>
        {
            entity.ToTable("Transactions");
            entity.HasKey(x => x.TransactionId);
            entity.Property(x => x.TransactionId).ValueGeneratedNever();
            entity.Property(x => x.AccountId).HasMaxLength(TransactionColumnLimits.AccountId).IsRequired();
            entity.Property(x => x.EntryReference).HasMaxLength(TransactionColumnLimits.EntryReference);
            entity.Property(x => x.AmountMinor).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(TransactionColumnLimits.Currency).IsRequired();
            entity.Property(x => x.Direction).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(x => x.Counterparty).HasMaxLength(TransactionColumnLimits.Counterparty);
            entity.Property(x => x.MerchantCategoryCode)
                .HasMaxLength(TransactionColumnLimits.MerchantCategoryCode)
                .IsFixedLength();
            var description = entity.Property(x => x.Description);
            if (usesSqlServer)
            {
                description.HasColumnType("nvarchar(max)");
            }
            entity.Property(x => x.SourceAccountId).HasMaxLength(TransactionColumnLimits.AccountId).IsRequired();
            entity.HasIndex(x => x.AnalysisId);
            entity.HasOne<AnalysisInputEntity>()
                .WithMany()
                .HasForeignKey(x => x.AnalysisId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // The raw provider data lives only in blob storage, in the blob named after AnalysisId.
        modelBuilder.Entity<AnalysisInputEntity>(entity =>
        {
            entity.ToTable("AnalysisInputs");
            entity.HasKey(x => x.AnalysisId);
            entity.Property(x => x.ProviderName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.ProviderSessionId).HasMaxLength(256);
            entity.Property(x => x.AccountHolderName).HasMaxLength(AccountHolderName.MaxLength);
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
            var claudeCallsJson = entity.Property(x => x.ClaudeCallsJson);
            if (usesSqlServer)
            {
                resultJson.HasColumnType("nvarchar(max)");
                claudeCallsJson.HasColumnType("nvarchar(max)");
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
    public string? AccountHolderName { get; set; }
    public DateTimeOffset RetrievedAtUtc { get; set; }
    public byte[] RawDataSha256 { get; set; } = null!;
}

public sealed class TransactionEntity
{
    public Guid TransactionId { get; set; }
    public Guid AnalysisId { get; set; }
    public string AccountId { get; set; } = null!;
    public string? EntryReference { get; set; }
    public long AmountMinor { get; set; }
    public string Currency { get; set; } = null!;
    public TransactionDirection Direction { get; set; }
    public DateOnly? BookingDate { get; set; }
    public DateOnly? TransactionDate { get; set; }
    public DateOnly? ValueDate { get; set; }
    public string? Counterparty { get; set; }
    public string? MerchantCategoryCode { get; set; }
    public string? Description { get; set; }
    public string SourceAccountId { get; set; } = null!;
    public int SourcePageOrder { get; set; }
    public int SourceIndex { get; set; }
}

public sealed class AnalysisResultEntity
{
    public Guid AnalysisId { get; set; }
    public AnalysisStatus Status { get; set; }
    public DateTimeOffset AnalysedAtUtc { get; set; }
    public string ResultJson { get; set; } = null!;
    public string? ClaudeCallsJson { get; set; }
    public AnalysisInputEntity AnalysisInput { get; set; } = null!;
}
