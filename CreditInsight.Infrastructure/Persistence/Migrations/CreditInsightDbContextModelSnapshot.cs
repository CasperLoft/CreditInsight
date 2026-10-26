using System;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CreditInsightDbContext))]
partial class CreditInsightDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.5");
        modelBuilder.HasAnnotation("Relational:MaxIdentifierLength", 128);
        modelBuilder.UseIdentityColumns();

        modelBuilder.Entity("CreditInsight.Infrastructure.Persistence.AnalysisInputEntity", b =>
        {
            b.Property<Guid>("AnalysisId").HasColumnType("uniqueidentifier");
            b.Property<string>("ProviderName").IsRequired().HasMaxLength(100).HasColumnType("nvarchar(100)");
            b.Property<string>("ProviderSessionId").HasMaxLength(256).HasColumnType("nvarchar(256)");
            b.Property<string>("RawProviderSessionJson").IsRequired().HasColumnType("nvarchar(max)");
            b.Property<DateTimeOffset>("RetrievedAtUtc").HasColumnType("datetimeoffset");
            b.HasKey("AnalysisId");
            b.ToTable("AnalysisInputs");
        });

        modelBuilder.Entity("CreditInsight.Infrastructure.Persistence.RawProviderResponsePageEntity", b =>
        {
            b.Property<long>("Id").ValueGeneratedOnAdd().HasColumnType("bigint").UseIdentityColumn();
            b.Property<Guid>("AnalysisId").HasColumnType("uniqueidentifier");
            b.Property<string>("AccountId").IsRequired().HasMaxLength(256).HasColumnType("nvarchar(256)");
            b.Property<int>("PageOrder").HasColumnType("int");
            b.Property<string>("RawJson").IsRequired().HasColumnType("nvarchar(max)");
            b.Property<DateTimeOffset>("RetrievedAtUtc").HasColumnType("datetimeoffset");
            b.HasKey("Id");
            b.HasIndex("AnalysisId", "AccountId", "PageOrder").IsUnique();
            b.ToTable("RawProviderResponsePages");
        });

        modelBuilder.Entity("CreditInsight.Infrastructure.Persistence.RawProviderResponsePageEntity", b =>
        {
            b.HasOne("CreditInsight.Infrastructure.Persistence.AnalysisInputEntity", "AnalysisInput")
                .WithMany("RawProviderResponsePages")
                .HasForeignKey("AnalysisId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            b.Navigation("AnalysisInput");
        });

        modelBuilder.Entity("CreditInsight.Infrastructure.Persistence.AnalysisInputEntity", b =>
        {
            b.Navigation("RawProviderResponsePages");
        });
    }
}
