using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polarity.infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class ConnectProcurementAndDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BaselineTotalAmount",
                table: "PurchaseOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DelayDiscountAmount",
                table: "PurchaseOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DelayDiscountPercent",
                table: "PurchaseOrders",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DelayReason",
                table: "PurchaseOrders",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDelayed",
                table: "PurchaseOrders",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LinkedDeliveryNumber",
                table: "PurchaseOrders",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LinkedDeliveryOrderId",
                table: "PurchaseOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PriceVarianceAmount",
                table: "PurchaseOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BaselineUnitCost",
                table: "PurchaseOrderItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DelayDiscountAmount",
                table: "GoodsReceipts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DelayDiscountPercent",
                table: "GoodsReceipts",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryNumber",
                table: "GoodsReceipts",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeliveryOrderId",
                table: "GoodsReceipts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDelayed",
                table: "GoodsReceipts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "DelayDiscountAmount",
                table: "DeliveryOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DelayDiscountPercent",
                table: "DeliveryOrders",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryType",
                table: "DeliveryOrders",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Outbound Customer");

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedTotalAmount",
                table: "DeliveryOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GoodsReceiptId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoodsReceiptNumber",
                table: "DeliveryOrders",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDelayed",
                table: "DeliveryOrders",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PoNumber",
                table: "DeliveryOrders",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PurchaseOrderId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceivedBy",
                table: "DeliveryOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SupplierId",
                table: "DeliveryOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupplierName",
                table: "DeliveryOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BaselineTotalAmount",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "DelayDiscountAmount",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "DelayDiscountPercent",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "DelayReason",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "IsDelayed",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "LinkedDeliveryNumber",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "LinkedDeliveryOrderId",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "PriceVarianceAmount",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "BaselineUnitCost",
                table: "PurchaseOrderItems");

            migrationBuilder.DropColumn(
                name: "DelayDiscountAmount",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "DelayDiscountPercent",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "DeliveryNumber",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "DeliveryOrderId",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "IsDelayed",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "DelayDiscountAmount",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "DelayDiscountPercent",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "DeliveryType",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "ExpectedTotalAmount",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "GoodsReceiptId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "GoodsReceiptNumber",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "IsDelayed",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "PoNumber",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "PurchaseOrderId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "ReceivedBy",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "SupplierId",
                table: "DeliveryOrders");

            migrationBuilder.DropColumn(
                name: "SupplierName",
                table: "DeliveryOrders");
        }
    }
}
