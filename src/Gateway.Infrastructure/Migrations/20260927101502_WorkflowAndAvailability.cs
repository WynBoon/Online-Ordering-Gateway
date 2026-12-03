using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkflowAndAvailability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "DefaultDeviceFunctions",
                table: "Stores",
                type: "int",
                nullable: false,
                defaultValue: 511,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 127);

            migrationBuilder.AddColumn<bool>(
                name: "AutoAcceptOrders",
                table: "Stores",
                type: "bit",
                nullable: false,
                defaultValue: true);

            // AcceptOrder (128) + ManageAvailability (256) for existing kitchen devices.
            migrationBuilder.Sql("UPDATE Stores SET DefaultDeviceFunctions = DefaultDeviceFunctions | 384");
            migrationBuilder.Sql("UPDATE StoreDevices SET Functions = Functions | 384");

            migrationBuilder.CreateTable(
                name: "StoreItemAvailabilities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalProductId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UnavailableUntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreItemAvailabilities", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreItemAvailabilities_StoreId",
                table: "StoreItemAvailabilities",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreItemAvailabilities_StoreId_ExternalProductId",
                table: "StoreItemAvailabilities",
                columns: new[] { "StoreId", "ExternalProductId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StoreItemAvailabilities");

            migrationBuilder.DropColumn(
                name: "AutoAcceptOrders",
                table: "Stores");

            migrationBuilder.AlterColumn<int>(
                name: "DefaultDeviceFunctions",
                table: "Stores",
                type: "int",
                nullable: false,
                defaultValue: 127,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 511);
        }
    }
}
