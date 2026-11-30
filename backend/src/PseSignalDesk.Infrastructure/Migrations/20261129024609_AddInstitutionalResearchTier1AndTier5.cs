using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInstitutionalResearchTier1AndTier5 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "CopperChange20dPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CopperUsd",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DxyChange20dPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DxyClose",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EmbChange20dPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EmbCloseUsd",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GoldChange20dPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GoldUsd",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Us10Y3MSpreadBps",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Us3MYieldPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VixChange20dPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VixClose",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InsiderTransactions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Ticker = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    EdgeNo = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    RowOrdinal = table.Column<int>(type: "INTEGER", nullable: false),
                    AnnouncedDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    TransactionDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    InsiderName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    InsiderRole = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    SecurityType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Direction = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Shares = table.Column<long>(type: "INTEGER", nullable: false),
                    PricePerSharePhp = table.Column<decimal>(type: "TEXT", nullable: true),
                    TotalValuePhp = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    OwnershipForm = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InsiderTransactions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MacroCalendarEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    EventDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", maxLength: 24, nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    Impact = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 400, nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MacroCalendarEvents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StockFundamentalSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Ticker = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    AsOfDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    FetchedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    MarketCapPhp = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    OutstandingShares = table.Column<long>(type: "INTEGER", nullable: true),
                    FreeFloatPct = table.Column<decimal>(type: "TEXT", nullable: true),
                    ForeignOwnershipLimitPct = table.Column<decimal>(type: "TEXT", nullable: true),
                    ReportingCurrency = table.Column<string>(type: "TEXT", maxLength: 12, nullable: false),
                    ReportingUnitScale = table.Column<decimal>(type: "TEXT", nullable: false),
                    AnnualPeriodEnd = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    QuarterlyPeriodEnd = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    AnnualRevenue = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorAnnualRevenue = table.Column<decimal>(type: "TEXT", nullable: true),
                    AnnualNetIncomeParent = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorAnnualNetIncomeParent = table.Column<decimal>(type: "TEXT", nullable: true),
                    AnnualEpsBasic = table.Column<decimal>(type: "TEXT", nullable: true),
                    AnnualEpsDiluted = table.Column<decimal>(type: "TEXT", nullable: true),
                    QuarterlyRevenue3m = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorQuarterlyRevenue3m = table.Column<decimal>(type: "TEXT", nullable: true),
                    YtdRevenue = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorYtdRevenue = table.Column<decimal>(type: "TEXT", nullable: true),
                    QuarterlyNetIncomeParent3m = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorQuarterlyNetIncomeParent3m = table.Column<decimal>(type: "TEXT", nullable: true),
                    YtdNetIncomeParent = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorYtdNetIncomeParent = table.Column<decimal>(type: "TEXT", nullable: true),
                    YtdEpsBasic = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorYtdEpsBasic = table.Column<decimal>(type: "TEXT", nullable: true),
                    YtdEpsDiluted = table.Column<decimal>(type: "TEXT", nullable: true),
                    PriorYtdEpsDiluted = table.Column<decimal>(type: "TEXT", nullable: true),
                    TotalAssets = table.Column<decimal>(type: "TEXT", nullable: true),
                    TotalLiabilities = table.Column<decimal>(type: "TEXT", nullable: true),
                    StockholdersEquityParent = table.Column<decimal>(type: "TEXT", nullable: true),
                    BookValuePerShare = table.Column<decimal>(type: "TEXT", nullable: true),
                    TtmEpsPhp = table.Column<decimal>(type: "TEXT", nullable: true),
                    BookValuePerSharePhp = table.Column<decimal>(type: "TEXT", nullable: true),
                    PeRatio = table.Column<decimal>(type: "TEXT", nullable: true),
                    PbRatio = table.Column<decimal>(type: "TEXT", nullable: true),
                    RoePct = table.Column<decimal>(type: "TEXT", nullable: true),
                    NetMarginPct = table.Column<decimal>(type: "TEXT", nullable: true),
                    LiabilitiesToEquity = table.Column<decimal>(type: "TEXT", nullable: true),
                    RevenueGrowthYoYPct = table.Column<decimal>(type: "TEXT", nullable: true),
                    NetIncomeGrowthYoYPct = table.Column<decimal>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockFundamentalSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InsiderTransactions_EdgeNo_RowOrdinal",
                table: "InsiderTransactions",
                columns: new[] { "EdgeNo", "RowOrdinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InsiderTransactions_Ticker_AnnouncedDate",
                table: "InsiderTransactions",
                columns: new[] { "Ticker", "AnnouncedDate" });

            migrationBuilder.CreateIndex(
                name: "IX_MacroCalendarEvents_EventDate",
                table: "MacroCalendarEvents",
                column: "EventDate");

            migrationBuilder.CreateIndex(
                name: "IX_MacroCalendarEvents_EventDate_Category_Title",
                table: "MacroCalendarEvents",
                columns: new[] { "EventDate", "Category", "Title" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockFundamentalSnapshots_AsOfDate",
                table: "StockFundamentalSnapshots",
                column: "AsOfDate");

            migrationBuilder.CreateIndex(
                name: "IX_StockFundamentalSnapshots_Ticker_AsOfDate",
                table: "StockFundamentalSnapshots",
                columns: new[] { "Ticker", "AsOfDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InsiderTransactions");

            migrationBuilder.DropTable(
                name: "MacroCalendarEvents");

            migrationBuilder.DropTable(
                name: "StockFundamentalSnapshots");

            migrationBuilder.DropColumn(
                name: "CopperChange20dPct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "CopperUsd",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "DxyChange20dPct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "DxyClose",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "EmbChange20dPct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "EmbCloseUsd",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "GoldChange20dPct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "GoldUsd",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "Us10Y3MSpreadBps",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "Us3MYieldPct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "VixChange20dPct",
                table: "DailyMarketSnapshots");

            migrationBuilder.DropColumn(
                name: "VixClose",
                table: "DailyMarketSnapshots");
        }
    }
}
