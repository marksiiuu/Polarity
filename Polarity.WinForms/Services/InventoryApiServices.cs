using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Polarity.domain.entities;
using System.Net.Http.Headers;

namespace Polarity.WinForms.Services
{
    public class InventoryApiService
    {
        private readonly HttpClient _httpClient;

        private const string ApiBaseUrl = "https://localhost:7192/";

        // Tenant comes from the signed-in user's company (was hard-coded to 1).
        private static int CompanyId => LoginForm.CurrentSession?.CompanyId ?? 1;

        public InventoryApiService()
        {
            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(ApiBaseUrl)
            };

            var session = LoginForm.CurrentSession;

            if (session == null || string.IsNullOrWhiteSpace(session.Token))
            {
                throw new InvalidOperationException(
                    "You must log in before accessing inventory."
                );
            }

            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", session.Token);
        }

        // Retrieve products
        public async Task<List<Product>> GetProductsAsync()
        {
            var result = await _httpClient.GetFromJsonAsync<List<Product>>(
                $"tenant/{CompanyId}/products");

            return result ?? new List<Product>();
        }

        // Retrieve inventory
        public async Task<List<Inventory>> GetInventoryAsync()
        {
            var result = await _httpClient.GetFromJsonAsync<List<Inventory>>(
                $"tenant/{CompanyId}/inventory");

            return result ?? new List<Inventory>();
        }

        // Add product
        public async Task<Product?> AddProductAsync(Product product)
        {
            var response = await _httpClient.PostAsJsonAsync(
                $"tenant/{CompanyId}/products", product);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<Product>();
        }

        // Add inventory record
        public async Task<Inventory?> AddInventoryAsync(Inventory inventory)
        {
            var response = await _httpClient.PostAsJsonAsync(
                $"tenant/{CompanyId}/inventory", inventory);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<Inventory>();
        }


        public async Task<Product?> UpdateProductAsync(
            int productId,
            Product product)
        {
            var response = await _httpClient.PutAsJsonAsync(
                $"tenant/{CompanyId}/products/{productId}",
                product);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<Product>();
        }

        public async Task<Inventory?> UpdateInventoryAsync(
             int productId,
             Inventory inventory)
        {
            var response = await _httpClient.PutAsJsonAsync(
                $"tenant/{CompanyId}/inventory/{productId}",
                inventory);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<Inventory>();
        }


        public async Task<Product?> DeactivateProductAsync(int productId)
        {
            var response = await _httpClient.PutAsync(
                $"tenant/{CompanyId}/products/{productId}/deactivate",
                null);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<Product>();
        }

        public async Task<Product?> ReactivateProductAsync(int productId)
        {
            var response = await _httpClient.PutAsync(
                $"tenant/{CompanyId}/products/{productId}/reactivate",
                null);

            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<Product>();
        }


    }
}
