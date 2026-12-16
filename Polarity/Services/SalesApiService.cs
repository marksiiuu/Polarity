using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    /// <summary>POS, sales history, returns, dashboard and catalogue API calls.</summary>
    public class SalesApiService : ApiClientBase
    {
        // ---- POS ----
        public Task<List<PosProductDto>> GetPosProductsAsync(int? branchId = null) =>
            GetAsync<List<PosProductDto>>(Tenant("pos/products") + Query(("branchId", branchId)));

        public Task<TaxConfiguration> GetPosTaxConfigAsync() =>
            GetAsync<TaxConfiguration>(Tenant("pos/tax-config"));

        public Task<Sale> CreateSaleAsync(CreateSaleRequest request) =>
            SendAsync<Sale>(HttpMethod.Post, Tenant("sales"), request);

        // ---- Sales management ----
        public Task<List<SaleSummaryDto>> GetSalesAsync(DateTime? fromLocal, DateTime? toLocal,
            string? status, string? search, int take = 1000, int? branchId = null) =>
            GetAsync<List<SaleSummaryDto>>(Tenant("sales") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("status", status), ("search", search), ("take", take), ("branchId", branchId)));

        public Task<SaleDetailDto> GetSaleAsync(int saleId) =>
            GetAsync<SaleDetailDto>(Tenant($"sales/{saleId}"));

        public Task<Sale> VoidSaleAsync(int saleId, string reason) =>
            SendAsync<Sale>(HttpMethod.Post, Tenant($"sales/{saleId}/void"), new VoidSaleRequest { Reason = reason });

        public Task<SaleReturn> CreateReturnAsync(int saleId, CreateReturnRequest request) =>
            SendAsync<SaleReturn>(HttpMethod.Post, Tenant($"sales/{saleId}/returns"), request);

        // ---- Dashboard ----
        public Task<DashboardDto> GetDashboardAsync(int? branchId = null) =>
            GetAsync<DashboardDto>(Tenant("dashboard") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes),
                ("branchId", branchId)));

        // ---- Customers ----
        public Task<List<Customer>> GetCustomersAsync() => GetAsync<List<Customer>>(Tenant("customers"));
        public Task<Customer> AddCustomerAsync(Customer c) => SendAsync<Customer>(HttpMethod.Post, Tenant("customers"), c);
        public Task<Customer> UpdateCustomerAsync(int id, Customer c) => SendAsync<Customer>(HttpMethod.Put, Tenant($"customers/{id}"), c);
        public Task<Customer> ToggleCustomerActiveAsync(int id) => SendAsync<Customer>(HttpMethod.Put, Tenant($"customers/{id}/toggle-active"));

        // ---- Suppliers ----
        public Task<List<Supplier>> GetSuppliersAsync() => GetAsync<List<Supplier>>(Tenant("suppliers"));
        public Task<Supplier> AddSupplierAsync(Supplier s) => SendAsync<Supplier>(HttpMethod.Post, Tenant("suppliers"), s);
        public Task<Supplier> UpdateSupplierAsync(int id, Supplier s) => SendAsync<Supplier>(HttpMethod.Put, Tenant($"suppliers/{id}"), s);
        public Task<Supplier> ToggleSupplierActiveAsync(int id) => SendAsync<Supplier>(HttpMethod.Put, Tenant($"suppliers/{id}/toggle-active"));
    }

    public class StockMovementRow
    {
        public long StockMovementId { get; set; }
        public DateTime MovementDate { get; set; }
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public string MovementType { get; set; } = "";
        public decimal Quantity { get; set; }
        public decimal QuantityAfter { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Notes { get; set; }
        public string? PerformedBy { get; set; }
    }

    /// <summary>Categories, product images, stock adjustments and stock history.</summary>
    public class CatalogApiService : ApiClientBase
    {
        public Task<List<ProductCategory>> GetCategoriesAsync() =>
            GetAsync<List<ProductCategory>>(Tenant("categories"));

        public Task<ProductCategory> AddCategoryAsync(string name, string? description) =>
            SendAsync<ProductCategory>(HttpMethod.Post, Tenant("categories"),
                new ProductCategory { CategoryName = name, Description = description });

        public Task<byte[]?> GetProductImageAsync(int productId) =>
            GetBytesAsync(Tenant($"products/{productId}/image"));

        public Task UploadProductImageAsync(int productId, byte[] data, string contentType) =>
            PutBytesAsync(Tenant($"products/{productId}/image"), data, contentType);

        public Task RemoveProductImageAsync(int productId) =>
            SendAsync(HttpMethod.Delete, Tenant($"products/{productId}/image"));

        public Task AdjustStockAsync(int productId, decimal change, string reason, int? branchId = null, decimal? reorderLevel = null) =>
            SendAsync(HttpMethod.Post, Tenant($"inventory/{productId}/adjust"),
                new StockAdjustmentRequest { QuantityChange = change, Reason = reason, BranchId = branchId, ReorderLevel = reorderLevel });

        public Task<List<StockMovementRow>> GetMovementsAsync(int? productId = null, int take = 500, int? branchId = null) =>
            GetAsync<List<StockMovementRow>>(Tenant("inventory/movements") +
                Query(("productId", productId), ("take", take), ("branchId", branchId)));
    }
}

