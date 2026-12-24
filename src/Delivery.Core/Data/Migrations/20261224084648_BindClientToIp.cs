using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivery.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class BindClientToIp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "client_name",
                table: "ip_access_entries",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "client_name",
                table: "ip_access_entries");
        }
    }
}
