using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Polarity.infrastructure.services;

namespace Polarity.api.Security
{
    public static class Roles
    {
        public const string SuperAdmin = "Super Admin";
        public const string Administrator = "Administrator";
        public const string Manager = "Manager";
        public const string Staff = "Staff";

        public static readonly string[] All = { SuperAdmin, Administrator, Manager, Staff };
    }

    /// <summary>
    /// Role policies. Combine with "TenantAccess" on every tenant endpoint, e.g.
    /// .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove)
    /// (multiple policies are AND-ed).
    /// </summary>
    public static class Policies
    {
        public const string TenantAccess = "TenantAccess";
        public const string AnyRole = "AnyRole";
        public const string ManagerOrAbove = "ManagerOrAbove";
        public const string AdminOrAbove = "AdminOrAbove";

        public static void AddRolePolicies(this AuthorizationOptions options)
        {
            options.AddPolicy(AnyRole, p => p.RequireAuthenticatedUser().RequireRole(Roles.All));
            options.AddPolicy(ManagerOrAbove, p => p.RequireAuthenticatedUser()
                .RequireRole(Roles.SuperAdmin, Roles.Administrator, Roles.Manager));
            options.AddPolicy(AdminOrAbove, p => p.RequireAuthenticatedUser()
                .RequireRole(Roles.SuperAdmin, Roles.Administrator));
        }
    }

    public static class ClaimsPrincipalExtensions
    {
        public static Actor ToActor(this ClaimsPrincipal user)
        {
            var id = user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "unknown";
            var name = user.FindFirst("FullName")?.Value;
            if (string.IsNullOrWhiteSpace(name))
                name = user.FindFirst(ClaimTypes.Email)?.Value ?? id;
            var role = user.FindFirst(ClaimTypes.Role)?.Value ?? "";
            int? branchId = int.TryParse(user.FindFirst("BranchId")?.Value, out int bid) && bid > 0 ? bid : null;
            return new Actor(id, name, role, branchId);
        }
    }
}

