using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.infrastructure.services;

namespace Polarity.api.Middleware
{
    public class ExceptionHandlingMiddleware
    {
        private readonly RequestDelegate _next;

        public ExceptionHandlingMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (BusinessRuleException ex) when (!context.Response.HasStarted)
            {
                context.Response.StatusCode = ex.StatusCode;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = ex.StatusCode,
                    Title = ex.StatusCode switch { 404 => "Not found", 409 => "Conflict", _ => "Validation failed" },
                    Detail = ex.Message
                });
            }
            catch (DbUpdateException ex) when (!context.Response.HasStarted &&
                ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true)
            {
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = 409,
                    Title = "Conflict",
                    Detail = "A record with the same unique value (code, barcode or number) already exists."
                });
            }
        }
    }
}

