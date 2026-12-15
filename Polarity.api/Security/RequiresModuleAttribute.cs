using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Polarity.infrastructure.services;

namespace Polarity.api.Security
{
    /// <summary>
    /// Enforces per-tenant module configuration on the backend API so disabled
    /// modules (e.g. Branch Management for Tenant B) cannot be accessed directly.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class RequiresModuleAttribute : Attribute, IAsyncActionFilter
    {
        public string ModuleKey { get; }

        public RequiresModuleAttribute(string moduleKey)
        {
            ModuleKey = moduleKey;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.HttpContext.User.IsInRole(Roles.SuperAdmin))
            {
                await next();
                return;
            }

            int? companyId = null;
            if (context.RouteData.Values.TryGetValue("companyId", out var rVal) &&
                int.TryParse(rVal?.ToString(), out int rId))
            {
                companyId = rId;
            }
            else if (int.TryParse(context.HttpContext.User.FindFirst("CompanyId")?.Value, out int cId))
            {
                companyId = cId;
            }

            if (!companyId.HasValue || companyId.Value <= 0)
            {
                context.Result = new ObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Forbidden",
                    Detail = "Tenant organization context could not be verified."
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            var moduleService = context.HttpContext.RequestServices.GetRequiredService<TenantModuleService>();
            if (!await moduleService.IsModuleEnabledAsync(companyId.Value, ModuleKey))
            {
                context.Result = new ObjectResult(new ProblemDetails
                {
                    Status = StatusCodes.Status403Forbidden,
                    Title = "Module Disabled",
                    Detail = $"The '{ModuleKey}' module is not enabled for your organization."
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                return;
            }

            await next();
        }
    }
}

