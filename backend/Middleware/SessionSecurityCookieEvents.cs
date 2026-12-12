using System;
using System.Security.Claims;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Services.Audit;
using backend.Services.Session;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace backend.Middleware;

/// <summary>
/// Server-side session validation event handler for ASP.NET Core Cookie Authentication.
/// Validates server-side session state and cryptographic session binding on every authenticated request,
/// enforcing idle timeouts, absolute lifetimes, security stamp validity, and immediate session revocation.
/// </summary>
public class SessionSecurityCookieEvents : CookieAuthenticationEvents
{
    private readonly ISessionManagerService _sessionManager;
    private readonly ILogger<SessionSecurityCookieEvents> _logger;

    public SessionSecurityCookieEvents(
        ISessionManagerService sessionManager,
        ILogger<SessionSecurityCookieEvents> logger)
    {
        _sessionManager = sessionManager;
        _logger = logger;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal == null)
        {
            context.RejectPrincipal();
            return;
        }

        var tokenClaim = principal.FindFirst("SessionToken")?.Value;
        string tokenHash;

        if (!string.IsNullOrWhiteSpace(tokenClaim))
        {
            tokenHash = SessionSecurityHelper.ComputeSha256Hash(tokenClaim);
        }
        else
        {
            // Backwards-compatible fallback during rolling update
            var tokenHashClaim = principal.FindFirst("SessionTokenHash")?.Value;
            if (string.IsNullOrWhiteSpace(tokenHashClaim))
            {
                _logger.LogWarning("Cookie rejected: Missing SessionToken claim.");
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync("CompanyCookie");
                return;
            }
            tokenHash = tokenHashClaim;
        }

        var validation = await _sessionManager.ValidateSessionAsync(tokenHash);
        if (!validation.IsValid)
        {
            _logger.LogWarning("[{UtcNow:O}] Server-side session validation failed on {Method} {Path} for User '{UserName}' ({LoginID}). Reason: {Reason}",
                DateTimeOffset.UtcNow,
                context.Request.Method,
                context.Request.Path.Value ?? "/",
                validation.UserName ?? "Unknown",
                validation.LoginID ?? "Unknown",
                validation.Reason);

            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync("CompanyCookie");
            try
            {
                context.HttpContext.Session.Clear();
            }
            catch
            {
                // Ignore if session middleware is unavailable
            }
            return;
        }

        // Validate cryptographically bound session cookie (.GroupProject.Bind)
        if (!SessionGuard.ValidateBinding(context.HttpContext, validation.BindingTokenHash))
        {
            var hasAuthCookie = context.Request.Cookies.ContainsKey("GroupProject.Auth") || context.Request.Cookies.ContainsKey("__Host-GroupProject.Auth");
            var hasBindCookie = context.Request.Cookies.ContainsKey(SessionGuard.PrimaryCookieName) || context.Request.Cookies.ContainsKey(SessionGuard.SecureCookieName);
            _logger.LogWarning("[{UtcNow:O}] Session binding validation failed on {Method} {Path} for User '{UserName}' ({LoginID}). HasAuthCookie={HasAuthCookie}, HasBindCookie={HasBindCookie}, IsHttps={IsHttps}. Terminating session.",
                DateTimeOffset.UtcNow,
                context.Request.Method,
                context.Request.Path.Value ?? "/",
                validation.UserName ?? "Unknown",
                validation.LoginID ?? "Unknown",
                hasAuthCookie,
                hasBindCookie,
                context.Request.IsHttps);

            context.HttpContext.Items["SessionSecurityError"] = "SESSION_BINDING_INVALID";

            // 1. Invalidate authenticated session in database immediately
            await _sessionManager.RevokeSessionAsync(tokenHash, validation.LoginID, "SESSION_BINDING_INVALID");

            // 2. Record security audit log
            try
            {
                var auditTrail = context.HttpContext.RequestServices.GetService<IAuditTrailService>();
                if (auditTrail != null)
                {
                    await auditTrail.RecordSecurityEventAsync(
                        actionType: "SESSION_BINDING_INVALID",
                        narration: "Session binding token was missing or mismatched. Terminating session.",
                        recordId: validation.LoginID,
                        affectedUserId: validation.LoginID,
                        result: "FAILURE",
                        failureReason: "SESSION_BINDING_INVALID",
                        severity: "WARNING");
                }
            }
            catch
            {
                // Safe suppression
            }

            // 3. Remove all authentication and binding cookies
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync("CompanyCookie");
            SessionGuard.RevokeBinding(context.HttpContext);
            context.HttpContext.Response.Cookies.Delete("GroupProject.Auth", new CookieOptions { Path = "/" });
            context.HttpContext.Response.Cookies.Delete("__Host-GroupProject.Auth", new CookieOptions { Path = "/", Secure = true });
            context.HttpContext.Response.Cookies.Delete(".GroupProject.Session", new CookieOptions { Path = "/" });
            context.HttpContext.Response.Cookies.Delete("GroupProject.Antiforgery", new CookieOptions { Path = "/" });
            context.HttpContext.Response.Cookies.Delete("__Host-GroupProject.Antiforgery", new CookieOptions { Path = "/", Secure = true });

            try
            {
                context.HttpContext.Session.Clear();
            }
            catch { }

            return;
        }

        // Session is valid and binding verified: touch activity timestamp
        await _sessionManager.TouchSessionAsync(tokenHash);
    }

    public override async Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        // For API requests, return 401 Unauthorized instead of 302 redirect
        context.Response.StatusCode = 401;

        if (context.HttpContext.Items.TryGetValue("SessionSecurityError", out var err) && err is string errCode)
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                code = errCode,
                message = "Session binding is invalid or missing."
            });
        }
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        // For API requests, return 403 Forbidden instead of 302 redirect
        context.Response.StatusCode = 403;
        return Task.CompletedTask;
    }
}
