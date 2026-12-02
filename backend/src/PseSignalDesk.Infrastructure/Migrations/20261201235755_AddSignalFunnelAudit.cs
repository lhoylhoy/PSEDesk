using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSignalFunnelAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SignalFunnelEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SignalRunId = table.Column<int>(type: "INTEGER", nullable: false),
                    Ticker = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Disposition = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    QuantPreScore = table.Column<int>(type: "INTEGER", nullable: false),
                    QuantRank = table.Column<int>(type: "INTEGER", nullable: true),
                    HorizonScore = table.Column<decimal>(type: "TEXT", nullable: true),
                    TrapFlagsCsv = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    GateDetail = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    ReferenceEntryPrice = table.Column<decimal>(type: "TEXT", nullable: true),
                    ReferenceStopLoss = table.Column<decimal>(type: "TEXT", nullable: true),
                    ReferenceTargetPrice = table.Column<decimal>(type: "TEXT", nullable: true),
                    ReferenceNetRiskReward = table.Column<decimal>(type: "TEXT", nullable: true),
                    AvgTurnover20dPhp = table.Column<decimal>(type: "TEXT", nullable: false),
                    MedianTurnover20dPhp = table.Column<decimal>(type: "TEXT", nullable: false),
                    ActiveTradingDays20d = table.Column<int>(type: "INTEGER", nullable: false),
                    OutcomeStatus = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    OutcomeDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    OutcomeExitPrice = table.Column<decimal>(type: "TEXT", nullable: true),
                    RealizedNetR = table.Column<decimal>(type: "TEXT", nullable: true),
                    OutcomeCause = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    BarsHeld = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SignalFunnelEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SignalFunnelEntries_SignalRuns_SignalRunId",
                        column: x => x.SignalRunId,
                        principalTable: "SignalRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SignalFunnelEntries_Disposition",
                table: "SignalFunnelEntries",
                column: "Disposition");

            migrationBuilder.CreateIndex(
                name: "IX_SignalFunnelEntries_OutcomeStatus",
                table: "SignalFunnelEntries",
                column: "OutcomeStatus");

            migrationBuilder.CreateIndex(
                name: "IX_SignalFunnelEntries_SignalRunId_Ticker",
                table: "SignalFunnelEntries",
                columns: new[] { "SignalRunId", "Ticker" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SignalFunnelEntries_Ticker",
                table: "SignalFunnelEntries",
                column: "Ticker");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SignalFunnelEntries");
        }
    }
}
