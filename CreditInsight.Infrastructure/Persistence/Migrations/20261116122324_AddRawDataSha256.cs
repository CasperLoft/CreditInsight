using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRawDataSha256 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing rows have no hash, and SQL cannot compute one from the blob. The POC holds development data
            // only, so those analyses are removed rather than left unverifiable; orphan cleanup removes their blobs.
            migrationBuilder.Sql("DELETE FROM [AnalysisResults];");
            migrationBuilder.Sql("DELETE FROM [AnalysisInputs];");

            migrationBuilder.AddColumn<byte[]>(
                name: "RawDataSha256",
                table: "AnalysisInputs",
                type: "binary(32)",
                fixedLength: true,
                maxLength: 32,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RawDataSha256",
                table: "AnalysisInputs");
        }
    }
}
