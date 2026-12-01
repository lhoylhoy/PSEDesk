using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PseSignalDesk.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSignalOutcomeCause : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OutcomeCause",
                table: "SignalItems",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                // "NONE" rather than the generated empty string: a pre-existing row has no diagnosis,
                // and an empty string is not a member name the enum converter can read back.
                defaultValue: "NONE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OutcomeCause",
                table: "SignalItems");
        }
    }
}
