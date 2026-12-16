using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class InventoryApiService : ApiClientBase
    {
        public async Task<List<Product>> GetProductsAsync() =>
            await GetAsync<List<Product>>(Tenant("products")) ?? new List<Product>();

        public async Task<List<Inventory>> GetInventoryAsync(int? branchId = null) =>
            await GetAsync<List<Inventory>>(Tenant("inventory") + Query(("branchId", branchId))) ?? new List<Inventory>();

        public Task<Product?> AddProductAsync(Product product) =>
            SendAsync<Product?>(HttpMethod.Post, Tenant("products"), product);

        public Task<Inventory?> AddInventoryAsync(Inventory inventory, int? branchId = null) =>
            SendAsync<Inventory?>(HttpMethod.Post, Tenant("inventory") + Query(("branchId", branchId)), inventory);

        public Task<Product?> UpdateProductAsync(int productId, Product product) =>
            SendAsync<Product?>(HttpMethod.Put, Tenant($"products/{productId}"), product);

        public Task<Inventory?> UpdateInventoryAsync(int productId, Inventory inventory, int? branchId = null) =>
            SendAsync<Inventory?>(HttpMethod.Put, Tenant($"inventory/{productId}") + Query(("branchId", branchId)), inventory);

        public Task<Product?> DeactivateProductAsync(int productId) =>
            SendAsync<Product?>(HttpMethod.Put, Tenant($"products/{productId}/deactivate"));

        public Task<Product?> ReactivateProductAsync(int productId) =>
            SendAsync<Product?>(HttpMethod.Put, Tenant($"products/{productId}/reactivate"));

        public async Task<decimal> GetDefaultThresholdAsync(int? branchId = null)
        {
            var res = await GetAsync<DefaultThresholdResponse?>(Tenant("inventory/thresholds/default") + Query(("branchId", branchId)));
            return res?.DefaultThreshold ?? 10m;
        }

        public Task SaveThresholdsAsync(BulkThresholdUpdateRequest req, int? branchId = null) =>
            SendAsync<object>(HttpMethod.Put, Tenant("inventory/thresholds") + Query(("branchId", branchId)), req);

        private sealed class DefaultThresholdResponse
        {
            public decimal DefaultThreshold { get; set; }
        }
    }
}
