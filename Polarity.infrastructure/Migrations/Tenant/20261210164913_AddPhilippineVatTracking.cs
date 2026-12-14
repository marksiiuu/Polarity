using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polarity.infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddPhilippineVatTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsVatRegistered",
                table: "Suppliers",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "TinNumber",
                table: "Suppliers",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsTaxInclusive",
                table: "Sales",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TaxClassification",
                table: "Sales",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "VATable");

            migrationBuilder.AddColumn<decimal>(
                name: "InputVatAmount",
                table: "PurchaseOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsTaxInclusive",
                table: "PurchaseOrders",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TaxClassification",
                table: "PurchaseOrders",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "VATable");

            migrationBuilder.AddColumn<decimal>(
                name: "VatRate",
                table: "PurchaseOrders",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "InputVatAmount",
                table: "GoodsReceipts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsTaxInclusive",
                table: "GoodsReceipts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TaxClassification",
                table: "GoodsReceipts",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "VATable");

            migrationBuilder.AddColumn<decimal>(
                name: "VatRate",
                table: "GoodsReceipts",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "TaxAdjustments",
                columns: table => new
                {
                    TaxAdjustmentId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AdjustmentNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AdjustmentDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TaxPeriod = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AdjustmentType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RecordedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RecordedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxAdjustments", x => x.TaxAdjustmentId);
                });

            migrationBuilder.CreateTable(
                name: "TaxConfigurations",
                columns: table => new
                {
                    TaxConfigurationId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VatRegistrationStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    VatRatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    CorporateTaxRatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    DefaultIsTaxInclusive = table.Column<bool>(type: "bit", nullable: false),
                    DefaultTaxClassification = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    TinNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    EffectiveFrom = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxConfigurations", x => x.TaxConfigurationId);
                });

            migrationBuilder.CreateTable(
                name: "TaxPayments",
                columns: table => new
                {
                    TaxPaymentId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaymentNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ClientReference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    TaxType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    TaxPeriod = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AmountPayable = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AmountPaid = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaymentDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PaymentMethod = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    BirReferenceNumber = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    SupportingDocument = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecordedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RecordedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaxPayments", x => x.TaxPaymentId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaxAdjustments_AdjustmentDate",
                table: "TaxAdjustments",
                column: "AdjustmentDate");

            migrationBuilder.CreateIndex(
                name: "IX_TaxAdjustments_AdjustmentNumber",
                table: "TaxAdjustments",
                column: "AdjustmentNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaxConfigurations_EffectiveFrom",
                table: "TaxConfigurations",
                column: "EffectiveFrom");

            migrationBuilder.CreateIndex(
                name: "IX_TaxPayments_ClientReference",
                table: "TaxPayments",
                column: "ClientReference",
                unique: true,
                filter: "[ClientReference] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TaxPayments_PaymentDate",
                table: "TaxPayments",
                column: "PaymentDate");

            migrationBuilder.CreateIndex(
                name: "IX_TaxPayments_PaymentNumber",
                table: "TaxPayments",
                column: "PaymentNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaxAdjustments");

            migrationBuilder.DropTable(
                name: "TaxConfigurations");

            migrationBuilder.DropTable(
                name: "TaxPayments");

            migrationBuilder.DropColumn(
                name: "IsVatRegistered",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "TinNumber",
                table: "Suppliers");

            migrationBuilder.DropColumn(
                name: "IsTaxInclusive",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "TaxClassification",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "InputVatAmount",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "IsTaxInclusive",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "TaxClassification",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "VatRate",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "InputVatAmount",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "IsTaxInclusive",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "TaxClassification",
                table: "GoodsReceipts");

            migrationBuilder.DropColumn(
                name: "VatRate",
                table: "GoodsReceipts");
        }
    }
}
