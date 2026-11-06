using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AnalysisResultPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AnalysisResults",
                columns: table => new
                {
                    AnalysisId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    AnalysedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalysisResults", x => x.AnalysisId);
                    table.ForeignKey(
                        name: "FK_AnalysisResults_AnalysisInputs_AnalysisId",
                        column: x => x.AnalysisId,
                        principalTable: "AnalysisInputs",
                        principalColumn: "AnalysisId",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnalysisResults");
        }
    }
}
