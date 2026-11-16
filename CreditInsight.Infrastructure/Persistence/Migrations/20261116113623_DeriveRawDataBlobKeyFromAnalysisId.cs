using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeriveRawDataBlobKeyFromAnalysisId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The blob name is derived from AnalysisId (RawDataBlobKey.For), so storing it is redundant.
            migrationBuilder.DropIndex(
                name: "IX_AnalysisInputs_RawDataBlobKey",
                table: "AnalysisInputs");

            migrationBuilder.DropColumn(
                name: "RawDataBlobKey",
                table: "AnalysisInputs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RawDataBlobKey",
                table: "AnalysisInputs",
                type: "nvarchar(1024)",
                maxLength: 1024,
                nullable: false,
                defaultValue: "");

            // Restore each key as RawDataBlobKey.For produced it, so the unique index can be created again.
            migrationBuilder.Sql(
                "UPDATE [AnalysisInputs] SET [RawDataBlobKey] = LOWER(CONVERT(nvarchar(36), [AnalysisId])) + '.json';");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisInputs_RawDataBlobKey",
                table: "AnalysisInputs",
                column: "RawDataBlobKey",
                unique: true);
        }
    }
}
