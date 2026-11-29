using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddForecastAccuracyAndProxyTrend : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ConditionalAvgLossR",
                table: "TrainedHorizonModels",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ConditionalAvgWinR",
                table: "TrainedHorizonModels",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedCalibrationError",
                table: "TrainedHorizonModels",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedRWeightsJson",
                table: "TrainedHorizonModels",
                type: "TEXT",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PolicyExpectancyR",
                table: "TrainedHorizonModels",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ValidationFoldCount",
                table: "TrainedHorizonModels",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "BarrierStatsJson",
                table: "StockDailyMetrics",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "IndexSma50VsSma200Pct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "IndexVsSma200Pct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "IndexVsSma50Pct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConditionalAvgLossR",
                table: "TrainedHorizonModels");

            migrationBuilder.DropColumn(
                name: "ConditionalAvgWinR",
                table: "TrainedHorizonModels");

            migrationBuilder.DropColumn(
                name: "ExpectedCalibrationError",
                table: "TrainedHorizonModels");

            migrationBuilder.DropColumn(
                name: "ExpectedRWeightsJson",
                table: "TrainedHorizonModels");

            migrationBuilder.DropColumn(
                name: "PolicyExpectancyR",
                table: "TrainedHorizonModels");

            migrationBuilder.DropColumn(
                name: "ValidationFoldCount",
                table: "TrainedHorizonModels");

            migrationBuilder.DropColumn(
                name: "BarrierStatsJson",
                table: "StockDailyMetrics");

            migrationBuilder.DropColumn(
                name: "IndexSma50VsSma200Pct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "IndexVsSma200Pct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "IndexVsSma50Pct",
                table: "DailyMarketSnapshots");
        }
    }
}
