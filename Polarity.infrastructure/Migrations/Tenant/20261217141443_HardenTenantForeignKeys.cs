using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Polarity.infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class HardenTenantForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Inventories_ProductId",
                table: "Inventories");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_BranchId",
                table: "StockMovements",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturnItems_ProductId",
                table: "SaleReturnItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequests_BranchId",
                table: "PurchaseRequests",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequests_ConvertedPurchaseOrderId",
                table: "PurchaseRequests",
                column: "ConvertedPurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_LinkedDeliveryOrderId",
                table: "PurchaseOrders",
                column: "LinkedDeliveryOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_PurchaseRequestId",
                table: "PurchaseOrders",
                column: "PurchaseRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCostHistories_BranchId",
                table: "ProductCostHistories",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCostHistories_GoodsReceiptId",
                table: "ProductCostHistories",
                column: "GoodsReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCostHistories_PurchaseOrderId",
                table: "ProductCostHistories",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCostHistories_SupplierId",
                table: "ProductCostHistories",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollPeriods_BranchId",
                table: "PayrollPeriods",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_BranchId",
                table: "LeaveRequests",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_Inventories_ProductId",
                table: "Inventories",
                column: "ProductId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_DeliveryOrderId",
                table: "GoodsReceipts",
                column: "DeliveryOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_SupplierId",
                table: "GoodsReceipts",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptItems_ProductId",
                table: "GoodsReceiptItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialTransactions_CategoryId",
                table: "FinancialTransactions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_BranchId",
                table: "Departments",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_BranchId",
                table: "DeliveryOrders",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_CustomerId",
                table: "DeliveryOrders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_GoodsReceiptId",
                table: "DeliveryOrders",
                column: "GoodsReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_PurchaseOrderId",
                table: "DeliveryOrders",
                column: "PurchaseOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_PurchaseRequestId",
                table: "DeliveryOrders",
                column: "PurchaseRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_SaleId",
                table: "DeliveryOrders",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_SourceBranchId",
                table: "DeliveryOrders",
                column: "SourceBranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_SupplierId",
                table: "DeliveryOrders",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_TargetBranchId",
                table: "DeliveryOrders",
                column: "TargetBranchId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryOrders_TransferProductId",
                table: "DeliveryOrders",
                column: "TransferProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_BranchId",
                table: "ApprovalRequests",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountsReceivable_CustomerId",
                table: "AccountsReceivable",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountsReceivable_SaleId",
                table: "AccountsReceivable",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountsPayable_GoodsReceiptId",
                table: "AccountsPayable",
                column: "GoodsReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountsPayable_SupplierId",
                table: "AccountsPayable",
                column: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_AccountsPayable_Branches_BranchId",
                table: "AccountsPayable",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_AccountsPayable_GoodsReceipts_GoodsReceiptId",
                table: "AccountsPayable",
                column: "GoodsReceiptId",
                principalTable: "GoodsReceipts",
                principalColumn: "GoodsReceiptId");

            migrationBuilder.AddForeignKey(
                name: "FK_AccountsPayable_Suppliers_SupplierId",
                table: "AccountsPayable",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_AccountsReceivable_Branches_BranchId",
                table: "AccountsReceivable",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_AccountsReceivable_Customers_CustomerId",
                table: "AccountsReceivable",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_AccountsReceivable_Sales_SaleId",
                table: "AccountsReceivable",
                column: "SaleId",
                principalTable: "Sales",
                principalColumn: "SaleId");

            migrationBuilder.AddForeignKey(
                name: "FK_ApprovalRequests_Branches_BranchId",
                table: "ApprovalRequests",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Branches_BranchId",
                table: "DeliveryOrders",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Branches_SourceBranchId",
                table: "DeliveryOrders",
                column: "SourceBranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Branches_TargetBranchId",
                table: "DeliveryOrders",
                column: "TargetBranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Customers_CustomerId",
                table: "DeliveryOrders",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_GoodsReceipts_GoodsReceiptId",
                table: "DeliveryOrders",
                column: "GoodsReceiptId",
                principalTable: "GoodsReceipts",
                principalColumn: "GoodsReceiptId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Products_TransferProductId",
                table: "DeliveryOrders",
                column: "TransferProductId",
                principalTable: "Products",
                principalColumn: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_PurchaseOrders_PurchaseOrderId",
                table: "DeliveryOrders",
                column: "PurchaseOrderId",
                principalTable: "PurchaseOrders",
                principalColumn: "PurchaseOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_PurchaseRequests_PurchaseRequestId",
                table: "DeliveryOrders",
                column: "PurchaseRequestId",
                principalTable: "PurchaseRequests",
                principalColumn: "PurchaseRequestId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Sales_SaleId",
                table: "DeliveryOrders",
                column: "SaleId",
                principalTable: "Sales",
                principalColumn: "SaleId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryOrders_Suppliers_SupplierId",
                table: "DeliveryOrders",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_Departments_Branches_BranchId",
                table: "Departments",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_Branches_BranchId",
                table: "Employees",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialTransactions_Branches_BranchId",
                table: "FinancialTransactions",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialTransactions_ExpenseCategories_CategoryId",
                table: "FinancialTransactions",
                column: "CategoryId",
                principalTable: "ExpenseCategories",
                principalColumn: "ExpenseCategoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceiptItems_Products_ProductId",
                table: "GoodsReceiptItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceipts_Branches_BranchId",
                table: "GoodsReceipts",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceipts_DeliveryOrders_DeliveryOrderId",
                table: "GoodsReceipts",
                column: "DeliveryOrderId",
                principalTable: "DeliveryOrders",
                principalColumn: "DeliveryOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_GoodsReceipts_Suppliers_SupplierId",
                table: "GoodsReceipts",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveRequests_Branches_BranchId",
                table: "LeaveRequests",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_PayrollPeriods_Branches_BranchId",
                table: "PayrollPeriods",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductCostHistories_Branches_BranchId",
                table: "ProductCostHistories",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductCostHistories_GoodsReceipts_GoodsReceiptId",
                table: "ProductCostHistories",
                column: "GoodsReceiptId",
                principalTable: "GoodsReceipts",
                principalColumn: "GoodsReceiptId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductCostHistories_PurchaseOrders_PurchaseOrderId",
                table: "ProductCostHistories",
                column: "PurchaseOrderId",
                principalTable: "PurchaseOrders",
                principalColumn: "PurchaseOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_ProductCostHistories_Suppliers_SupplierId",
                table: "ProductCostHistories",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrders_Branches_BranchId",
                table: "PurchaseOrders",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrders_DeliveryOrders_LinkedDeliveryOrderId",
                table: "PurchaseOrders",
                column: "LinkedDeliveryOrderId",
                principalTable: "DeliveryOrders",
                principalColumn: "DeliveryOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrders_PurchaseRequests_PurchaseRequestId",
                table: "PurchaseOrders",
                column: "PurchaseRequestId",
                principalTable: "PurchaseRequests",
                principalColumn: "PurchaseRequestId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseRequests_Branches_BranchId",
                table: "PurchaseRequests",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseRequests_PurchaseOrders_ConvertedPurchaseOrderId",
                table: "PurchaseRequests",
                column: "ConvertedPurchaseOrderId",
                principalTable: "PurchaseOrders",
                principalColumn: "PurchaseOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_SaleReturnItems_Products_ProductId",
                table: "SaleReturnItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_Sales_Branches_BranchId",
                table: "Sales",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_StockMovements_Branches_BranchId",
                table: "StockMovements",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "BranchId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AccountsPayable_Branches_BranchId",
                table: "AccountsPayable");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountsPayable_GoodsReceipts_GoodsReceiptId",
                table: "AccountsPayable");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountsPayable_Suppliers_SupplierId",
                table: "AccountsPayable");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountsReceivable_Branches_BranchId",
                table: "AccountsReceivable");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountsReceivable_Customers_CustomerId",
                table: "AccountsReceivable");

            migrationBuilder.DropForeignKey(
                name: "FK_AccountsReceivable_Sales_SaleId",
                table: "AccountsReceivable");

            migrationBuilder.DropForeignKey(
                name: "FK_ApprovalRequests_Branches_BranchId",
                table: "ApprovalRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Branches_BranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Branches_SourceBranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Branches_TargetBranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Customers_CustomerId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_GoodsReceipts_GoodsReceiptId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Products_TransferProductId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_PurchaseOrders_PurchaseOrderId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_PurchaseRequests_PurchaseRequestId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Sales_SaleId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryOrders_Suppliers_SupplierId",
                table: "DeliveryOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_Departments_Branches_BranchId",
                table: "Departments");

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_Branches_BranchId",
                table: "Employees");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialTransactions_Branches_BranchId",
                table: "FinancialTransactions");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialTransactions_ExpenseCategories_CategoryId",
                table: "FinancialTransactions");

            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceiptItems_Products_ProductId",
                table: "GoodsReceiptItems");

            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceipts_Branches_BranchId",
                table: "GoodsReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceipts_DeliveryOrders_DeliveryOrderId",
                table: "GoodsReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_GoodsReceipts_Suppliers_SupplierId",
                table: "GoodsReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_LeaveRequests_Branches_BranchId",
                table: "LeaveRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_PayrollPeriods_Branches_BranchId",
                table: "PayrollPeriods");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductCostHistories_Branches_BranchId",
                table: "ProductCostHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductCostHistories_GoodsReceipts_GoodsReceiptId",
                table: "ProductCostHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductCostHistories_PurchaseOrders_PurchaseOrderId",
                table: "ProductCostHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductCostHistories_Suppliers_SupplierId",
                table: "ProductCostHistories");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrders_Branches_BranchId",
                table: "PurchaseOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrders_DeliveryOrders_LinkedDeliveryOrderId",
                table: "PurchaseOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrders_PurchaseRequests_PurchaseRequestId",
                table: "PurchaseOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseRequests_Branches_BranchId",
                table: "PurchaseRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseRequests_PurchaseOrders_ConvertedPurchaseOrderId",
                table: "PurchaseRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleReturnItems_Products_ProductId",
                table: "SaleReturnItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Sales_Branches_BranchId",
                table: "Sales");

            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_Branches_BranchId",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_BranchId",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_SaleReturnItems_ProductId",
                table: "SaleReturnItems");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseRequests_BranchId",
                table: "PurchaseRequests");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseRequests_ConvertedPurchaseOrderId",
                table: "PurchaseRequests");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_LinkedDeliveryOrderId",
                table: "PurchaseOrders");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_PurchaseRequestId",
                table: "PurchaseOrders");

            migrationBuilder.DropIndex(
                name: "IX_ProductCostHistories_BranchId",
                table: "ProductCostHistories");

            migrationBuilder.DropIndex(
                name: "IX_ProductCostHistories_GoodsReceiptId",
                table: "ProductCostHistories");

            migrationBuilder.DropIndex(
                name: "IX_ProductCostHistories_PurchaseOrderId",
                table: "ProductCostHistories");

            migrationBuilder.DropIndex(
                name: "IX_ProductCostHistories_SupplierId",
                table: "ProductCostHistories");

            migrationBuilder.DropIndex(
                name: "IX_PayrollPeriods_BranchId",
                table: "PayrollPeriods");

            migrationBuilder.DropIndex(
                name: "IX_LeaveRequests_BranchId",
                table: "LeaveRequests");

            migrationBuilder.DropIndex(
                name: "IX_Inventories_ProductId",
                table: "Inventories");

            migrationBuilder.DropIndex(
                name: "IX_GoodsReceipts_DeliveryOrderId",
                table: "GoodsReceipts");

            migrationBuilder.DropIndex(
                name: "IX_GoodsReceipts_SupplierId",
                table: "GoodsReceipts");

            migrationBuilder.DropIndex(
                name: "IX_GoodsReceiptItems_ProductId",
                table: "GoodsReceiptItems");

            migrationBuilder.DropIndex(
                name: "IX_FinancialTransactions_CategoryId",
                table: "FinancialTransactions");

            migrationBuilder.DropIndex(
                name: "IX_Departments_BranchId",
                table: "Departments");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_BranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_CustomerId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_GoodsReceiptId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_PurchaseOrderId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_PurchaseRequestId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_SaleId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_SourceBranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_SupplierId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_TargetBranchId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryOrders_TransferProductId",
                table: "DeliveryOrders");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalRequests_BranchId",
                table: "ApprovalRequests");

            migrationBuilder.DropIndex(
                name: "IX_AccountsReceivable_CustomerId",
                table: "AccountsReceivable");

            migrationBuilder.DropIndex(
                name: "IX_AccountsReceivable_SaleId",
                table: "AccountsReceivable");

            migrationBuilder.DropIndex(
                name: "IX_AccountsPayable_GoodsReceiptId",
                table: "AccountsPayable");

            migrationBuilder.DropIndex(
                name: "IX_AccountsPayable_SupplierId",
                table: "AccountsPayable");

            migrationBuilder.CreateIndex(
                name: "IX_Inventories_ProductId",
                table: "Inventories",
                column: "ProductId");
        }
    }
}
