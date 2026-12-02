/*
================================================================================
  POLARITY ERP - SSMS TENANT DATA SEEDER (50 TRANSACTIONS PER TENANT)
================================================================================
  HOW TO USE IN SSMS:
  1. Make sure all EF Core tenant migrations have been applied to the tenant DB.
  2. Connect to each tenant database in SSMS (e.g. db80595, db80749, db83310)
     or uncomment the USE statement below for the target tenant database.
  3. Execute this script (F5). It is 100% idempotent: running it again will not
     create duplicate records.

  Tenant Databases (from appsettings.json):
    - Tenant A: db80595
    - Tenant B: db80749
    - Tenant C: db83310
================================================================================
*/

-- USE [db80595]; -- <-- Select or uncomment your target tenant database in SSMS
-- GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRAN;

    DECLARE @Now DATETIME2 = SYSUTCDATETIME();

    ----------------------------------------------------------------------------
    -- 1. PRODUCT CATEGORIES (IT Equipment Trading)
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.ProductCategories WHERE CategoryName = N'Laptops & Workstations')
        INSERT INTO dbo.ProductCategories (CategoryName, Description, IsActive, CreatedAt)
        VALUES
            (N'Laptops & Workstations', N'Business laptops, ultrabooks, and mobile workstations', 1, @Now),
            (N'Desktops & Servers',     N'Tower PCs, mini PCs, and rack servers', 1, @Now),
            (N'Networking & Routers',   N'Managed switches, enterprise routers, and access points', 1, @Now),
            (N'Monitors & Displays',    N'IPS monitors, ultrawide displays, and conference screens', 1, @Now),
            (N'Storage & Memory',       N'NVMe SSDs, enterprise HDDs, and DDR5 RAM modules', 1, @Now),
            (N'Peripherals & UPS',      N'Keyboards, mice, docking stations, and UPS backups', 1, @Now);

    DECLARE @CatLaptop  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Laptops & Workstations');
    DECLARE @CatDesktop INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Desktops & Servers');
    DECLARE @CatNet     INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Networking & Routers');
    DECLARE @CatMon     INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Monitors & Displays');
    DECLARE @CatStor    INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Storage & Memory');
    DECLARE @CatPeriph  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Peripherals & UPS');

    ----------------------------------------------------------------------------
    -- 2. PRODUCTS & INITIAL INVENTORY (12 IT Equipment SKUs)
    ----------------------------------------------------------------------------
    DECLARE @SeedProducts TABLE (
        Code NVARCHAR(50), Name NVARCHAR(200), CatId INT, Barcode NVARCHAR(64),
        Cost DECIMAL(18,2), Price DECIMAL(18,2), Qty DECIMAL(18,2), Reorder DECIMAL(18,2)
    );
    INSERT INTO @SeedProducts VALUES
        (N'IT-LAP-001', N'Lenovo ThinkPad X1 Carbon Gen 12',   @CatLaptop,  N'4801000000011', 68000.00, 84990.00, 35, 5),
        (N'IT-LAP-002', N'Dell Latitude 5450 Core Ultra 7',     @CatLaptop,  N'4801000000028', 48500.00, 61500.00, 40, 8),
        (N'IT-DSK-001', N'HP ProDesk 400 G9 Mini PC',           @CatDesktop, N'4801000000035', 29000.00, 37500.00, 30, 6),
        (N'IT-SRV-001', N'Dell PowerEdge T150 Tower Server',    @CatDesktop, N'4801000000042', 74000.00, 92000.00, 12, 3),
        (N'IT-NET-001', N'Ubiquiti UniFi U6 Pro Access Point',  @CatNet,     N'4801000000059',  7800.00, 10500.00, 55, 10),
        (N'IT-NET-002', N'Cisco Catalyst 1200 24-Port Switch',  @CatNet,     N'4801000000066', 18500.00, 24900.00, 25, 5),
        (N'IT-MON-001', N'Dell UltraSharp 27" 4K USB-C Monitor',@CatMon,     N'4801000000073', 21000.00, 27900.00, 32, 6),
        (N'IT-MON-002', N'LG 24" IPS FHD Office Monitor',       @CatMon,     N'4801000000080',  6200.00,  8490.00, 60, 10),
        (N'IT-STR-001', N'Samsung 990 PRO 1TB NVMe SSD',        @CatStor,    N'4801000000097',  4900.00,  6850.00, 80, 15),
        (N'IT-STR-002', N'Kingston Fury 32GB DDR5-5600 Kit',    @CatStor,    N'4801000000103',  5200.00,  7200.00, 70, 12),
        (N'IT-PER-001', N'Logitech MX Master 3S Wireless Mouse',@CatPeriph,  N'4801000000110',  4100.00,  5790.00, 65, 12),
        (N'IT-PER-002', N'APC Back-UPS 1100VA AVR',             @CatPeriph,  N'4801000000127',  5400.00,  7450.00, 45, 8);

    INSERT INTO dbo.Products (ProductCode, ProductName, UnitPrice, IsActive, CreatedAt, CategoryId, Barcode, CostPrice, HasImage)
    SELECT sp.Code, sp.Name, sp.Price, 1, @Now, sp.CatId, sp.Barcode, sp.Cost, 0
    FROM @SeedProducts sp
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Products p WHERE p.ProductCode = sp.Code);

    INSERT INTO dbo.Inventories (ProductId, QuantityOnHand, ReorderLevel, LastUpdatedAt)
    SELECT p.ProductId, sp.Qty, sp.Reorder, @Now
    FROM @SeedProducts sp
    INNER JOIN dbo.Products p ON p.ProductCode = sp.Code
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Inventories i WHERE i.ProductId = p.ProductId);

    ----------------------------------------------------------------------------
    -- 3. CUSTOMERS & SUPPLIERS
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE CustomerCode = N'CUST-001')
        INSERT INTO dbo.Customers (CustomerCode, CustomerName, ContactNumber, EmailAddress, Address, IsActive, CreatedAt)
        VALUES
            (N'CUST-001', N'Apex Solutions Inc.',       N'0917-555-0101', N'procurement@apex.ph',    N'Makati City, Metro Manila', 1, @Now),
            (N'CUST-002', N'MetroTech BPO Corp.',       N'0917-555-0102', N'it@metrotech.ph',        N'BGC, Taguig City', 1, @Now),
            (N'CUST-003', N'NorthStar Logistics Corp.', N'0918-555-0103', N'ops@northstar.ph',       N'Quezon City', 1, @Now),
            (N'CUST-004', N'Vanguard Retail Group',     N'0919-555-0104', N'systems@vanguard.ph',    N'Ortigas Center, Pasig', 1, @Now),
            (N'CUST-005', N'Pacific Coast University',  N'0920-555-0105', N'purchasing@pcu.edu.ph',  N'Manila', 1, @Now);

    IF NOT EXISTS (SELECT 1 FROM dbo.Suppliers WHERE SupplierCode = N'SUP-001')
        INSERT INTO dbo.Suppliers (SupplierCode, SupplierName, ContactPerson, ContactNumber, EmailAddress, Address, IsActive, CreatedAt)
        VALUES
            (N'SUP-001', N'TechDistro Philippines Inc.', N'Marco Santos',  N'02-8888-1100', N'orders@techdistro.ph', N'Pasig City', 1, @Now),
            (N'SUP-002', N'Pacific Silicon Wholesale',   N'Elena Reyes',   N'02-8888-2200', N'sales@pacificsilicon.ph', N'Mandaluyong City', 1, @Now),
            (N'SUP-003', N'GlobalNet Hardware Corp.',    N'Carlos Lim',    N'02-8888-3300', N'b2b@globalnet.ph', N'Makati City', 1, @Now);

    ----------------------------------------------------------------------------
    -- 4. BRANCHES, DEPARTMENTS, EMPLOYEES & EXPENSE CATEGORIES
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.Branches WHERE BranchCode = N'BR-MAIN')
        INSERT INTO dbo.Branches (BranchCode, BranchName, Address, ContactNumber, IsActive, CreatedAt)
        VALUES
            (N'BR-MAIN', N'Main Branch', N'Makati Avenue, Makati City', N'02-8123-4567', 1, @Now),
            (N'BR-CEBU', N'Cebu IT Hub', N'IT Park, Cebu City', N'032-412-8899', 1, @Now);

    IF NOT EXISTS (SELECT 1 FROM dbo.Departments WHERE DepartmentCode = N'DEPT-SLS')
        INSERT INTO dbo.Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedAt)
        VALUES
            (N'DEPT-SLS', N'Sales & POS',       N'Retail and corporate IT sales', 1, @Now),
            (N'DEPT-OPS', N'Warehouse & Ops',   N'Inventory, procurement, and logistics', 1, @Now),
            (N'DEPT-FIN', N'Finance & Admin',   N'Accounting, payroll, and administration', 1, @Now);

    DECLARE @DeptSls INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-SLS');
    DECLARE @DeptOps INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-OPS');
    DECLARE @DeptFin INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-FIN');

    IF NOT EXISTS (SELECT 1 FROM dbo.Employees WHERE EmployeeCode = N'EMP-001')
        INSERT INTO dbo.Employees (EmployeeCode, FullName, ContactNumber, EmailAddress, Address, DepartmentId, DepartmentName, Position, EmploymentStatus, DateHired, BasicSalary, DefaultAllowance, DefaultDeduction, IsActive, CreatedAt)
        VALUES
            (N'EMP-001', N'John Dela Cruz',  N'0917-100-0001', N'john@polarity.ph',  N'Makati City', @DeptFin, N'Finance & Admin', N'Operations Manager',  N'Active', DATEADD(YEAR, -2, @Now), 45000.00, 5000.00, 2200.00, 1, @Now),
            (N'EMP-002', N'Maria Clara',     N'0917-100-0002', N'maria@polarity.ph', N'Taguig City', @DeptSls, N'Sales & POS',     N'Senior POS Cashier',  N'Active', DATEADD(YEAR, -1, @Now), 24000.00, 2500.00, 1200.00, 1, @Now),
            (N'EMP-003', N'Rafael Mendoza',  N'0917-100-0003', N'rafael@polarity.ph',N'Pasig City',  @DeptOps, N'Warehouse & Ops', N'Logistics Coordinator',N'Active', DATEADD(MONTH, -8, @Now), 26000.00, 3000.00, 1300.00, 1, @Now),
            (N'EMP-004', N'Angela Bautista', N'0917-100-0004', N'angela@polarity.ph',N'Quezon City', @DeptSls, N'Sales & POS',     N'Account Executive',   N'Active', DATEADD(MONTH, -5, @Now), 28000.00, 3500.00, 1400.00, 1, @Now);

    IF NOT EXISTS (SELECT 1 FROM dbo.ExpenseCategories WHERE CategoryName = N'Utilities')
        INSERT INTO dbo.ExpenseCategories (CategoryName, Description, IsActive)
        VALUES
            (N'Utilities', N'Electricity, internet, and water', 1),
            (N'Rent', N'Office and warehouse lease', 1),
            (N'Logistics & Delivery', N'Courier and fleet fuel', 1);

    ----------------------------------------------------------------------------
    -- 5. SEED 50 POS SALES TRANSACTIONS (+ SaleItems, StockMovements, Finance, Audit)
    ----------------------------------------------------------------------------
    DECLARE @ProdList TABLE (Idx INT IDENTITY(1,1), ProductId INT, Code NVARCHAR(50), Name NVARCHAR(200), Cost DECIMAL(18,2), Price DECIMAL(18,2));
    INSERT INTO @ProdList (ProductId, Code, Name, Cost, Price)
    SELECT TOP 12 ProductId, ProductCode, ProductName, CostPrice, UnitPrice
    FROM dbo.Products WHERE IsActive = 1 ORDER BY ProductId;

    DECLARE @CustList TABLE (Idx INT IDENTITY(1,1), CustomerId INT, CustomerName NVARCHAR(200));
    INSERT INTO @CustList (CustomerId, CustomerName)
    SELECT TOP 5 CustomerId, CustomerName FROM dbo.Customers WHERE IsActive = 1 ORDER BY CustomerId;

    DECLARE @ProdCount INT = (SELECT COUNT(*) FROM @ProdList);
    DECLARE @CustCount INT = (SELECT COUNT(*) FROM @CustList);

    DECLARE @i INT = 1;
    WHILE @i <= 50
    BEGIN
        DECLARE @ClientRef NVARCHAR(64) = N'SEED-TX-' + RIGHT('000' + CAST(@i AS NVARCHAR(10)), 3);

        IF NOT EXISTS (SELECT 1 FROM dbo.Sales WHERE ClientReference = @ClientRef)
        BEGIN
            -- Spread transactions across the last 90 days (with several today/this month)
            DECLARE @DaysAgo INT = CASE WHEN @i <= 5 THEN 0 ELSE (@i * 2) % 90 END;
            DECLARE @TxDate DATETIME2 = DATEADD(MINUTE, -(@i * 17), DATEADD(DAY, -@DaysAgo, @Now));

            DECLARE @P1Idx INT = ((@i - 1) % @ProdCount) + 1;
            DECLARE @P2Idx INT = ((@i + 4) % @ProdCount) + 1;

            DECLARE @P1Id INT, @P1Code NVARCHAR(50), @P1Name NVARCHAR(200), @P1Cost DECIMAL(18,2), @P1Price DECIMAL(18,2);
            DECLARE @P2Id INT, @P2Code NVARCHAR(50), @P2Name NVARCHAR(200), @P2Cost DECIMAL(18,2), @P2Price DECIMAL(18,2);

            SELECT @P1Id = ProductId, @P1Code = Code, @P1Name = Name, @P1Cost = Cost, @P1Price = Price FROM @ProdList WHERE Idx = @P1Idx;
            SELECT @P2Id = ProductId, @P2Code = Code, @P2Name = Name, @P2Cost = Cost, @P2Price = Price FROM @ProdList WHERE Idx = @P2Idx;

            DECLARE @Qty1 DECIMAL(18,2) = ((@i % 3) + 1);
            DECLARE @Qty2 DECIMAL(18,2) = CASE WHEN @i % 2 = 0 THEN 1 ELSE 2 END;
            DECLARE @Line1 DECIMAL(18,2) = ROUND(@P1Price * @Qty1, 2);
            DECLARE @Line2 DECIMAL(18,2) = CASE WHEN @P1Id = @P2Id THEN 0 ELSE ROUND(@P2Price * @Qty2, 2) END;

            DECLARE @Subtotal DECIMAL(18,2) = @Line1 + @Line2;
            DECLARE @Discount DECIMAL(18,2) = CASE WHEN @i % 5 = 0 THEN 500.00 ELSE 0.00 END;
            DECLARE @Taxable DECIMAL(18,2) = @Subtotal - @Discount;
            DECLARE @TaxRate DECIMAL(5,2) = 12.00;
            DECLARE @TaxAmt DECIMAL(18,2) = ROUND(@Taxable * 0.12, 2);
            DECLARE @Total DECIMAL(18,2) = @Taxable + @TaxAmt;

            DECLARE @PayMethod NVARCHAR(20) = CASE @i % 3 WHEN 0 THEN N'Card' WHEN 1 THEN N'Cash' ELSE N'E-wallet' END;
            DECLARE @AmtReceived DECIMAL(18,2) = CASE WHEN @PayMethod = N'Cash' THEN CEILING(@Total / 500.0) * 500.0 ELSE @Total END;
            DECLARE @Change DECIMAL(18,2) = @AmtReceived - @Total;

            DECLARE @CustId INT = NULL, @CustName NVARCHAR(200) = NULL;
            IF @i % 4 <> 0 AND @CustCount > 0
            BEGIN
                DECLARE @CIdx INT = ((@i - 1) % @CustCount) + 1;
                SELECT @CustId = CustomerId, @CustName = CustomerName FROM @CustList WHERE Idx = @CIdx;
            END

            DECLARE @Status NVARCHAR(30) = CASE WHEN @i IN (18, 42) THEN N'Voided' ELSE N'Completed' END;
            DECLARE @Cashier NVARCHAR(200) = CASE WHEN @i % 2 = 0 THEN N'Maria Clara' ELSE N'John Dela Cruz' END;
            DECLARE @TmpNum NVARCHAR(40) = N'SEED-TMP-' + CAST(@i AS NVARCHAR(10)) + '-' + LEFT(REPLACE(CAST(NEWID() AS NVARCHAR(36)), '-', ''), 8);

            INSERT INTO dbo.Sales (
                SaleNumber, ClientReference, SaleDate, CustomerId, CustomerName,
                Subtotal, DiscountAmount, TaxRate, TaxAmount, Total,
                PaymentMethod, PaymentReference, AmountReceived, ChangeAmount, RefundedAmount,
                Status, CashierUserId, CashierName, VoidedAt, VoidedBy, VoidReason, Notes
            )
            VALUES (
                @TmpNum, @ClientRef, @TxDate, @CustId, @CustName,
                @Subtotal, @Discount, @TaxRate, @TaxAmt, @Total,
                @PayMethod, CASE WHEN @PayMethod = N'Cash' THEN NULL ELSE N'REF-' + CAST(10000 + @i AS NVARCHAR(10)) END,
                @AmtReceived, @Change, 0.00,
                @Status, N'seed-user', @Cashier,
                CASE WHEN @Status = N'Voided' THEN DATEADD(MINUTE, 10, @TxDate) ELSE NULL END,
                CASE WHEN @Status = N'Voided' THEN N'John Dela Cruz' ELSE NULL END,
                CASE WHEN @Status = N'Voided' THEN N'Customer changed order' ELSE NULL END,
                N'Seeded IT trading transaction #' + CAST(@i AS NVARCHAR(10))
            );

            DECLARE @SaleId INT = SCOPE_IDENTITY();
            DECLARE @SaleNumber NVARCHAR(40) = N'INV-' + CONVERT(NVARCHAR(8), @TxDate, 112) + N'-' + RIGHT(N'000000' + CAST(@SaleId AS NVARCHAR(10)), 6);
            UPDATE dbo.Sales SET SaleNumber = @SaleNumber WHERE SaleId = @SaleId;

            INSERT INTO dbo.SaleItems (SaleId, ProductId, ProductCode, ProductName, UnitPrice, UnitCost, Quantity, LineTotal, ReturnedQuantity)
            VALUES (@SaleId, @P1Id, @P1Code, @P1Name, @P1Price, @P1Cost, @Qty1, @Line1, 0);

            IF @Line2 > 0
                INSERT INTO dbo.SaleItems (SaleId, ProductId, ProductCode, ProductName, UnitPrice, UnitCost, Quantity, LineTotal, ReturnedQuantity)
                VALUES (@SaleId, @P2Id, @P2Code, @P2Name, @P2Price, @P2Cost, @Qty2, @Line2, 0);

            -- Financial Ledger entry (avoid duplicate on SourceType + SourceId)
            IF NOT EXISTS (SELECT 1 FROM dbo.FinancialTransactions WHERE SourceType = N'Sale' AND SourceId = @SaleId)
                INSERT INTO dbo.FinancialTransactions (TransactionDate, TransactionType, Category, Amount, PaymentMethod, SourceType, SourceId, Reference, Description, CreatedByUserId, CreatedBy, CreatedAt)
                VALUES (@TxDate, N'Income', N'Sales', @Total, @PayMethod, N'Sale', @SaleId, @SaleNumber, N'POS sale ' + @SaleNumber, N'seed-user', @Cashier, @TxDate);

            IF @Status = N'Voided' AND NOT EXISTS (SELECT 1 FROM dbo.FinancialTransactions WHERE SourceType = N'SaleVoid' AND SourceId = @SaleId)
                INSERT INTO dbo.FinancialTransactions (TransactionDate, TransactionType, Category, Amount, PaymentMethod, SourceType, SourceId, Reference, Description, CreatedByUserId, CreatedBy, CreatedAt)
                VALUES (DATEADD(MINUTE, 10, @TxDate), N'Income', N'Sales Voids', -@Total, @PayMethod, N'SaleVoid', @SaleId, @SaleNumber, N'Void of ' + @SaleNumber, N'seed-user', N'John Dela Cruz', @TxDate);

            -- Stock Movement log
            DECLARE @AfterQty DECIMAL(18,2) = ISNULL((SELECT TOP 1 QuantityOnHand FROM dbo.Inventories WHERE ProductId = @P1Id), 20);
            INSERT INTO dbo.StockMovements (ProductId, MovementDate, MovementType, Quantity, QuantityAfter, ReferenceType, ReferenceId, ReferenceNumber, Notes, PerformedByUserId, PerformedBy)
            VALUES (@P1Id, @TxDate, N'Sale', -@Qty1, @AfterQty, N'Sale', @SaleId, @SaleNumber, N'Seeded POS sale', N'seed-user', @Cashier);

            IF @i <= 10
                INSERT INTO dbo.AuditLogs ([Timestamp], UserId, UserName, [Action], EntityType, EntityId, Details)
                VALUES (@TxDate, N'seed-user', @Cashier, N'Sale Completed', N'Sale', CAST(@SaleId AS NVARCHAR(20)), @SaleNumber + N' • Total ' + CAST(@Total AS NVARCHAR(30)));
        END

        SET @i += 1;
    END

    ----------------------------------------------------------------------------
    -- 6. SAMPLE PROCUREMENT, DELIVERIES & ACCOUNTS PAYABLE/RECEIVABLE
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.PurchaseOrders WHERE PoNumber = N'PO-SEED-00001')
    BEGIN
        DECLARE @SupId INT = (SELECT TOP 1 SupplierId FROM dbo.Suppliers ORDER BY SupplierId);
        DECLARE @SupName NVARCHAR(200) = (SELECT TOP 1 SupplierName FROM dbo.Suppliers WHERE SupplierId = @SupId);
        DECLARE @ProdA INT = (SELECT TOP 1 ProductId FROM @ProdList WHERE Idx = 1);
        DECLARE @ProdACode NVARCHAR(50) = (SELECT Code FROM @ProdList WHERE Idx = 1);
        DECLARE @ProdAName NVARCHAR(200) = (SELECT Name FROM @ProdList WHERE Idx = 1);
        DECLARE @ProdACost DECIMAL(18,2) = (SELECT Cost FROM @ProdList WHERE Idx = 1);

        INSERT INTO dbo.PurchaseOrders (PoNumber, OrderDate, ExpectedDeliveryDate, SupplierId, SupplierName, TotalAmount, Status, CreatedByUserId, CreatedBy, ApprovedAt, ApprovedBy, Notes)
        VALUES (N'PO-SEED-00001', DATEADD(DAY, -5, @Now), DATEADD(DAY, 3, @Now), @SupId, @SupName, @ProdACost * 10, N'Approved', N'seed-user', N'John Dela Cruz', DATEADD(DAY, -4, @Now), N'John Dela Cruz', N'Restock order');

        DECLARE @PoId INT = SCOPE_IDENTITY();
        INSERT INTO dbo.PurchaseOrderItems (PurchaseOrderId, ProductId, ProductCode, ProductName, OrderedQuantity, ReceivedQuantity, UnitCost, LineTotal)
        VALUES (@PoId, @ProdA, @ProdACode, @ProdAName, 10, 0, @ProdACost, @ProdACost * 10);
    END

    IF NOT EXISTS (SELECT 1 FROM dbo.DeliveryOrders WHERE DeliveryNumber = N'DEL-SEED-00001')
        INSERT INTO dbo.DeliveryOrders (DeliveryNumber, SaleNumber, CustomerName, ContactNumber, DeliveryAddress, OrderDetails, AssignedPersonnel, ScheduledDate, Status, CreatedAt)
        VALUES
            (N'DEL-SEED-00001', N'INV-SEED-01', N'Apex Solutions Inc.',   N'0917-555-0101', N'Makati City, Metro Manila', N'2x Lenovo ThinkPad X1 Carbon', N'Rafael Mendoza', DATEADD(DAY, 1, @Now), N'Pending', @Now),
            (N'DEL-SEED-00002', N'INV-SEED-02', N'MetroTech BPO Corp.',   N'0917-555-0102', N'BGC, Taguig City',          N'5x Dell UltraSharp 27" 4K',    N'Rafael Mendoza', @Now,                   N'In Transit', @Now);

    COMMIT TRAN;
    PRINT N'Successfully seeded Polarity ERP tenant database with 50 transactions!';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRAN;
    THROW;
END CATCH;
GO

