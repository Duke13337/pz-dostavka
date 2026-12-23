using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivery.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddImportRunSheetStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "sheet_stats_json",
                table: "import_runs",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "sheet_stats_json",
                table: "import_runs");
        }
    }
}
