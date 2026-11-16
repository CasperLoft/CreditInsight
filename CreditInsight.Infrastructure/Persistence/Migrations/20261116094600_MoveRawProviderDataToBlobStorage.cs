using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveRawProviderDataToBlobStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Raw provider data now lives only in blob storage. Existing analyses have no blob to point to, and the
            // POC holds development data only, so they are removed rather than migrated.
            migrationBuilder.Sql("DELETE FROM [AnalysisResults];");
            migrationBuilder.Sql("DELETE FROM [AnalysisInputs];");

            migrationBuilder.DropTable(
                name: "RawProviderResponsePages");

            migrationBuilder.DropColumn(
                name: "RawProviderSessionJson",
                table: "AnalysisInputs");

            migrationBuilder.AddColumn<string>(
                name: "RawDataBlobKey",
                table: "AnalysisInputs",
                type: "nvarchar(1024)",
                maxLength: 1024,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisInputs_RawDataBlobKey",
                table: "AnalysisInputs",
                column: "RawDataBlobKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AnalysisInputs_RawDataBlobKey",
                table: "AnalysisInputs");

            migrationBuilder.DropColumn(
                name: "RawDataBlobKey",
                table: "AnalysisInputs");

            migrationBuilder.AddColumn<string>(
                name: "RawProviderSessionJson",
                table: "AnalysisInputs",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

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
    }
}
