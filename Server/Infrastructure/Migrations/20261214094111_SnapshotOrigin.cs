using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gaeco.PlatformConfig.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SnapshotOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Project",
                table: "AppObservations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Project",
                table: "AppObservations");
        }
    }
}
