using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPricingRuleVersionAndIndexReturn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PricingRuleVersion",
                table: "SignalRuns",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PricingRuleVersion",
                table: "SignalItems",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "IndexReturn1dPct",
                table: "DailyMarketSnapshots",
                type: "TEXT",
                precision: 9,
                scale: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PricingRuleVersion",
                table: "SignalRuns");

            migrationBuilder.DropColumn(
                name: "PricingRuleVersion",
                table: "SignalItems");

            migrationBuilder.DropColumn(
                name: "IndexReturn1dPct",
                table: "DailyMarketSnapshots");
        }
    }
}
