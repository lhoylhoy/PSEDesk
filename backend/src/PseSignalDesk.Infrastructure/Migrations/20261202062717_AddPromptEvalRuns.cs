using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPromptEvalRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PromptEvalRuns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EvaluatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Horizon = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Engine = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Model = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    LookbackDays = table.Column<int>(type: "INTEGER", nullable: false),
                    SessionsRequested = table.Column<int>(type: "INTEGER", nullable: false),
                    SessionsEvaluated = table.Column<int>(type: "INTEGER", nullable: false),
                    LlmTotalPicks = table.Column<int>(type: "INTEGER", nullable: false),
                    LlmFilledPicks = table.Column<int>(type: "INTEGER", nullable: false),
                    LlmUnfilledPicks = table.Column<int>(type: "INTEGER", nullable: false),
                    LlmFillRate = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    LlmWinRate = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    LlmMeanRealizedNetR = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    LlmProfitFactor = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    LlmBrierScore = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    LlmTop3Resolved = table.Column<int>(type: "INTEGER", nullable: false),
                    LlmTop3WinRate = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    LlmTop3MeanRealizedNetR = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantTotalPicks = table.Column<int>(type: "INTEGER", nullable: false),
                    QuantFilledPicks = table.Column<int>(type: "INTEGER", nullable: false),
                    QuantUnfilledPicks = table.Column<int>(type: "INTEGER", nullable: false),
                    QuantFillRate = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantWinRate = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantMeanRealizedNetR = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantProfitFactor = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantBrierScore = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantTop3Resolved = table.Column<int>(type: "INTEGER", nullable: false),
                    QuantTop3WinRate = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    QuantTop3MeanRealizedNetR = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    MeanSpearmanRho = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: true),
                    DeltaWinRatePct = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    DeltaMeanRealizedNetR = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    DeltaBrierScore = table.Column<decimal>(type: "TEXT", precision: 9, scale: 4, nullable: false),
                    TotalPromptTokens = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalCompletionTokens = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalLatencyMs = table.Column<int>(type: "INTEGER", nullable: false),
                    ResultPayloadJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PromptEvalRuns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PromptEvalRuns_Horizon_EvaluatedAtUtc",
                table: "PromptEvalRuns",
                columns: new[] { "Horizon", "EvaluatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PromptEvalRuns");
        }
    }
}
