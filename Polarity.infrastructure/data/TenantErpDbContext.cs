using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.infrastructure.data
{
    public class TenantErpDbContext : DbContext
    {
        public TenantErpDbContext(
            DbContextOptions<TenantErpDbContext> options)
            : base(options)
        {
        }

        public DbSet<Product> Products => Set<Product>();
        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<Supplier> Suppliers => Set<Supplier>();
        public DbSet<Inventory> Inventories => Set<Inventory>();

        // POS / Sales
        public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
        public DbSet<ProductImage> ProductImages => Set<ProductImage>();
        public DbSet<Sale> Sales => Set<Sale>();
        public DbSet<SaleItem> SaleItems => Set<SaleItem>();
        public DbSet<SaleReturn> SaleReturns => Set<SaleReturn>();
        public DbSet<SaleReturnItem> SaleReturnItems => Set<SaleReturnItem>();

        // Cross-module ledgers & Governance
        public DbSet<StockMovement> StockMovements => Set<StockMovement>();
        public DbSet<ProductCostHistory> ProductCostHistories => Set<ProductCostHistory>();
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
        public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
        public DbSet<ApprovalHistory> ApprovalHistories => Set<ApprovalHistory>();
        public DbSet<FinancialTransaction> FinancialTransactions => Set<FinancialTransaction>();

        // Procurement
        public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
        public DbSet<PurchaseRequestItem> PurchaseRequestItems => Set<PurchaseRequestItem>();
        public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
        public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
        public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
        public DbSet<GoodsReceiptItem> GoodsReceiptItems => Set<GoodsReceiptItem>();

        // Finance & Tax Calculations
        public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
        public DbSet<AccountPayable> AccountsPayable => Set<AccountPayable>();
        public DbSet<AccountReceivable> AccountsReceivable => Set<AccountReceivable>();
        public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();
        public DbSet<TaxConfiguration> TaxConfigurations => Set<TaxConfiguration>();
        public DbSet<TaxAdjustment> TaxAdjustments => Set<TaxAdjustment>();
        public DbSet<TaxPayment> TaxPayments => Set<TaxPayment>();
        public DbSet<BranchExpenseAllocationRule> BranchExpenseAllocationRules => Set<BranchExpenseAllocationRule>();

        // Human Resources
        public DbSet<Department> Departments => Set<Department>();
        public DbSet<Employee> Employees => Set<Employee>();
        public DbSet<EmploymentHistory> EmploymentHistories => Set<EmploymentHistory>();
        public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();

        // Payroll
        public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();
        public DbSet<PayrollRecord> PayrollRecords => Set<PayrollRecord>();
        public DbSet<PayrollContributionConfig> PayrollContributionConfigs => Set<PayrollContributionConfig>();
        public DbSet<EmployeeLoan> EmployeeLoans => Set<EmployeeLoan>();
        public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

        // Operations (Deliveries & Branches)
        public DbSet<DeliveryOrder> DeliveryOrders => Set<DeliveryOrder>();
        public DbSet<Branch> Branches => Set<Branch>();
        public DbSet<BranchInventory> BranchInventories => Set<BranchInventory>();

        // System Configuration & Sequences
        public DbSet<CodeSequence> CodeSequences => Set<CodeSequence>();
        public DbSet<CompensationSetting> CompensationSettings => Set<CompensationSetting>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Product>(entity =>
            {
                entity.HasKey(x => x.ProductId);

                entity.Property(x => x.ProductCode)
                  .HasMaxLength(50)
                  .IsRequired();

                entity.Property(x => x.ProductName)
                  .HasMaxLength(200)
                  .IsRequired();

                entity.Property(x => x.UnitPrice)
                  .HasPrecision(18, 2);

                entity.HasIndex(x => x.ProductCode)
                  .IsUnique();

                entity.Property(x => x.CostPrice).HasPrecision(18, 2);
                entity.Property(x => x.CostingMethod).HasMaxLength(30).HasDefaultValue("WeightedAverage");
                entity.Property(x => x.AverageCost).HasPrecision(18, 4);
                entity.Property(x => x.LastPurchaseCost).HasPrecision(18, 4);
                entity.Property(x => x.Barcode).HasMaxLength(64);
                entity.HasIndex(x => x.Barcode)
                  .IsUnique()
                  .HasFilter("[Barcode] IS NOT NULL");

                entity.HasOne<ProductCategory>()
                  .WithMany()
                  .HasForeignKey(x => x.CategoryId)
                  .OnDelete(DeleteBehavior.SetNull);
            });

            builder.Entity<Inventory>(entity =>
            {
                entity.Property(x => x.QuantityOnHand).HasPrecision(18, 2);
                entity.Property(x => x.ReorderLevel).HasPrecision(18, 2);
                entity.HasIndex(x => x.ProductId).IsUnique();
            });

            builder.Entity<ProductCategory>(entity =>
            {
                entity.HasKey(x => x.CategoryId);
                entity.Property(x => x.CategoryName).HasMaxLength(100).IsRequired();
                entity.Property(x => x.Description).HasMaxLength(500);
                entity.HasIndex(x => x.CategoryName).IsUnique();
            });

            builder.Entity<ProductImage>(entity =>
            {
                entity.HasKey(x => x.ProductId);
                entity.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
                entity.HasOne<Product>()
                  .WithOne()
                  .HasForeignKey<ProductImage>(x => x.ProductId)
                  .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<ProductCostHistory>(entity =>
            {
                entity.HasKey(x => x.ProductCostHistoryId);
                entity.Property(x => x.ProductCode).HasMaxLength(50).IsRequired();
                entity.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
                entity.Property(x => x.SupplierName).HasMaxLength(200).IsRequired();
                entity.Property(x => x.PoNumber).HasMaxLength(40).IsRequired();
                entity.Property(x => x.ReceiptNumber).HasMaxLength(40).IsRequired();
                entity.Property(x => x.ReceivedQuantity).HasPrecision(18, 2);
                entity.Property(x => x.PurchaseUnitCost).HasPrecision(18, 4);
                entity.Property(x => x.AdditionalAcquisitionCost).HasPrecision(18, 4);
                entity.Property(x => x.UnitCostExVat).HasPrecision(18, 4);
                entity.Property(x => x.PreviousAverageCost).HasPrecision(18, 4);
                entity.Property(x => x.NewAverageCost).HasPrecision(18, 4);
                entity.Property(x => x.SellingPrice).HasPrecision(18, 2);
                entity.HasIndex(x => new { x.ProductId, x.RecordedAt });
                entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => x.GoodsReceiptId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<Customer>(entity =>
            {
                entity.HasKey(x => x.CustomerId);
                entity.Property(x => x.CustomerCode).HasMaxLength(40);
                entity.Property(x => x.CustomerName).HasMaxLength(200);
                entity.Property(x => x.CreditLimit).HasPrecision(18, 2);
                entity.Property(x => x.PaymentTermsDays).HasDefaultValue(30);
                entity.Property(x => x.CreditHold).HasDefaultValue(false);
            });

            builder.Entity<Sale>(entity =>
            {
                entity.HasKey(x => x.SaleId);
                entity.Property(x => x.SaleNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.SaleNumber).IsUnique();
                entity.Property(x => x.ClientReference).HasMaxLength(64);
                entity.HasIndex(x => x.ClientReference)
                  .IsUnique()
                  .HasFilter("[ClientReference] IS NOT NULL");
                entity.HasIndex(x => x.SaleDate);
                entity.Property(x => x.CustomerName).HasMaxLength(200);
                entity.Property(x => x.PaymentMethod).HasMaxLength(20).IsRequired();
                entity.Property(x => x.PaymentReference).HasMaxLength(100);
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
                entity.Property(x => x.CashierUserId).HasMaxLength(450);
                entity.Property(x => x.CashierName).HasMaxLength(200);
                entity.Property(x => x.VoidedBy).HasMaxLength(200);
                entity.Property(x => x.VoidReason).HasMaxLength(500);
                entity.Property(x => x.Notes).HasMaxLength(500);

                foreach (var p in new[] { nameof(Sale.Subtotal), nameof(Sale.DiscountAmount),
                    nameof(Sale.TaxAmount), nameof(Sale.Total), nameof(Sale.AmountReceived),
                    nameof(Sale.ChangeAmount), nameof(Sale.RefundedAmount) })
                {
                    entity.Property<decimal>(p).HasPrecision(18, 2);
                }
                entity.Property(x => x.TaxRate).HasPrecision(5, 2);
                entity.Property(x => x.TaxClassification).HasMaxLength(30).HasDefaultValue(TaxClassifications.Vatable);
                entity.Property(x => x.IsTaxInclusive).HasDefaultValue(false);
                entity.HasIndex(x => x.BranchId);

                entity.HasOne<Branch>()
                  .WithMany()
                  .HasForeignKey(x => x.BranchId)
                  .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne<Customer>()
                  .WithMany()
                  .HasForeignKey(x => x.CustomerId)
                  .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(x => x.Items)
                  .WithOne()
                  .HasForeignKey(x => x.SaleId)
                  .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<SaleItem>(entity =>
            {
                entity.HasKey(x => x.SaleItemId);
                entity.Property(x => x.ProductCode).HasMaxLength(50);
                entity.Property(x => x.ProductName).HasMaxLength(200);
                entity.Property(x => x.UnitPrice).HasPrecision(18, 2);
                entity.Property(x => x.UnitCost).HasPrecision(18, 2);
                entity.Property(x => x.Quantity).HasPrecision(18, 2);
                entity.Property(x => x.LineTotal).HasPrecision(18, 2);
                entity.Property(x => x.ReturnedQuantity).HasPrecision(18, 2);
                entity.HasOne<Product>()
                  .WithMany()
                  .HasForeignKey(x => x.ProductId)
                  .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<SaleReturn>(entity =>
            {
                entity.HasKey(x => x.SaleReturnId);
                entity.Property(x => x.ReturnNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.ReturnNumber).IsUnique();
                entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
                entity.Property(x => x.RefundAmount).HasPrecision(18, 2);
                entity.Property(x => x.ProcessedByUserId).HasMaxLength(450);
                entity.Property(x => x.ProcessedBy).HasMaxLength(200);
                entity.HasOne<Sale>()
                  .WithMany()
                  .HasForeignKey(x => x.SaleId)
                  .OnDelete(DeleteBehavior.Restrict);
                entity.HasMany(x => x.Items)
                  .WithOne()
                  .HasForeignKey(x => x.SaleReturnId)
                  .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<SaleReturnItem>(entity =>
            {
                entity.HasKey(x => x.SaleReturnItemId);
                entity.Property(x => x.Quantity).HasPrecision(18, 2);
                entity.Property(x => x.RefundAmount).HasPrecision(18, 2);
                entity.HasOne<SaleItem>()
                  .WithMany()
                  .HasForeignKey(x => x.SaleItemId)
                  .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Product>()
                  .WithMany()
                  .HasForeignKey(x => x.ProductId)
                  .OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<StockMovement>(entity =>
            {
                entity.HasKey(x => x.StockMovementId);
                entity.Property(x => x.MovementType).HasMaxLength(40).IsRequired();
                entity.Property(x => x.Quantity).HasPrecision(18, 2);
                entity.Property(x => x.QuantityAfter).HasPrecision(18, 2);
                entity.Property(x => x.ReferenceType).HasMaxLength(40);
                entity.Property(x => x.ReferenceNumber).HasMaxLength(60);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.Property(x => x.PerformedByUserId).HasMaxLength(450);
                entity.Property(x => x.PerformedBy).HasMaxLength(200);
                entity.Property(x => x.UnitCost).HasPrecision(18, 4);
                entity.Property(x => x.TotalCost).HasPrecision(18, 2);
                entity.Property(x => x.CostAfter).HasPrecision(18, 4);
                entity.HasIndex(x => new { x.ProductId, x.MovementDate });
                entity.HasOne<Product>()
                  .WithMany()
                  .HasForeignKey(x => x.ProductId)
                  .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Branch>()
                  .WithMany()
                  .HasForeignKey(x => x.BranchId)
                  .OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<AuditLog>(entity =>
            {
                entity.HasKey(x => x.AuditLogId);
                entity.Property(x => x.UserId).HasMaxLength(450);
                entity.Property(x => x.UserName).HasMaxLength(200);
                entity.Property(x => x.Action).HasMaxLength(100).IsRequired();
                entity.Property(x => x.Module).HasMaxLength(60).HasDefaultValue("General");
                entity.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
                entity.Property(x => x.EntityId).HasMaxLength(60);
                entity.Property(x => x.TransactionReference).HasMaxLength(80);
                entity.Property(x => x.OldValues).HasMaxLength(2000);
                entity.Property(x => x.NewValues).HasMaxLength(2000);
                entity.Property(x => x.Reason).HasMaxLength(500);
                entity.Property(x => x.Details).HasMaxLength(2000);
                entity.HasIndex(x => x.Timestamp);
                entity.HasIndex(x => new { x.EntityType, x.EntityId });
                entity.HasIndex(x => x.Module);
            });

            builder.Entity<ApprovalRequest>(entity =>
            {
                entity.HasKey(x => x.ApprovalRequestId);
                entity.HasIndex(x => new { x.EntityType, x.EntityId }).IsUnique();
                entity.Property(x => x.Module).HasMaxLength(60).IsRequired();
                entity.Property(x => x.EntityType).HasMaxLength(60).IsRequired();
                entity.Property(x => x.EntityId).HasMaxLength(60).IsRequired();
                entity.Property(x => x.TransactionReference).HasMaxLength(80).IsRequired();
                entity.Property(x => x.Title).HasMaxLength(250).IsRequired();
                entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
                entity.Property(x => x.CurrentResponsibleRole).HasMaxLength(60).IsRequired();
                entity.Property(x => x.CurrentResponsibleUserId).HasMaxLength(450);
                entity.Property(x => x.RequestedByUserId).HasMaxLength(450);
                entity.Property(x => x.RequestedBy).HasMaxLength(200);
                entity.Property(x => x.LastActionByUserId).HasMaxLength(450);
                entity.Property(x => x.LastActionBy).HasMaxLength(200);
                entity.Property(x => x.Remarks).HasMaxLength(600);
                entity.HasMany(x => x.History).WithOne().HasForeignKey(x => x.ApprovalRequestId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
                entity.HasIndex(x => new { x.Status, x.SubmittedAt });
            });

            builder.Entity<ApprovalHistory>(entity =>
            {
                entity.HasKey(x => x.ApprovalHistoryId);
                entity.Property(x => x.Action).HasMaxLength(60).IsRequired();
                entity.Property(x => x.ApproverUserId).HasMaxLength(450);
                entity.Property(x => x.ApproverName).HasMaxLength(200);
                entity.Property(x => x.ApproverRole).HasMaxLength(60);
                entity.Property(x => x.PreviousStatus).HasMaxLength(40);
                entity.Property(x => x.NewStatus).HasMaxLength(40);
                entity.Property(x => x.Remarks).HasMaxLength(600);
                entity.Property(x => x.DurationHours).HasPrecision(10, 2);
                entity.HasIndex(x => x.Timestamp);
            });

            builder.Entity<FinancialTransaction>(entity =>
            {
                entity.HasKey(x => x.FinancialTransactionId);
                entity.Property(x => x.TransactionType).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Category).HasMaxLength(100).IsRequired();
                entity.Property(x => x.Amount).HasPrecision(18, 2);
                entity.Property(x => x.PaymentMethod).HasMaxLength(20);
                entity.Property(x => x.SourceType).HasMaxLength(40).IsRequired();
                entity.Property(x => x.Reference).HasMaxLength(60);
                entity.Property(x => x.Description).HasMaxLength(500);
                entity.Property(x => x.CreatedByUserId).HasMaxLength(450);
                entity.Property(x => x.CreatedBy).HasMaxLength(200);
                entity.HasIndex(x => new { x.SourceType, x.SourceId }).IsUnique();
                entity.HasIndex(x => x.TransactionDate);
                entity.HasIndex(x => x.BranchId);
                entity.HasOne<ExpenseCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<PurchaseRequest>(entity =>
            {
                entity.HasKey(x => x.PurchaseRequestId);
                entity.Property(x => x.RequestNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.RequestNumber).IsUnique();
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
                entity.Property(x => x.RequestedByUserId).HasMaxLength(450);
                entity.Property(x => x.RequestedBy).HasMaxLength(200);
                entity.Property(x => x.ApprovedBy).HasMaxLength(200);
                entity.Property(x => x.RejectedBy).HasMaxLength(200);
                entity.Property(x => x.RejectionReason).HasMaxLength(500);
                entity.Property(x => x.Remarks).HasMaxLength(500);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PurchaseRequestId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.ConvertedPurchaseOrderId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<PurchaseRequestItem>(entity =>
            {
                entity.HasKey(x => x.PurchaseRequestItemId);
                entity.Property(x => x.ProductCode).HasMaxLength(50);
                entity.Property(x => x.ProductName).HasMaxLength(200);
                entity.Property(x => x.Quantity).HasPrecision(18, 2);
                entity.Property(x => x.EstimatedUnitCost).HasPrecision(18, 2);
                entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PurchaseOrder>(entity =>
            {
                entity.HasKey(x => x.PurchaseOrderId);
                entity.Property(x => x.PoNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.PoNumber).IsUnique();
                entity.Property(x => x.SupplierName).HasMaxLength(200);
                entity.Property(x => x.TotalAmount).HasPrecision(18, 2);
                entity.Property(x => x.BaselineTotalAmount).HasPrecision(18, 2);
                entity.Property(x => x.PriceVarianceAmount).HasPrecision(18, 2);
                entity.Property(x => x.DelayDiscountPercent).HasPrecision(5, 2);
                entity.Property(x => x.DelayDiscountAmount).HasPrecision(18, 2);
                entity.Property(x => x.DelayReason).HasMaxLength(300);
                entity.Property(x => x.LinkedDeliveryNumber).HasMaxLength(40);
                entity.Property(x => x.TaxClassification).HasMaxLength(30).HasDefaultValue(TaxClassifications.Vatable);
                entity.Property(x => x.IsTaxInclusive).HasDefaultValue(false);
                entity.HasIndex(x => x.BranchId);
                entity.Property(x => x.VatRate).HasPrecision(5, 2);
                entity.Property(x => x.InputVatAmount).HasPrecision(18, 2);
                entity.Property(x => x.PaymentMethod).HasMaxLength(30).HasDefaultValue(PaymentMethods.Cash).IsRequired();
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
                entity.Property(x => x.CreatedByUserId).HasMaxLength(450);
                entity.Property(x => x.CreatedBy).HasMaxLength(200);
                entity.Property(x => x.ApprovedBy).HasMaxLength(200);
                entity.Property(x => x.RejectionReason).HasMaxLength(500);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
                entity.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<PurchaseRequest>().WithMany().HasForeignKey(x => x.PurchaseRequestId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<DeliveryOrder>().WithMany().HasForeignKey(x => x.LinkedDeliveryOrderId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<PurchaseOrderItem>(entity =>
            {
                entity.HasKey(x => x.PurchaseOrderItemId);
                entity.Property(x => x.ProductCode).HasMaxLength(50);
                entity.Property(x => x.ProductName).HasMaxLength(200);
                entity.Property(x => x.OrderedQuantity).HasPrecision(18, 2);
                entity.Property(x => x.ReceivedQuantity).HasPrecision(18, 2);
                entity.Property(x => x.BaselineUnitCost).HasPrecision(18, 2);
                entity.Property(x => x.UnitCost).HasPrecision(18, 2);
                entity.Property(x => x.AdditionalAcquisitionCost).HasPrecision(18, 2);
                entity.Property(x => x.LineTotal).HasPrecision(18, 2);
                entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<GoodsReceipt>(entity =>
            {
                entity.HasKey(x => x.GoodsReceiptId);
                entity.Property(x => x.ReceiptNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.ReceiptNumber).IsUnique();
                entity.Property(x => x.ClientReference).HasMaxLength(64);
                entity.HasIndex(x => x.ClientReference).IsUnique().HasFilter("[ClientReference] IS NOT NULL");
                entity.Property(x => x.PoNumber).HasMaxLength(40);
                entity.Property(x => x.SupplierName).HasMaxLength(200);
                entity.Property(x => x.TotalCost).HasPrecision(18, 2);
                entity.Property(x => x.IsDelayed).HasDefaultValue(false);
                entity.Property(x => x.DelayDiscountPercent).HasPrecision(5, 2);
                entity.Property(x => x.DelayDiscountAmount).HasPrecision(18, 2);
                entity.Property(x => x.DeliveryNumber).HasMaxLength(40);
                entity.Property(x => x.TaxClassification).HasMaxLength(30).HasDefaultValue(TaxClassifications.Vatable);
                entity.Property(x => x.IsTaxInclusive).HasDefaultValue(false);
                entity.HasIndex(x => x.BranchId);
                entity.Property(x => x.VatRate).HasPrecision(5, 2);
                entity.Property(x => x.InputVatAmount).HasPrecision(18, 2);
                entity.Property(x => x.DeliveryNoteNumber).HasMaxLength(80);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.Property(x => x.ReceivedByUserId).HasMaxLength(450);
                entity.Property(x => x.ReceivedBy).HasMaxLength(200);
                entity.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.GoodsReceiptId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<DeliveryOrder>().WithMany().HasForeignKey(x => x.DeliveryOrderId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<GoodsReceiptItem>(entity =>
            {
                entity.HasKey(x => x.GoodsReceiptItemId);
                entity.Property(x => x.ProductCode).HasMaxLength(50);
                entity.Property(x => x.ProductName).HasMaxLength(200);
                entity.Property(x => x.QuantityReceived).HasPrecision(18, 2);
                entity.Property(x => x.UnitCost).HasPrecision(18, 2);
                entity.Property(x => x.UnitCostExVat).HasPrecision(18, 4);
                entity.Property(x => x.AdditionalAcquisitionCost).HasPrecision(18, 4);
                entity.Property(x => x.PreviousAverageCost).HasPrecision(18, 4);
                entity.Property(x => x.NewAverageCost).HasPrecision(18, 4);
                entity.Property(x => x.LineTotal).HasPrecision(18, 2);
                entity.HasOne<PurchaseOrderItem>().WithMany().HasForeignKey(x => x.PurchaseOrderItemId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<ExpenseCategory>(entity =>
            {
                entity.HasKey(x => x.ExpenseCategoryId);
                entity.Property(x => x.CategoryName).HasMaxLength(100).IsRequired();
                entity.HasIndex(x => x.CategoryName).IsUnique();
                entity.Property(x => x.CategoryType).HasMaxLength(20).HasDefaultValue("Expense");
                entity.Property(x => x.Description).HasMaxLength(400);
            });

            builder.Entity<AccountPayable>(entity =>
            {
                entity.HasKey(x => x.AccountPayableId);
                entity.Property(x => x.ReferenceNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.ReferenceNumber).IsUnique();
                entity.Property(x => x.SupplierName).HasMaxLength(200);
                entity.Property(x => x.PaymentTerms).HasMaxLength(80);
                entity.Property(x => x.TotalAmount).HasPrecision(18, 2);
                entity.Property(x => x.PaidAmount).HasPrecision(18, 2);
                entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasIndex(x => x.BranchId);
                entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => x.GoodsReceiptId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<AccountReceivable>(entity =>
            {
                entity.HasKey(x => x.AccountReceivableId);
                entity.Property(x => x.ReferenceNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.ReferenceNumber).IsUnique();
                entity.Property(x => x.CustomerName).HasMaxLength(200);
                entity.Property(x => x.PaymentTerms).HasMaxLength(80);
                entity.Property(x => x.TotalAmount).HasPrecision(18, 2);
                entity.Property(x => x.PaidAmount).HasPrecision(18, 2);
                entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasIndex(x => x.BranchId);
                entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<PaymentRecord>(entity =>
            {
                entity.HasKey(x => x.PaymentRecordId);
                entity.Property(x => x.PaymentNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.PaymentNumber).IsUnique();
                entity.Property(x => x.ClientReference).HasMaxLength(64);
                entity.HasIndex(x => x.ClientReference).IsUnique().HasFilter("[ClientReference] IS NOT NULL");
                entity.Property(x => x.TargetType).HasMaxLength(10).IsRequired();
                entity.Property(x => x.TargetReference).HasMaxLength(40);
                entity.Property(x => x.Amount).HasPrecision(18, 2);
                entity.Property(x => x.PaymentMethod).HasMaxLength(20);
                entity.Property(x => x.Reference).HasMaxLength(100);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.Property(x => x.RecordedByUserId).HasMaxLength(450);
                entity.Property(x => x.RecordedBy).HasMaxLength(200);
            });

            builder.Entity<Department>(entity =>
            {
                entity.HasKey(x => x.DepartmentId);
                entity.Property(x => x.DepartmentCode).HasMaxLength(30).IsRequired();
                entity.HasIndex(x => x.DepartmentCode).IsUnique();
                entity.Property(x => x.DepartmentName).HasMaxLength(120).IsRequired();
                entity.HasIndex(x => x.DepartmentName).IsUnique();
                entity.Property(x => x.Description).HasMaxLength(400);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<Employee>(entity =>
            {
                entity.HasKey(x => x.EmployeeId);
                entity.Property(x => x.EmployeeCode).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.EmployeeCode).IsUnique();
                entity.Property(x => x.FullName).HasMaxLength(200).IsRequired();
                entity.Property(x => x.ContactNumber).HasMaxLength(50);
                entity.Property(x => x.EmailAddress).HasMaxLength(150);
                entity.Property(x => x.Address).HasMaxLength(400);
                entity.Property(x => x.DepartmentName).HasMaxLength(120);
                entity.Property(x => x.BranchName).HasMaxLength(150);
                entity.Property(x => x.Position).HasMaxLength(120).IsRequired();
                entity.Property(x => x.EmploymentType).HasMaxLength(40).HasDefaultValue("Regular");
                entity.Property(x => x.EmploymentStatus).HasMaxLength(30).IsRequired();
                entity.Property(x => x.RecordedBy).HasMaxLength(200);
                entity.Property(x => x.TerminationReason).HasMaxLength(400);
                entity.Property(x => x.SssNumber).HasMaxLength(40);
                entity.Property(x => x.PhilHealthNumber).HasMaxLength(40);
                entity.Property(x => x.PagIbigNumber).HasMaxLength(40);
                entity.Property(x => x.TinNumber).HasMaxLength(40);
                entity.Property(x => x.BasicSalary).HasPrecision(18, 2);
                entity.Property(x => x.DefaultAllowance).HasPrecision(18, 2);
                entity.Property(x => x.DefaultDeduction).HasPrecision(18, 2);
                entity.HasIndex(x => x.BranchId);
                entity.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.SetNull);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<EmploymentHistory>(entity =>
            {
                entity.HasKey(x => x.EmploymentHistoryId);
                entity.Property(x => x.EventType).HasMaxLength(60).IsRequired();
                entity.Property(x => x.PreviousDepartmentName).HasMaxLength(120);
                entity.Property(x => x.DepartmentName).HasMaxLength(120);
                entity.Property(x => x.PreviousPosition).HasMaxLength(120);
                entity.Property(x => x.Position).HasMaxLength(120);
                entity.Property(x => x.PreviousBranchName).HasMaxLength(150);
                entity.Property(x => x.BranchName).HasMaxLength(150);
                entity.Property(x => x.PreviousBasicSalary).HasPrecision(18, 2);
                entity.Property(x => x.BasicSalary).HasPrecision(18, 2);
                entity.Property(x => x.TerminationReason).HasMaxLength(300);
                entity.Property(x => x.Explanation).HasMaxLength(1000);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.Property(x => x.RecordedBy).HasMaxLength(200);
                entity.Property(x => x.ProcessedBy).HasMaxLength(200);
                entity.Property(x => x.ApprovedBy).HasMaxLength(200);
                entity.Property(x => x.SupportingDocumentName).HasMaxLength(200);
                entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<PayrollPeriod>(entity =>
            {
                entity.HasKey(x => x.PayrollPeriodId);
                entity.Property(x => x.PeriodCode).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.PeriodCode).IsUnique();
                entity.Property(x => x.PayFrequency).HasMaxLength(30).HasDefaultValue("Biweekly");
                entity.Property(x => x.BranchName).HasMaxLength(150);
                entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
                foreach (var p in new[] { nameof(PayrollPeriod.TotalGross), nameof(PayrollPeriod.TotalEmployeeContributions),
                    nameof(PayrollPeriod.TotalEmployerContributions), nameof(PayrollPeriod.TotalWithholdingTax),
                    nameof(PayrollPeriod.TotalLoanDeductions), nameof(PayrollPeriod.TotalNet) })
                {
                    entity.Property<decimal>(p).HasPrecision(18, 2);
                }
                entity.Property(x => x.ComputedByUserId).HasMaxLength(450);
                entity.Property(x => x.ComputedBy).HasMaxLength(200);
                entity.Property(x => x.SubmittedByUserId).HasMaxLength(450);
                entity.Property(x => x.SubmittedBy).HasMaxLength(200);
                entity.Property(x => x.ApprovedByUserId).HasMaxLength(450);
                entity.Property(x => x.ApprovedBy).HasMaxLength(200);
                entity.Property(x => x.ReturnedBy).HasMaxLength(200);
                entity.Property(x => x.ReturnRemarks).HasMaxLength(500);
                entity.Property(x => x.RejectedBy).HasMaxLength(200);
                entity.Property(x => x.RejectionReason).HasMaxLength(500);
                entity.Property(x => x.FinalizedBy).HasMaxLength(200);
                entity.Property(x => x.ReleasedByUserId).HasMaxLength(450);
                entity.Property(x => x.ReleasedBy).HasMaxLength(200);
                entity.Property(x => x.ReleasePaymentMethod).HasMaxLength(40);
                entity.Property(x => x.ReleaseReference).HasMaxLength(100);
                entity.Property(x => x.ReleaseNotes).HasMaxLength(500);
                entity.HasMany(x => x.Records).WithOne().HasForeignKey(x => x.PayrollPeriodId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<PayrollRecord>(entity =>
            {
                entity.HasKey(x => x.PayrollRecordId);
                entity.HasIndex(x => new { x.PayrollPeriodId, x.EmployeeId }).IsUnique();
                entity.Property(x => x.EmployeeCode).HasMaxLength(40);
                entity.Property(x => x.EmployeeName).HasMaxLength(200);
                entity.Property(x => x.DepartmentName).HasMaxLength(120);
                entity.Property(x => x.Position).HasMaxLength(120);
                entity.Property(x => x.Status).HasMaxLength(40).IsRequired();
                entity.Property(x => x.AppliedRatesSummary).HasMaxLength(300);
                foreach (var p in new[] { nameof(PayrollRecord.DaysWorked), nameof(PayrollRecord.OvertimeHours),
                    nameof(PayrollRecord.BasicSalary), nameof(PayrollRecord.Allowances), nameof(PayrollRecord.OvertimePay),
                    nameof(PayrollRecord.SssEmployee), nameof(PayrollRecord.SssEmployer), nameof(PayrollRecord.EcEmployer),
                    nameof(PayrollRecord.PhilHealthEmployee), nameof(PayrollRecord.PhilHealthEmployer),
                    nameof(PayrollRecord.PagIbigEmployee), nameof(PayrollRecord.PagIbigEmployer),
                    nameof(PayrollRecord.WithholdingTax), nameof(PayrollRecord.LoanDeductions), nameof(PayrollRecord.OtherDeductions),
                    nameof(PayrollRecord.TotalEmployeeContributions), nameof(PayrollRecord.TotalEmployerContributions),
                    nameof(PayrollRecord.Deductions), nameof(PayrollRecord.GrossSalary), nameof(PayrollRecord.NetSalary) })
                {
                    entity.Property<decimal>(p).HasPrecision(18, 2);
                }
                entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<PayrollContributionConfig>(entity =>
            {
                entity.HasKey(x => x.PayrollContributionConfigId);
                foreach (var p in new[] { nameof(PayrollContributionConfig.SssEmployeeRatePercent), nameof(PayrollContributionConfig.SssEmployerRatePercent),
                    nameof(PayrollContributionConfig.PhilHealthTotalRatePercent), nameof(PayrollContributionConfig.PagIbigEmployeeRatePercent),
                    nameof(PayrollContributionConfig.PagIbigEmployerRatePercent) })
                {
                    entity.Property<decimal>(p).HasPrecision(5, 2);
                }
                foreach (var p in new[] { nameof(PayrollContributionConfig.SssMinSalaryCredit), nameof(PayrollContributionConfig.SssMaxSalaryCredit),
                    nameof(PayrollContributionConfig.SssEcMonthlyAmount), nameof(PayrollContributionConfig.PhilHealthFloor),
                    nameof(PayrollContributionConfig.PhilHealthCeiling), nameof(PayrollContributionConfig.PagIbigSalaryCap),
                    nameof(PayrollContributionConfig.MonthlyTaxExemptThreshold) })
                {
                    entity.Property<decimal>(p).HasPrecision(18, 2);
                }
                entity.Property(x => x.UpdatedBy).HasMaxLength(200);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasIndex(x => x.EffectiveFrom);
            });

            builder.Entity<EmployeeLoan>(entity =>
            {
                entity.HasKey(x => x.EmployeeLoanId);
                entity.Property(x => x.LoanNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.LoanNumber).IsUnique();
                entity.Property(x => x.EmployeeName).HasMaxLength(200);
                entity.Property(x => x.LoanType).HasMaxLength(50).IsRequired();
                entity.Property(x => x.PrincipalAmount).HasPrecision(18, 2);
                entity.Property(x => x.RemainingBalance).HasPrecision(18, 2);
                entity.Property(x => x.InstallmentAmount).HasPrecision(18, 2);
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<AttendanceRecord>(entity =>
            {
                entity.HasKey(x => x.AttendanceRecordId);
                entity.HasIndex(x => new { x.EmployeeId, x.WorkDate }).IsUnique();
                entity.Property(x => x.EmployeeName).HasMaxLength(200);
                entity.Property(x => x.HoursWorked).HasPrecision(5, 2);
                entity.Property(x => x.OvertimeHours).HasPrecision(5, 2);
                entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Notes).HasMaxLength(300);
                entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<DeliveryOrder>(entity =>
            {
                entity.HasKey(x => x.DeliveryOrderId);
                entity.Property(x => x.DeliveryNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.DeliveryNumber).IsUnique();
                entity.Property(x => x.DeliveryType).HasMaxLength(30).HasDefaultValue(DeliveryTypes.OutboundCustomer);
                entity.Property(x => x.SaleNumber).HasMaxLength(40);
                entity.Property(x => x.PoNumber).HasMaxLength(40);
                entity.Property(x => x.SupplierName).HasMaxLength(200);
                entity.Property(x => x.ExpectedTotalAmount).HasPrecision(18, 2);
                entity.Property(x => x.DelayDiscountPercent).HasPrecision(5, 2);
                entity.Property(x => x.DelayDiscountAmount).HasPrecision(18, 2);
                entity.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
                entity.Property(x => x.ContactNumber).HasMaxLength(50);
                entity.Property(x => x.DeliveryAddress).HasMaxLength(400).IsRequired();
                entity.Property(x => x.OrderDetails).HasMaxLength(1000);
                entity.Property(x => x.AssignedPersonnel).HasMaxLength(150);
                entity.Property(x => x.ReceivedBy).HasMaxLength(200);
                entity.Property(x => x.GoodsReceiptNumber).HasMaxLength(40);
                entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
                entity.Property(x => x.ProofOfDelivery).HasMaxLength(500);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.Property(x => x.TransferProductName).HasMaxLength(200);
                entity.Property(x => x.TransferQuantity).HasPrecision(18, 2);
                entity.HasOne<Sale>().WithMany().HasForeignKey(x => x.SaleId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => x.GoodsReceiptId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.SourceBranchId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.TargetBranchId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<PurchaseRequest>().WithMany().HasForeignKey(x => x.PurchaseRequestId).OnDelete(DeleteBehavior.NoAction);
                entity.HasOne<Product>().WithMany().HasForeignKey(x => x.TransferProductId).OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<Branch>(entity =>
            {
                entity.HasKey(x => x.BranchId);
                entity.Property(x => x.BranchCode).HasMaxLength(30).IsRequired();
                entity.HasIndex(x => x.BranchCode).IsUnique();
                entity.Property(x => x.BranchName).HasMaxLength(150).IsRequired();
                entity.Property(x => x.Address).HasMaxLength(400);
                entity.Property(x => x.ContactNumber).HasMaxLength(50);
                entity.Property(x => x.ManagerName).HasMaxLength(150);
            });

            builder.Entity<BranchInventory>(entity =>
            {
                entity.HasKey(x => x.BranchInventoryId);
                entity.HasIndex(x => new { x.BranchId, x.ProductId }).IsUnique();
                entity.Property(x => x.QuantityOnHand).HasPrecision(18, 2);
                entity.Property(x => x.ReorderLevel).HasPrecision(18, 2);
                entity.Property(x => x.AverageCost).HasPrecision(18, 4);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<BranchExpenseAllocationRule>(entity =>
            {
                entity.HasKey(x => x.BranchExpenseAllocationRuleId);
                entity.HasIndex(x => x.BranchId).IsUnique();
                entity.Property(x => x.BranchName).HasMaxLength(150).IsRequired();
                entity.Property(x => x.AllocationPercent).HasPrecision(5, 2);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<CodeSequence>(entity =>
            {
                entity.HasKey(x => x.SequenceName);
                entity.Property(x => x.SequenceName).HasMaxLength(40).IsRequired();
            });

            builder.Entity<CompensationSetting>(entity =>
            {
                entity.HasKey(x => x.CompensationSettingId);
                entity.Property(x => x.DefaultBasicSalary).HasPrecision(18, 2);
                entity.Property(x => x.DefaultAllowance).HasPrecision(18, 2);
                entity.Property(x => x.DefaultDeduction).HasPrecision(18, 2);
                entity.Property(x => x.CorporateTaxRatePercent).HasPrecision(5, 2);
            });

            builder.Entity<Supplier>(entity =>
            {
                entity.HasKey(x => x.SupplierId);
                entity.Property(x => x.IsVatRegistered).HasDefaultValue(true);
                entity.Property(x => x.TinNumber).HasMaxLength(40);
                entity.Property(x => x.CreditLimit).HasPrecision(18, 2);
                entity.Property(x => x.PaymentTermsDays).HasDefaultValue(30);
                entity.Property(x => x.CreditHold).HasDefaultValue(false);
            });

            builder.Entity<TaxConfiguration>(entity =>
            {
                entity.HasKey(x => x.TaxConfigurationId);
                entity.Property(x => x.VatRegistrationStatus).HasMaxLength(30).IsRequired();
                entity.Property(x => x.VatRatePercent).HasPrecision(5, 2);
                entity.Property(x => x.CorporateTaxRatePercent).HasPrecision(5, 2);
                entity.Property(x => x.DefaultTaxClassification).HasMaxLength(30).IsRequired();
                entity.Property(x => x.TinNumber).HasMaxLength(40);
                entity.Property(x => x.UpdatedBy).HasMaxLength(200);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.HasIndex(x => x.EffectiveFrom);
            });

            builder.Entity<TaxAdjustment>(entity =>
            {
                entity.HasKey(x => x.TaxAdjustmentId);
                entity.Property(x => x.AdjustmentNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.AdjustmentNumber).IsUnique();
                entity.Property(x => x.TaxPeriod).HasMaxLength(40).IsRequired();
                entity.Property(x => x.AdjustmentType).HasMaxLength(80).IsRequired();
                entity.Property(x => x.SignedAmount).HasPrecision(18, 2);
                entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
                entity.Property(x => x.Reference).HasMaxLength(100);
                entity.Property(x => x.RecordedByUserId).HasMaxLength(450);
                entity.Property(x => x.RecordedBy).HasMaxLength(200);
                entity.HasIndex(x => x.AdjustmentDate);
            });

            builder.Entity<TaxPayment>(entity =>
            {
                entity.HasKey(x => x.TaxPaymentId);
                entity.Property(x => x.PaymentNumber).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => x.PaymentNumber).IsUnique();
                entity.Property(x => x.ClientReference).HasMaxLength(64);
                entity.HasIndex(x => x.ClientReference).IsUnique().HasFilter("[ClientReference] IS NOT NULL");
                entity.Property(x => x.TaxType).HasMaxLength(60).IsRequired();
                entity.Property(x => x.TaxPeriod).HasMaxLength(40).IsRequired();
                entity.Property(x => x.AmountPayable).HasPrecision(18, 2);
                entity.Property(x => x.AmountPaid).HasPrecision(18, 2);
                entity.Property(x => x.PaymentMethod).HasMaxLength(30).IsRequired();
                entity.Property(x => x.BirReferenceNumber).HasMaxLength(120);
                entity.Property(x => x.SupportingDocument).HasMaxLength(300);
                entity.Property(x => x.Notes).HasMaxLength(500);
                entity.Property(x => x.RecordedByUserId).HasMaxLength(450);
                entity.Property(x => x.RecordedBy).HasMaxLength(200);
                entity.HasIndex(x => x.PaymentDate);
            });

            builder.Entity<LeaveRequest>(entity =>
            {
                entity.HasKey(x => x.LeaveRequestId);
                entity.Property(x => x.EmployeeCode).HasMaxLength(40);
                entity.Property(x => x.EmployeeName).HasMaxLength(200);
                entity.Property(x => x.DepartmentName).HasMaxLength(120);
                entity.Property(x => x.LeaveType).HasMaxLength(40).IsRequired();
                entity.Property(x => x.DaysCount).HasPrecision(5, 2);
                entity.Property(x => x.Reason).HasMaxLength(500);
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
                entity.Property(x => x.ApprovedBy).HasMaxLength(200);
                entity.Property(x => x.ReviewerRemarks).HasMaxLength(500);
                entity.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.NoAction);
            });
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            EnforceAuditImmutability();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            EnforceAuditImmutability();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void EnforceAuditImmutability()
        {
            bool blockedAudit = ChangeTracker.Entries<AuditLog>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted);
            bool blockedStock = ChangeTracker.Entries<StockMovement>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted);
            bool blockedApprovalHistory = ChangeTracker.Entries<ApprovalHistory>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted);
            bool blockedCostHistory = ChangeTracker.Entries<ProductCostHistory>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted);

            if (blockedAudit || blockedStock || blockedApprovalHistory || blockedCostHistory)
            {
                throw new Polarity.infrastructure.services.BusinessRuleException(
                    "Audit trail, stock movement ledger, cost history, and approval history records are immutable and cannot be modified or deleted.", 403);
            }
        }
    }
}
