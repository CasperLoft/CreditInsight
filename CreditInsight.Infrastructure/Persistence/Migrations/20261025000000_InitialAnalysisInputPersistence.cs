using System;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CreditInsightDbContext))]
[Migration("20261025000000_InitialAnalysisInputPersistence")]
public partial class InitialAnalysisInputPersistence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AnalysisInputs",
            columns: table => new
            {
                AnalysisId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProviderName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ProviderSessionId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                RawProviderSessionJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                RetrievedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_AnalysisInputs", x => x.AnalysisId));

        migrationBuilder.CreateTable(
            name: "RawProviderResponsePages",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                AnalysisId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccountId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                PageOrder = table.Column<int>(type: "int", nullable: false),
                RawJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                RetrievedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RawProviderResponsePages", x => x.Id);
                table.ForeignKey(
                    name: "FK_RawProviderResponsePages_AnalysisInputs_AnalysisId",
                    column: x => x.AnalysisId,
                    principalTable: "AnalysisInputs",
                    principalColumn: "AnalysisId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RawProviderResponsePages_AnalysisId_AccountId_PageOrder",
            table: "RawProviderResponsePages",
            columns: new[] { "AnalysisId", "AccountId", "PageOrder" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "RawProviderResponsePages");
        migrationBuilder.DropTable(name: "AnalysisInputs");
    }
}
