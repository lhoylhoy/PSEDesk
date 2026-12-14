using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPromptEvalVetoCohort : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "VetoBrierScore",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoFillRate",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VetoFilledPicks",
                table: "PromptEvalRuns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoMeanRealizedNetR",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoPrecisionPct",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoProfitFactor",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoTop3MeanRealizedNetR",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VetoTop3Resolved",
                table: "PromptEvalRuns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoTop3WinRate",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VetoTotalPicks",
                table: "PromptEvalRuns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VetoUnfilledPicks",
                table: "PromptEvalRuns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoWinRate",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VetoedCount",
                table: "PromptEvalRuns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoedMeanRealizedNetR",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VetoedResolvedCount",
                table: "PromptEvalRuns",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VetoedWinRate",
                table: "PromptEvalRuns",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VetoBrierScore",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoFillRate",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoFilledPicks",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoMeanRealizedNetR",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoPrecisionPct",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoProfitFactor",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoTop3MeanRealizedNetR",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoTop3Resolved",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoTop3WinRate",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoTotalPicks",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoUnfilledPicks",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoWinRate",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoedCount",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoedMeanRealizedNetR",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoedResolvedCount",
                table: "PromptEvalRuns");

            migrationBuilder.DropColumn(
                name: "VetoedWinRate",
                table: "PromptEvalRuns");
        }
    }
}
