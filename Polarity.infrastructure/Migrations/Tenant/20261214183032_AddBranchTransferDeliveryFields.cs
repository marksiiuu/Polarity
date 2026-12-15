using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polarity.infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddBranchTransferDeliveryFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PurchaseRequestId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceBranchId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TargetBranchId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TransferProductId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferProductName",
                table: "DeliveryOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TransferQuantity",
                table: "DeliveryOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PurchaseRequestId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "SourceBranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "TargetBranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "TransferProductId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "TransferProductName",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "TransferQuantity",
                table: "DeliveryOrders");
        }
    }
}
