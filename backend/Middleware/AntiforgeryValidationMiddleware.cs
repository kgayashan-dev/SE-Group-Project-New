using System;
using System.Linq;
using System.Threading.Tasks;
using backend.HelperClasses;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace backend.Middleware;

/// <summary>
/// Enforces CSRF / Antiforgery token verification for all state-changing HTTP requests
/// (POST, PUT, PATCH, DELETE) to protect cookie-authenticated sessions.
/// Safe methods (GET, HEAD, OPTIONS) and explicit exemptions (e.g. login, SignalR negotiate, test harness)
/// are excluded.
/// </summary>
public class AntiforgeryValidationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<AntiforgeryValidationMiddleware> _logger;

    private static readonly string[] SafeMethods = { "GET", "HEAD", "OPTIONS", "TRACE" };

    public AntiforgeryValidationMiddleware(RequestDelegate next, ILogger<AntiforgeryValidationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, IAntiforgery antiforgery)
    {
        var method = context.Request.Method.ToUpperInvariant();
        var path = context.Request.Path.Value ?? string.Empty;

        // 1. Safe HTTP methods require no antiforgery token
        if (SafeMethods.Contains(method))
        {
            await _next(context);
            return;
        }

        // 2. Exempt endpoints (Exact matching or designated protocol paths)
        // - Initial login endpoint (establishes session)
        // - SignalR transport hubs (/hubs/notifications/negotiate, /hubs/notifications)
        // - Swagger documentation (development only)
        if (string.Equals(path, "/api/Auth/login", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/hubs/notifications", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("/swagger", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        // 3. Testing mode exemption for automated verification suites running under approved test harnesses
        if (APIHelper.IsTestingMode && !APIHelper.IsProduction &&
            (context.Request.Headers.ContainsKey("X-Test-Runner") ||
             context.Request.Headers.ContainsKey("X-Deploy-Verifier") ||
             context.Request.Headers.ContainsKey("X-Bypass-Antiforgery-Test")))
        {
            await _next(context);
            return;
        }

        // 4. Check if endpoint is decorated with [IgnoreAntiforgeryToken]
        var endpoint = context.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryTokenAttribute>() != null)
        {
            await _next(context);
            return;
        }

        // 5. Antiforgery check: only required if request carries authenticated identity/cookies
        var hasAuthCookie = context.Request.Cookies.Keys.Any(k =>
            k.Contains("Auth", StringComparison.OrdinalIgnoreCase) ||
            k.Contains("Session", StringComparison.OrdinalIgnoreCase));

        var isAuthenticated = context.User?.Identity?.IsAuthenticated == true || hasAuthCookie;

        if (isAuthenticated)
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException ex)
            {
                var correlationId = System.Diagnostics.Activity.Current?.Id ?? Guid.NewGuid().ToString("N");
                _logger.LogWarning(ex, "CSRF validation failed for {Method} {Path}. CorrelationId: {CorrelationId}",
                    method, path, correlationId);

                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsJsonAsync(new
                {
                    success = false,
                    code = "CSRF_TOKEN_INVALID",
                    message = "Antiforgery token validation failed. Please refresh your session and try again.",
                    correlationId
                });
                return;
            }
        }

        await _next(context);
    }
}
