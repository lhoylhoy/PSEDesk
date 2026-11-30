using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTickerResearchVaultAndScopedKnowledge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TickersCsv",
                table: "KnowledgeDocuments",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TickersCsv",
                table: "KnowledgeChunks",
                type: "TEXT",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "TickerResearchNotes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Ticker = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    AsOfDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    Conviction = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    Body = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false),
                    KpiSummary = table.Column<string>(type: "TEXT", maxLength: 240, nullable: true),
                    SourceAttribution = table.Column<string>(type: "TEXT", maxLength: 160, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TickerResearchNotes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TickerResearchNotes_AsOfDate",
                table: "TickerResearchNotes",
                column: "AsOfDate");

            migrationBuilder.CreateIndex(
                name: "IX_TickerResearchNotes_Ticker_AsOfDate",
                table: "TickerResearchNotes",
                columns: new[] { "Ticker", "AsOfDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TickerResearchNotes");

            migrationBuilder.DropColumn(
                name: "TickersCsv",
                table: "KnowledgeDocuments");

            migrationBuilder.DropColumn(
                name: "TickersCsv",
                table: "KnowledgeChunks");
        }
    }
}
