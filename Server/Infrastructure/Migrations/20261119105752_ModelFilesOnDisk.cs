using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gaeco.PlatformConfig.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ModelFilesOnDisk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Content",
                table: "AppModels");

            migrationBuilder.DropColumn(
                name: "Content",
                table: "AppModelFiles");

            migrationBuilder.AddColumn<long>(
                name: "Size",
                table: "AppModels",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "Size",
                table: "AppModelFiles",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Size",
                table: "AppModels");

            migrationBuilder.DropColumn(
                name: "Size",
                table: "AppModelFiles");

            migrationBuilder.AddColumn<byte[]>(
                name: "Content",
                table: "AppModels",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "Content",
                table: "AppModelFiles",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0]);
        }
    }
}
