using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Polarity.infrastructure.services;

namespace Polarity.api.Security
{
    /// <summary>
    /// Enforces per-tenant module configuration on the backend API so disabled
    /// modules (e.g. Branch Management for Tenant B) cannot be accessed directly.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class RequiresModuleAttribute : Attribute, IAsyncActionFilter
    {
        public string ModuleKey { get; }

        public RequiresModuleAttribute(string moduleKey)
        {
            ModuleKey = moduleKey;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            // Super Admin can always administer modules; tenant endpoints check the route/claim CompanyId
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

            if (companyId.HasValue)
            {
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
            }

            await next();
        }
    }
}

