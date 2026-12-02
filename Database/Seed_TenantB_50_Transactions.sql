/*
================================================================================
  POLARITY ERP - TENANT B (SMALL ENTERPRISE) DATA SEEDER (55 TRANSACTIONS)
================================================================================
  Target Database: db80749 (Tenant B)
  HOW TO USE IN SSMS:
  1. Ensure Tenant B database migrations have been applied (start Polarity.api
     once with AutoMigrate=true, or run dotnet ef database update).
  2. Open this script in SSMS, ensure [db80749] is selected, and press F5.
  3. 100% idempotent: running again will not create duplicate records.
================================================================================
*/

USE [db80749];
GO

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRAN;

    DECLARE @Now DATETIME2 = SYSUTCDATETIME();

    ----------------------------------------------------------------------------
    -- 0. CONFIGURABLE COMPENSATION & TAX DEFAULTS
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.CompensationSettings)
        INSERT INTO dbo.CompensationSettings (DefaultBasicSalary, DefaultAllowance, DefaultDeduction, CorporateTaxRatePercent, UpdatedAt)
        VALUES (25000.00, 2500.00, 1200.00, 20.00, @Now);

    ----------------------------------------------------------------------------
    -- 1. PRODUCT CATEGORIES (Distinct Tenant B Small Enterprise Catalog)
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.ProductCategories WHERE CategoryName = N'Enterprise Servers & Rack')
        INSERT INTO dbo.ProductCategories (CategoryName, Description, IsActive, CreatedAt)
        VALUES
            (N'Enterprise Servers & Rack',  N'Rackmount servers, NAS appliances, and server rails', 1, @Now),
            (N'Firewalls & Security',       N'Next-gen hardware firewalls and VPN gateways', 1, @Now),
            (N'Workstation Laptops',        N'Engineering and executive mobile workstations', 1, @Now),
            (N'CAD & Creative Displays',    N'Color-calibrated 4K/5K monitors and ultrawide panels', 1, @Now),
            (N'Fiber & Structured Cabling', N'SFP+ transceivers, Cat6A spools, and patch panels', 1, @Now),
            (N'Power & Cooling',            N'Online double-conversion UPS and rack PDUs', 1, @Now);

    DECLARE @CatSrv  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Enterprise Servers & Rack');
    DECLARE @CatFw   INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Firewalls & Security');
    DECLARE @CatLap  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Workstation Laptops');
    DECLARE @CatMon  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'CAD & Creative Displays');
    DECLARE @CatCab  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Fiber & Structured Cabling');
    DECLARE @CatPwr  INT = (SELECT TOP 1 CategoryId FROM dbo.ProductCategories WHERE CategoryName = N'Power & Cooling');

    ----------------------------------------------------------------------------
    -- 2. PRODUCTS & INVENTORY (PRD-0001 .. PRD-0012)
    ----------------------------------------------------------------------------
    DECLARE @SeedProducts TABLE (
        Code NVARCHAR(50), Name NVARCHAR(200), CatId INT, Barcode NVARCHAR(64),
        Cost DECIMAL(18,2), Price DECIMAL(18,2), Qty DECIMAL(18,2), Reorder DECIMAL(18,2)
    );
    INSERT INTO @SeedProducts VALUES
        (N'PRD-0001', N'Synology RackStation RS1221+ 8-Bay NAS',   @CatSrv, N'4802000000010',  64000.00,  79500.00, 18, 4),
        (N'PRD-0002', N'HPE ProLiant DL360 Gen11 1U Server',       @CatSrv, N'4802000000027', 128000.00, 159000.00,  8, 2),
        (N'PRD-0003', N'Fortinet FortiGate 60F Security Appliance',@CatFw,  N'4802000000034',  31000.00,  41500.00, 22, 5),
        (N'PRD-0004', N'MikroTik CCR2004-16G-2S+ Cloud Router',    @CatFw,  N'4802000000041',  21500.00,  28900.00, 26, 5),
        (N'PRD-0005', N'Apple MacBook Pro 16" M3 Pro 36GB',        @CatLap, N'4802000000058', 122000.00, 148000.00, 14, 3),
        (N'PRD-0006', N'ASUS ProArt StudioBook 16 OLED',           @CatLap, N'4802000000065',  84000.00, 105000.00, 16, 4),
        (N'PRD-0007', N'ASUS ProArt PA279CRV 27" 4K HDR Monitor',  @CatMon, N'4802000000072',  24500.00,  32500.00, 28, 6),
        (N'PRD-0008', N'Samsung ViewFinity S8 32" 4K UHD',         @CatMon, N'4802000000089',  19800.00,  26400.00, 30, 6),
        (N'PRD-0009', N'Ubiquiti 10G SFP+ Fiber Module (2-Pack)',  @CatCab, N'4802000000096',   3200.00,   4650.00, 90, 15),
        (N'PRD-0010', N'Panduit Cat6A Shielded 305m Cable Box',    @CatCab, N'4802000000102',   9400.00,  12800.00, 40, 8),
        (N'PRD-0011', N'APC Smart-UPS 2200VA LCD Rackmount',       @CatPwr, N'4802000000119',  38000.00,  49500.00, 15, 4),
        (N'PRD-0012', N'CyberPower 12-Outlet Metered Rack PDU',    @CatPwr, N'4802000000126',   7500.00,  10900.00, 35, 8);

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
    -- 3. CUSTOMERS (CUS-0001 .. CUS-0006) & SUPPLIERS (SUP-0001 .. SUP-0004)
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.Customers WHERE CustomerCode = N'CUS-0001')
        INSERT INTO dbo.Customers (CustomerCode, CustomerName, ContactNumber, EmailAddress, Address, IsActive, CreatedAt)
        VALUES
            (N'CUS-0001', N'Cebu Cloudworks Ltd.',        N'0917-801-1001', N'infra@cebucloudworks.ph', N'IT Park, Cebu City', 1, @Now),
            (N'CUS-0002', N'Visayas FinTech Holdings',    N'0917-801-1002', N'it@visayasfintech.ph',    N'Cebu Business Park', 1, @Now),
            (N'CUS-0003', N'Mactan Aviation Systems',     N'0918-801-1003', N'ops@mactanaviation.ph',   N'Lapu-Lapu City, Cebu', 1, @Now),
            (N'CUS-0004', N'Harborfront Engineering',     N'0919-801-1004', N'cad@harborfront.ph',      N'Mandaue City, Cebu', 1, @Now),
            (N'CUS-0005', N'Silverline Creative Studio',  N'0920-801-1005', N'studio@silverline.ph',    N'BGC, Taguig City', 1, @Now),
            (N'CUS-0006', N'Southern MedTech Labs',       N'0921-801-1006', N'systems@southernmed.ph',  N'Davao City', 1, @Now);

    IF NOT EXISTS (SELECT 1 FROM dbo.Suppliers WHERE SupplierCode = N'SUP-0001')
        INSERT INTO dbo.Suppliers (SupplierCode, SupplierName, ContactPerson, ContactNumber, EmailAddress, Address, IsActive, CreatedAt)
        VALUES
            (N'SUP-0001', N'EastAsia Enterprise Distro',  N'Kenji Tan',     N'02-8555-4100', N'orders@eastasiadistro.ph', N'Pasig City', 1, @Now),
            (N'SUP-0002', N'Cebu Fiber & Power Supply',   N'Lorna Go',      N'032-411-5200', N'b2b@cebufiber.ph',         N'Mandaue City', 1, @Now),
            (N'SUP-0003', N'Apex ProGear Wholesale',      N'Victor Chua',   N'02-8555-6300', N'sales@apexprogear.ph',     N'San Juan City', 1, @Now),
            (N'SUP-0004', N'NetGuard Security Partners',  N'Diana Ong',     N'02-8555-7400', N'partners@netguard.ph',     N'Makati City', 1, @Now);

    ----------------------------------------------------------------------------
    -- 4. DEPARTMENTS & EMPLOYEES (EMP-0001 .. EMP-0006)
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.Departments WHERE DepartmentCode = N'DEPT-EXEC')
        INSERT INTO dbo.Departments (DepartmentCode, DepartmentName, Description, IsActive, CreatedAt)
        VALUES
            (N'DEPT-EXEC', N'Executive & Admin',       N'Company leadership and administration', 1, @Now),
            (N'DEPT-SLS',  N'Sales',                   N'Enterprise and B2B account sales', 1, @Now),
            (N'DEPT-PROC', N'Procurement & Inventory', N'Supply chain, purchasing, and stockroom', 1, @Now),
            (N'DEPT-FIN',  N'Finance',                 N'Accounting, tax, and payroll', 1, @Now),
            (N'DEPT-TECH', N'Technical Operations',    N'Pre-sales engineering and delivery', 1, @Now);

    DECLARE @DExec INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-EXEC');
    DECLARE @DSls  INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-SLS');
    DECLARE @DProc INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-PROC');
    DECLARE @DFin  INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-FIN');
    DECLARE @DTech INT = (SELECT TOP 1 DepartmentId FROM dbo.Departments WHERE DepartmentCode = N'DEPT-TECH');

    IF NOT EXISTS (SELECT 1 FROM dbo.Employees WHERE EmployeeCode = N'EMP-0001')
        INSERT INTO dbo.Employees (EmployeeCode, FullName, ContactNumber, EmailAddress, Address, DepartmentId, DepartmentName, Position, EmploymentStatus, DateHired, BasicSalary, DefaultAllowance, DefaultDeduction, IsActive, CreatedAt)
        VALUES
            (N'EMP-0001', N'Bianca Soriano',    N'0917-200-0001', N'bianca@tenantb.ph',    N'Cebu City',    @DExec, N'Executive & Admin',       N'Administrator – Executive & Admin', N'Active', DATEADD(YEAR, -2, @Now), 55000.00, 6000.00, 2800.00, 1, @Now),
            (N'EMP-0002', N'Gabriel Villanueva',N'0917-200-0002', N'gabriel@tenantb.ph',   N'Mandaue City', @DFin,  N'Finance',                 N'Manager – Finance',                 N'Active', DATEADD(YEAR, -1, @Now), 42000.00, 4500.00, 2100.00, 1, @Now),
            (N'EMP-0003', N'Camille Mercado',   N'0917-200-0003', N'camille@tenantb.ph',   N'Cebu City',    @DProc, N'Procurement & Inventory', N'Manager – Procurement & Inventory', N'Active', DATEADD(MONTH,-10,@Now), 38000.00, 3500.00, 1800.00, 1, @Now),
            (N'EMP-0004', N'Paolo Navarro',     N'0917-200-0004', N'paolo@tenantb.ph',     N'Lapu-Lapu',    @DSls,  N'Sales',                   N'Staff – Sales',                     N'Active', DATEADD(MONTH,-7, @Now), 26000.00, 2500.00, 1200.00, 1, @Now),
            (N'EMP-0005', N'Tessa Evangelista', N'0917-200-0005', N'tessa@tenantb.ph',     N'Cebu City',    @DSls,  N'Sales',                   N'Staff – Sales',                     N'Active', DATEADD(MONTH,-4, @Now), 25000.00, 2500.00, 1200.00, 1, @Now),
            (N'EMP-0006', N'Miguel Pangilinan', N'0917-200-0006', N'miguel@tenantb.ph',    N'Talisay City', @DTech, N'Technical Operations',    N'Staff – Technical Operations',      N'Active', DATEADD(MONTH,-3, @Now), 28000.00, 3000.00, 1300.00, 1, @Now);

    ----------------------------------------------------------------------------
    -- 5. SYNC CODE SEQUENCES SO NEW UI RECORDS CONTINUE SEQUENTIALLY
    ----------------------------------------------------------------------------
    MERGE dbo.CodeSequences AS tgt
    USING (VALUES
        (N'Product',  12),
        (N'Customer',  6),
        (N'Supplier',  4),
        (N'Employee',  6)
    ) AS src (SequenceName, LastValue)
    ON tgt.SequenceName = src.SequenceName
    WHEN MATCHED AND tgt.LastValue < src.LastValue THEN UPDATE SET LastValue = src.LastValue
    WHEN NOT MATCHED THEN INSERT (SequenceName, LastValue) VALUES (src.SequenceName, src.LastValue);

    ----------------------------------------------------------------------------
    -- 6. SEED 55 DISTINCT SALES TRANSACTIONS (+ SaleItems, Stock, Finance, Audit)
    ----------------------------------------------------------------------------
    DECLARE @ProdList TABLE (Idx INT IDENTITY(1,1), ProductId INT, Code NVARCHAR(50), Name NVARCHAR(200), Cost DECIMAL(18,2), Price DECIMAL(18,2));
    INSERT INTO @ProdList (ProductId, Code, Name, Cost, Price)
    SELECT TOP 12 ProductId, ProductCode, ProductName, CostPrice, UnitPrice
    FROM dbo.Products WHERE IsActive = 1 ORDER BY ProductId;

    DECLARE @CustList TABLE (Idx INT IDENTITY(1,1), CustomerId INT, CustomerName NVARCHAR(200));
    INSERT INTO @CustList (CustomerId, CustomerName)
    SELECT TOP 6 CustomerId, CustomerName FROM dbo.Customers WHERE IsActive = 1 ORDER BY CustomerId;

    DECLARE @ProdCount INT = (SELECT COUNT(*) FROM @ProdList);
    DECLARE @CustCount INT = (SELECT COUNT(*) FROM @CustList);

    DECLARE @i INT = 1;
    WHILE @i <= 55
    BEGIN
        DECLARE @ClientRef NVARCHAR(64) = N'SEEDB-TX-' + RIGHT('000' + CAST(@i AS NVARCHAR(10)), 3);

        IF NOT EXISTS (SELECT 1 FROM dbo.Sales WHERE ClientReference = @ClientRef)
        BEGIN
            -- Spread across last 105 days with 7 transactions today
            DECLARE @DaysAgo INT = CASE WHEN @i <= 7 THEN 0 ELSE ((@i * 3) % 105) + 1 END;
            DECLARE @TxDate DATETIME2 = DATEADD(MINUTE, -(@i * 19), DATEADD(DAY, -@DaysAgo, @Now));

            DECLARE @P1Idx INT = ((@i * 2 - 1) % @ProdCount) + 1;
            DECLARE @P2Idx INT = ((@i * 2 + 5) % @ProdCount) + 1;

            DECLARE @P1Id INT, @P1Code NVARCHAR(50), @P1Name NVARCHAR(200), @P1Cost DECIMAL(18,2), @P1Price DECIMAL(18,2);
            DECLARE @P2Id INT, @P2Code NVARCHAR(50), @P2Name NVARCHAR(200), @P2Cost DECIMAL(18,2), @P2Price DECIMAL(18,2);

            SELECT @P1Id = ProductId, @P1Code = Code, @P1Name = Name, @P1Cost = Cost, @P1Price = Price FROM @ProdList WHERE Idx = @P1Idx;
            SELECT @P2Id = ProductId, @P2Code = Code, @P2Name = Name, @P2Cost = Cost, @P2Price = Price FROM @ProdList WHERE Idx = @P2Idx;

            DECLARE @Qty1 DECIMAL(18,2) = ((@i % 2) + 1);
            DECLARE @Qty2 DECIMAL(18,2) = CASE WHEN @i % 3 = 0 THEN 2 ELSE 1 END;
            DECLARE @Line1 DECIMAL(18,2) = ROUND(@P1Price * @Qty1, 2);
            DECLARE @Line2 DECIMAL(18,2) = CASE WHEN @P1Id = @P2Id THEN 0 ELSE ROUND(@P2Price * @Qty2, 2) END;

            DECLARE @Subtotal DECIMAL(18,2) = @Line1 + @Line2;
            DECLARE @Discount DECIMAL(18,2) = CASE WHEN @i % 4 = 0 THEN 1000.00 ELSE 0.00 END;
            DECLARE @Taxable DECIMAL(18,2) = @Subtotal - @Discount;
            DECLARE @TaxRate DECIMAL(5,2) = 12.00;
            DECLARE @TaxAmt DECIMAL(18,2) = ROUND(@Taxable * 0.12, 2);
            DECLARE @Total DECIMAL(18,2) = @Taxable + @TaxAmt;

            DECLARE @PayMethod NVARCHAR(20) = CASE @i % 3 WHEN 0 THEN N'E-wallet' WHEN 1 THEN N'Card' ELSE N'Cash' END;
            DECLARE @AmtReceived DECIMAL(18,2) = CASE WHEN @PayMethod = N'Cash' THEN CEILING(@Total / 1000.0) * 1000.0 ELSE @Total END;
            DECLARE @Change DECIMAL(18,2) = @AmtReceived - @Total;

            DECLARE @CustId INT = NULL, @CustName NVARCHAR(200) = NULL;
            IF @i % 5 <> 0 AND @CustCount > 0
            BEGIN
                DECLARE @CIdx INT = ((@i - 1) % @CustCount) + 1;
                SELECT @CustId = CustomerId, @CustName = CustomerName FROM @CustList WHERE Idx = @CIdx;
            END

            DECLARE @Status NVARCHAR(30) = CASE WHEN @i IN (14, 39) THEN N'Voided' ELSE N'Completed' END;
            DECLARE @Cashier NVARCHAR(200) = CASE WHEN @i % 2 = 0 THEN N'Paolo Navarro' ELSE N'Tessa Evangelista' END;
            DECLARE @TmpNum NVARCHAR(40) = N'SEEDB-TMP-' + CAST(@i AS NVARCHAR(10)) + '-' + LEFT(REPLACE(CAST(NEWID() AS NVARCHAR(36)), '-', ''), 8);

            INSERT INTO dbo.Sales (
                SaleNumber, ClientReference, SaleDate, CustomerId, CustomerName,
                Subtotal, DiscountAmount, TaxRate, TaxAmount, Total,
                PaymentMethod, PaymentReference, AmountReceived, ChangeAmount, RefundedAmount,
                Status, CashierUserId, CashierName, VoidedAt, VoidedBy, VoidReason, Notes
            )
            VALUES (
                @TmpNum, @ClientRef, @TxDate, @CustId, @CustName,
                @Subtotal, @Discount, @TaxRate, @TaxAmt, @Total,
                @PayMethod, CASE WHEN @PayMethod = N'Cash' THEN NULL ELSE N'TB-REF-' + CAST(20000 + @i AS NVARCHAR(10)) END,
                @AmtReceived, @Change, 0.00,
                @Status, N'seedb-user', @Cashier,
                CASE WHEN @Status = N'Voided' THEN DATEADD(MINUTE, 12, @TxDate) ELSE NULL END,
                CASE WHEN @Status = N'Voided' THEN N'Bianca Soriano' ELSE NULL END,
                CASE WHEN @Status = N'Voided' THEN N'Order revised by client' ELSE NULL END,
                N'Tenant B enterprise transaction #' + CAST(@i AS NVARCHAR(10))
            );

            DECLARE @SaleId INT = SCOPE_IDENTITY();
            DECLARE @SaleNumber NVARCHAR(40) = N'INV-' + CONVERT(NVARCHAR(8), @TxDate, 112) + N'-' + RIGHT(N'000000' + CAST(@SaleId AS NVARCHAR(10)), 6);
            UPDATE dbo.Sales SET SaleNumber = @SaleNumber WHERE SaleId = @SaleId;

            INSERT INTO dbo.SaleItems (SaleId, ProductId, ProductCode, ProductName, UnitPrice, UnitCost, Quantity, LineTotal, ReturnedQuantity)
            VALUES (@SaleId, @P1Id, @P1Code, @P1Name, @P1Price, @P1Cost, @Qty1, @Line1, 0);

            IF @Line2 > 0
                INSERT INTO dbo.SaleItems (SaleId, ProductId, ProductCode, ProductName, UnitPrice, UnitCost, Quantity, LineTotal, ReturnedQuantity)
                VALUES (@SaleId, @P2Id, @P2Code, @P2Name, @P2Price, @P2Cost, @Qty2, @Line2, 0);

            IF NOT EXISTS (SELECT 1 FROM dbo.FinancialTransactions WHERE SourceType = N'Sale' AND SourceId = @SaleId)
                INSERT INTO dbo.FinancialTransactions (TransactionDate, TransactionType, Category, Amount, PaymentMethod, SourceType, SourceId, Reference, Description, CreatedByUserId, CreatedBy, CreatedAt)
                VALUES (@TxDate, N'Income', N'Sales', @Total, @PayMethod, N'Sale', @SaleId, @SaleNumber, N'POS sale ' + @SaleNumber, N'seedb-user', @Cashier, @TxDate);

            IF @Status = N'Voided' AND NOT EXISTS (SELECT 1 FROM dbo.FinancialTransactions WHERE SourceType = N'SaleVoid' AND SourceId = @SaleId)
                INSERT INTO dbo.FinancialTransactions (TransactionDate, TransactionType, Category, Amount, PaymentMethod, SourceType, SourceId, Reference, Description, CreatedByUserId, CreatedBy, CreatedAt)
                VALUES (DATEADD(MINUTE, 12, @TxDate), N'Income', N'Sales Voids', -@Total, @PayMethod, N'SaleVoid', @SaleId, @SaleNumber, N'Void of ' + @SaleNumber, N'seedb-user', N'Bianca Soriano', @TxDate);

            DECLARE @AfterQty DECIMAL(18,2) = ISNULL((SELECT TOP 1 QuantityOnHand FROM dbo.Inventories WHERE ProductId = @P1Id), 10);
            INSERT INTO dbo.StockMovements (ProductId, MovementDate, MovementType, Quantity, QuantityAfter, ReferenceType, ReferenceId, ReferenceNumber, Notes, PerformedByUserId, PerformedBy)
            VALUES (@P1Id, @TxDate, N'Sale', -@Qty1, @AfterQty, N'Sale', @SaleId, @SaleNumber, N'Tenant B POS sale', N'seedb-user', @Cashier);

            IF @i <= 10
                INSERT INTO dbo.AuditLogs ([Timestamp], UserId, UserName, [Action], EntityType, EntityId, Details)
                VALUES (@TxDate, N'seedb-user', @Cashier, N'Sale Completed', N'Sale', CAST(@SaleId AS NVARCHAR(20)), @SaleNumber + N' • Total ' + CAST(@Total AS NVARCHAR(30)));
        END

        SET @i += 1;
    END

    ----------------------------------------------------------------------------
    -- 7. PROCUREMENT, RECEIVABLES, PAYABLES, OPERATING EXPENSES & PAYROLL
    ----------------------------------------------------------------------------
    IF NOT EXISTS (SELECT 1 FROM dbo.PurchaseOrders WHERE PoNumber = N'PO-TB-00001')
    BEGIN
        DECLARE @Sup1 INT = (SELECT TOP 1 SupplierId FROM dbo.Suppliers WHERE SupplierCode = N'SUP-0001');
        DECLARE @Sup1Name NVARCHAR(200) = (SELECT SupplierName FROM dbo.Suppliers WHERE SupplierId = @Sup1);
        DECLARE @P1 INT = (SELECT ProductId FROM dbo.Products WHERE ProductCode = N'PRD-0001');
        DECLARE @P1C DECIMAL(18,2) = (SELECT CostPrice FROM dbo.Products WHERE ProductCode = N'PRD-0001');

        INSERT INTO dbo.PurchaseOrders (PoNumber, OrderDate, ExpectedDeliveryDate, SupplierId, SupplierName, TotalAmount, Status, CreatedByUserId, CreatedBy, ApprovedAt, ApprovedBy, Notes)
        VALUES (N'PO-TB-00001', DATEADD(DAY, -10, @Now), DATEADD(DAY, 4, @Now), @Sup1, @Sup1Name, @P1C * 6, N'Approved', N'seedb-user', N'Camille Mercado', DATEADD(DAY, -9, @Now), N'Bianca Soriano', N'Q4 NAS restock');

        DECLARE @PoId INT = SCOPE_IDENTITY();
        INSERT INTO dbo.PurchaseOrderItems (PurchaseOrderId, ProductId, ProductCode, ProductName, OrderedQuantity, ReceivedQuantity, UnitCost, LineTotal)
        VALUES (@PoId, @P1, N'PRD-0001', N'Synology RackStation RS1221+ 8-Bay NAS', 6, 0, @P1C, @P1C * 6);
    END

    IF NOT EXISTS (SELECT 1 FROM dbo.AccountsPayable WHERE ReferenceNumber = N'AP-TB-00001')
        INSERT INTO dbo.AccountsPayable (ReferenceNumber, SupplierName, IssueDate, DueDate, TotalAmount, PaidAmount, Status, Notes)
        VALUES
            (N'AP-TB-00001', N'EastAsia Enterprise Distro', DATEADD(DAY, -12, @Now), DATEADD(DAY, 18, @Now), 384000.00, 150000.00, N'Partial', N'Server hardware batch invoice'),
            (N'AP-TB-00002', N'NetGuard Security Partners',  DATEADD(DAY, -4, @Now),  DATEADD(DAY, 26, @Now), 155000.00, 0.00,      N'Unpaid',  N'FortiGate appliances');

    IF NOT EXISTS (SELECT 1 FROM dbo.AccountsReceivable WHERE ReferenceNumber = N'AR-TB-00001')
        INSERT INTO dbo.AccountsReceivable (ReferenceNumber, CustomerName, IssueDate, DueDate, TotalAmount, PaidAmount, Status, Notes)
        VALUES
            (N'AR-TB-00001', N'Cebu Cloudworks Ltd.',     DATEADD(DAY, -15, @Now), DATEADD(DAY, 15, @Now), 245000.00, 100000.00, N'Partial', N'Data center rack deployment'),
            (N'AR-TB-00002', N'Mactan Aviation Systems',  DATEADD(DAY, -3, @Now),  DATEADD(DAY, 27, @Now), 189000.00, 0.00,      N'Unpaid',  N'Firewall & UPS upgrade');

    IF NOT EXISTS (SELECT 1 FROM dbo.FinancialTransactions WHERE SourceType = N'ManualExpense' AND SourceId = 9001)
        INSERT INTO dbo.FinancialTransactions (TransactionDate, TransactionType, Category, Amount, PaymentMethod, SourceType, SourceId, Reference, Description, CreatedByUserId, CreatedBy, CreatedAt)
        VALUES
            (DATEADD(DAY, -20, @Now), N'Expense', N'Rent',      65000.00, N'Card', N'ManualExpense', 9001, N'RENT-NOV', N'Cebu office & warehouse lease', N'seedb-user', N'Gabriel Villanueva', @Now),
            (DATEADD(DAY, -10, @Now), N'Expense', N'Utilities', 18500.00, N'Cash', N'ManualExpense', 9002, N'UTIL-NOV', N'Power & fiber internet',        N'seedb-user', N'Gabriel Villanueva', @Now);

    IF NOT EXISTS (SELECT 1 FROM dbo.PayrollPeriods WHERE PeriodCode = N'PAY-TB-202611')
    BEGIN
        INSERT INTO dbo.PayrollPeriods (PeriodCode, StartDate, EndDate, Status, TotalGross, TotalNet, CreatedAt, ApprovedAt, ApprovedBy, FinalizedAt, FinalizedBy)
        VALUES (N'PAY-TB-202611', DATEADD(DAY, -30, @Now), DATEADD(DAY, -15, @Now), N'Finalized', 118500.00, 108000.00, @Now, @Now, N'Bianca Soriano', @Now, N'Bianca Soriano');

        DECLARE @PayId INT = SCOPE_IDENTITY();
        INSERT INTO dbo.PayrollRecords (PayrollPeriodId, EmployeeId, EmployeeCode, EmployeeName, DepartmentName, Position, DaysWorked, OvertimeHours, BasicSalary, Allowances, OvertimePay, Deductions, GrossSalary, NetSalary, Status)
        SELECT @PayId, EmployeeId, EmployeeCode, FullName, DepartmentName, Position, 11, 0,
               ROUND(BasicSalary / 2.0, 2), DefaultAllowance, 0, DefaultDeduction,
               ROUND(BasicSalary / 2.0, 2) + DefaultAllowance,
               ROUND(BasicSalary / 2.0, 2) + DefaultAllowance - DefaultDeduction,
               N'Finalized'
        FROM dbo.Employees;
    END

    COMMIT TRAN;
    PRINT N'Successfully seeded Tenant B (db80749) with 55 distinct transactions!';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRAN;
    THROW;
END CATCH;
GO

