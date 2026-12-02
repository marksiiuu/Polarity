
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;

namespace Polarity.Services
{
    public class AuthApiService
    {
        private readonly HttpClient _httpClient;

        private const string ApiBaseUrl = "https://localhost:7192/";

        public AuthApiService()
        {
            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(ApiBaseUrl)
            };
        }

        public async Task<LoginResponse?> LoginAsync(
            string email,
            string password)
        {
            var response = await _httpClient.PostAsJsonAsync(
                "auth/login",
                new
                {
                    Email = email,
                    Password = password
                });

            if (!response.IsSuccessStatusCode)
                return null;

            return await response.Content.ReadFromJsonAsync<LoginResponse>();
        }

        public async Task<(bool Ok, string? Error)> ChangePasswordAsync(
            string token, string currentPassword, string newPassword)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "auth/change-password")
            {
                Content = JsonContent.Create(new { CurrentPassword = currentPassword, NewPassword = newPassword })
            };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            var res = await _httpClient.SendAsync(req);
            if (res.IsSuccessStatusCode) return (true, null);
            var msg = await res.Content.ReadAsStringAsync();
            return (false, string.IsNullOrWhiteSpace(msg) ? "Unable to change password." : msg);
        }
    }

    public class LoginResponse
    {
        public string Token { get; set; } = string.Empty;
        public DateTime Expiration { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public int? CompanyId { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
        public bool MustChangePassword { get; set; }
        public string[] EnabledModules { get; set; } = Array.Empty<string>();
    }
}
