using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gaeco.PlatformConfig.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppClientOwners",
                columns: table => new
                {
                    ClientId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PackageId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppClientOwners", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "AppDeployments",
                columns: table => new
                {
                    OperationId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PackageId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Stack = table.Column<string>(type: "text", nullable: false),
                    Clients = table.Column<string>(type: "jsonb", nullable: false),
                    Added = table.Column<string>(type: "jsonb", nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppDeployments", x => x.OperationId);
                });

            migrationBuilder.CreateTable(
                name: "AppModelFiles",
                columns: table => new
                {
                    OperationId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    PackageId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Identifier = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppModelFiles", x => new { x.OperationId, x.Path });
                });

            migrationBuilder.CreateTable(
                name: "AppModels",
                columns: table => new
                {
                    PackageId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Path = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UploadedHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ModelId = table.Column<Guid>(type: "uuid", nullable: true),
                    Identifier = table.Column<string>(type: "text", nullable: true),
                    Archived = table.Column<bool>(type: "boolean", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppModels", x => new { x.PackageId, x.Path });
                });

            migrationBuilder.CreateTable(
                name: "AppObservations",
                columns: table => new
                {
                    ClientId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Client = table.Column<string>(type: "jsonb", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppObservations", x => x.ClientId);
                });

            migrationBuilder.CreateTable(
                name: "AppRegistrations",
                columns: table => new
                {
                    PackageId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Stack = table.Column<string>(type: "text", nullable: false),
                    Clients = table.Column<string>(type: "jsonb", nullable: false),
                    Uninstalled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppRegistrations", x => x.PackageId);
                });

            migrationBuilder.CreateTable(
                name: "PluginSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Plugins = table.Column<string>(type: "jsonb", nullable: false),
                    Containers = table.Column<string>(type: "jsonb", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PluginSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppClientOwners_PackageId",
                table: "AppClientOwners",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_AppDeployments_State",
                table: "AppDeployments",
                column: "State");

            migrationBuilder.CreateIndex(
                name: "IX_AppModelFiles_PackageId",
                table: "AppModelFiles",
                column: "PackageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppClientOwners");

            migrationBuilder.DropTable(
                name: "AppDeployments");

            migrationBuilder.DropTable(
                name: "AppModelFiles");

            migrationBuilder.DropTable(
                name: "AppModels");

            migrationBuilder.DropTable(
                name: "AppObservations");

            migrationBuilder.DropTable(
                name: "AppRegistrations");

            migrationBuilder.DropTable(
                name: "PluginSnapshots");
        }
    }
}
