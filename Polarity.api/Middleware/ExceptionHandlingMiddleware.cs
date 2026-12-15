using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Polarity.infrastructure.services;

namespace Polarity.api.Middleware
{
    public class ExceptionHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionHandlingMiddleware> _logger;

        public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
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
                    Title = ex.StatusCode switch
                    {
                        401 => "Unauthorized",
                        403 => "Forbidden",
                        404 => "Not found",
                        409 => "Conflict",
                        503 => "Service unavailable",
                        _ => "Validation failed"
                    },
                    Detail = ex.Message
                });
            }
            catch (DbUpdateException ex) when (!context.Response.HasStarted)
            {
                string inner = ex.InnerException?.Message ?? "";
                bool isDup = inner.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) ||
                             inner.Contains("UNIQUE KEY", StringComparison.OrdinalIgnoreCase);
                bool isFk = inner.Contains("REFERENCE constraint", StringComparison.OrdinalIgnoreCase) ||
                            inner.Contains("FOREIGN KEY constraint", StringComparison.OrdinalIgnoreCase);

                int status = isDup ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest;
                string detail = isDup
                    ? "A record with the same unique value (code, barcode or number) already exists."
                    : (isFk
                        ? "This operation references or is linked to another record and cannot be completed as submitted."
                        : "Unable to save database changes. Verify all field lengths and required inputs.");

                _logger.LogWarning(ex, "DbUpdateException on {Path}", context.Request.Path);
                context.Response.StatusCode = status;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = status,
                    Title = isDup ? "Conflict" : "Database Validation Error",
                    Detail = detail
                });
            }
            catch (SqlException ex) when (!context.Response.HasStarted)
            {
                _logger.LogError(ex, "SqlException on {Path}", context.Request.Path);
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = 503,
                    Title = "Database Unavailable",
                    Detail = "The database server could not complete the request. Verify connectivity and try again."
                });
            }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                _logger.LogError(ex, "Unhandled exception on {Path}", context.Request.Path);
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = 500,
                    Title = "Server Error",
                    Detail = "An unexpected server error occurred while processing your request."
                });
            }
        }
    }
}

