using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CreditInsight.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CreditInsightDbContext))]
[Migration("20261214000000_ClaudeCallDiagnostics")]
public partial class ClaudeCallDiagnostics : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(
        name: "ClaudeCallsJson", table: "AnalysisResults", type: "nvarchar(max)", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(
        name: "ClaudeCallsJson", table: "AnalysisResults");
}
