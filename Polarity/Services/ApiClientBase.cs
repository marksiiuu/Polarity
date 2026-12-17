using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Polarity.Services
{
    /// <summary>Error returned by the API, with the server's human-readable message.</summary>
    public class ApiException : Exception
    {
        public int StatusCode { get; }

        public ApiException(int statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
        }
    }

    /// <summary>Current signed-in user and helpers for role checks.</summary>
    public static class Session
    {
        public static LoginResponse Current =>
            LoginForm.CurrentSession ?? throw new InvalidOperationException("You must log in first.");

        public static bool IsSignedIn => LoginForm.CurrentSession != null;

        public static int CompanyId => Current.CompanyId
            ?? throw new InvalidOperationException("Your account is not assigned to a company.");

        public static bool IsInRole(params string[] roles) =>
            IsSignedIn && Current.Roles.Any(r => roles.Contains(r, StringComparer.OrdinalIgnoreCase));

        public static string PrimaryRole
        {
            get
            {
                foreach (var r in AppRoles.All)
                    if (IsInRole(r)) return r;
                return Current.Roles.FirstOrDefault() ?? "User";
            }
        }

        public static bool IsManagerOrAbove => IsInRole(AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager);
        public static bool IsAdminOrAbove => IsInRole(AppRoles.SuperAdmin, AppRoles.Administrator);
        public static bool CanReleaseFinance => IsSignedIn && (IsAdminOrAbove || Current.CanReleaseFinance);

        private static int? _activeBranchIdOverride;
        private static string? _activeBranchNameOverride;
        private static bool _branchOverrideExplicit;

        public static int? ActiveBranchId
        {
            get => _branchOverrideExplicit ? _activeBranchIdOverride : (IsSignedIn ? Current.BranchId : null);
            set { _branchOverrideExplicit = true; _activeBranchIdOverride = value; }
        }

        public static string? ActiveBranchName
        {
            get => _branchOverrideExplicit ? _activeBranchNameOverride : (IsSignedIn ? Current.Branch : null);
            set { _branchOverrideExplicit = true; _activeBranchNameOverride = value; }
        }

        public static void ResetBranchContext()
        {
            _branchOverrideExplicit = false;
            _activeBranchIdOverride = null;
            _activeBranchNameOverride = null;
        }

        public static bool IsSubscriptionCancelled =>
            IsSignedIn && string.Equals(Current.SubscriptionStatus, "Cancelled", StringComparison.OrdinalIgnoreCase);

        public static bool IsModuleEnabled(string moduleKey)
        {
            if (!IsSignedIn) return false;
            if (IsSubscriptionCancelled)
                return string.Equals(moduleKey, Polarity.domain.entities.ErpModules.Subscription, StringComparison.OrdinalIgnoreCase);
            if (Polarity.domain.entities.ErpModules.CoreModules.Contains(moduleKey, StringComparer.OrdinalIgnoreCase))
                return true;
            if (Current.EnabledModules == null || Current.EnabledModules.Length == 0)
                return false;
            return Current.EnabledModules.Contains(moduleKey, StringComparer.OrdinalIgnoreCase);
        }
    }

    public static class AppRoles
    {
        public const string SuperAdmin = "Super Admin";
        public const string Administrator = "Administrator";
        public const string Manager = "Manager";
        public const string Staff = "Staff";
        public static readonly string[] All = { SuperAdmin, Administrator, Manager, Staff };
    }

    /// <summary>
    /// Base for tenant API services: shared HttpClient, bearer token, tenant-scoped
    /// URLs and consistent error translation.
    /// </summary>
    public abstract class ApiClientBase
    {
        public const string ApiBaseUrl = "https://localhost:7192/";

        private static readonly HttpClient SharedClient = new()
        {
            BaseAddress = new Uri(ApiBaseUrl),
            Timeout = TimeSpan.FromMinutes(5)
        };

        protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        protected static string Tenant(string path) => $"tenant/{Session.CompanyId}/{path.TrimStart('/')}";

        private static HttpRequestMessage Request(HttpMethod method, string url, HttpContent? content = null)
        {
            var req = new HttpRequestMessage(method, url) { Content = content };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Session.Current.Token);
            return req;
        }

        private static async Task<T> SendCoreAsync<T>(HttpMethod method, string url, object? body, int timeoutSeconds)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            using var req = Request(method, url, body == null ? null : JsonContent.Create(body, options: Json));
            using var res = await SharedClient.SendAsync(req, cts.Token);
            await EnsureSuccess(res);
            if (res.Content.Headers.ContentLength == 0) return default!;
            return (await res.Content.ReadFromJsonAsync<T>(Json, cts.Token))!;
        }

        protected static Task<T> SendAsync<T>(HttpMethod method, string url, object? body = null) =>
            SendCoreAsync<T>(method, url, body, 60);

        protected static Task<T> SendLongAsync<T>(HttpMethod method, string url, object? body = null) =>
            SendCoreAsync<T>(method, url, body, 300);

        protected static async Task SendAsync(HttpMethod method, string url, object? body = null)
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            using var req = Request(method, url, body == null ? null : JsonContent.Create(body, options: Json));
            using var res = await SharedClient.SendAsync(req, cts.Token);
            await EnsureSuccess(res);
        }

        protected static Task<T> GetAsync<T>(string url) => SendAsync<T>(HttpMethod.Get, url);

        protected static async Task<byte[]?> GetBytesAsync(string url)
        {
            using var req = Request(HttpMethod.Get, url);
            using var res = await SharedClient.SendAsync(req);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            await EnsureSuccess(res);
            return await res.Content.ReadAsByteArrayAsync();
        }

        protected static async Task PutBytesAsync(string url, byte[] data, string contentType)
        {
            var content = new ByteArrayContent(data);
            content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            using var req = Request(HttpMethod.Put, url, content);
            using var res = await SharedClient.SendAsync(req);
            await EnsureSuccess(res);
        }

        protected static string Query(params (string Key, object? Value)[] values)
        {
            var parts = values
                .Where(v => v.Value != null && v.Value.ToString() != "")
                .Select(v => $"{v.Key}={Uri.EscapeDataString(v.Value is DateTime d ? d.ToString("o") : v.Value!.ToString()!)}");
            var q = string.Join("&", parts);
            return q.Length == 0 ? "" : "?" + q;
        }

        private static async Task EnsureSuccess(HttpResponseMessage res)
        {
            if (res.IsSuccessStatusCode) return;

            string message = res.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
                System.Net.HttpStatusCode.Forbidden => "You do not have permission to perform this action.",
                _ => $"The server returned an error ({(int)res.StatusCode})."
            };

            try
            {
                var text = await res.Content.ReadAsStringAsync();
                if (!string.IsNullOrWhiteSpace(text) && (int)res.StatusCode != 401)
                {
                    if (text.TrimStart().StartsWith("{"))
                    {
                        using var doc = JsonDocument.Parse(text);
                        if (doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(d.GetString()))
                            message = d.GetString()!;
                        else if (doc.RootElement.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Object)
                        {
                            var lines = new List<string>();
                            foreach (var prop in errs.EnumerateObject())
                            {
                                if (prop.Value.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var item in prop.Value.EnumerateArray())
                                    {
                                        var s = item.GetString();
                                        if (!string.IsNullOrWhiteSpace(s)) lines.Add(s);
                                    }
                                }
                            }
                            if (lines.Count > 0)
                                message = string.Join(" ", lines);
                            else if (doc.RootElement.TryGetProperty("title", out var tFallback) && tFallback.ValueKind == JsonValueKind.String &&
                                !string.IsNullOrWhiteSpace(tFallback.GetString()))
                                message = tFallback.GetString()!;
                        }
                        else if (doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(m.GetString()))
                            message = m.GetString()!;
                        else if (doc.RootElement.TryGetProperty("error", out var errProp) && errProp.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(errProp.GetString()))
                            message = errProp.GetString()!;
                        else if (doc.RootElement.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(t.GetString()) && (int)res.StatusCode != 403)
                            message = t.GetString()!;
                    }
                    else if ((int)res.StatusCode != 403)
                    {
                        message = text.Trim('"');
                    }
                }
            }
            catch
            {
                // keep default message
            }

            throw new ApiException((int)res.StatusCode, message);
        }
    }
}

