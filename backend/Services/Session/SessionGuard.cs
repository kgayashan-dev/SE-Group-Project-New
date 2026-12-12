using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using backend.HelperClasses;

namespace backend.Services.Session;

/// <summary>
/// Enforces cryptographically bound sessions to prevent ASP.NET Core session fixation attacks.
/// Manages issuance, timing-safe validation, and rotation of the .GroupProject.Bind cookie secret.
/// </summary>
public static class SessionGuard
{
    public const string PrimaryCookieName = ".GroupProject.Bind";
    public const string SecureCookieName = "__Host-GroupProject.Bind";

    /// <summary>
    /// Determines the canonical environment-specific cookie name:
    /// - Development / plain HTTP: .GroupProject.Bind (browsers reject __Host- on plain HTTP per RFC 6265bis)
    /// - HTTPS / Secure context: __Host-GroupProject.Bind
    /// </summary>
    public static string GetCanonicalCookieName(HttpContext context)
    {
        if (context == null) return PrimaryCookieName;

        return context.Request.IsHttps ? SecureCookieName : PrimaryCookieName;
    }

    /// <summary>
    /// Starts or renews a cryptographically bound browser session after successful authentication.
    /// Generates a 32-byte secret, writes the single canonical binding cookie, and stores its SHA-256 hash.
    /// Returns the session generation identifier.
    /// </summary>
    public static async Task<string> StartAsync(
        HttpContext context,
        ISessionManagerService sessionManager,
        string sessionTokenHash,
        DateTimeOffset? expiresUtc = null,
        IConfiguration? configuration = null)
    {
        if (context == null) throw new ArgumentNullException(nameof(context));
        if (sessionManager == null) throw new ArgumentNullException(nameof(sessionManager));
        if (string.IsNullOrWhiteSpace(sessionTokenHash)) throw new ArgumentException("Session token hash is required.", nameof(sessionTokenHash));

        // 1. Generate a cryptographically secure random 32-byte value
        var randomBytes = new byte[32];
        RandomNumberGenerator.Fill(randomBytes);

        // 2. Encode safely using Base64Url
        var rawBindingToken = Convert.ToBase64String(randomBytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        // 3. Compute SHA-256 hash (never store or log raw token)
        var tokenBytes = Encoding.UTF8.GetBytes(rawBindingToken);
        var bindingTokenHash = SHA256.HashData(tokenBytes);

        // 4. Update the server-side session record with the hash and get rotated session generation
        var sessionGeneration = await sessionManager.UpdateSessionBindingAsync(sessionTokenHash, bindingTokenHash);

        // 5. Establish canonical environment-specific cookie policy (single active cookie)
        var isHttps = context.Request.IsHttps;
        var canonicalCookieName = GetCanonicalCookieName(context);
        var useSecureCookie = isHttps;

        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,
            Path = "/",
            SameSite = SameSiteMode.Lax,
            Secure = useSecureCookie,
            IsEssential = true
            // Domain attribute is intentionally omitted for __Host- compliance
        };

        if (expiresUtc.HasValue)
        {
            cookieOptions.Expires = expiresUtc.Value;
        }

        // Set the single canonical environment-specific cookie
        context.Response.Cookies.Append(canonicalCookieName, rawBindingToken, cookieOptions);

        // Migration cleanup: remove any lingering alternate/obsolete cookie
        if (useSecureCookie)
        {
            context.Response.Cookies.Delete(PrimaryCookieName, new CookieOptions { Path = "/" });
        }
        else
        {
            context.Response.Cookies.Delete(SecureCookieName, new CookieOptions { Path = "/", Secure = true });
        }

        return sessionGeneration;
    }

    /// <summary>
    /// Performs constant-time validation of incoming binding cookie against stored hash.
    /// </summary>
    public static bool ValidateBinding(HttpContext context, byte[]? storedBindingHash)
    {
        if (context == null || storedBindingHash == null || storedBindingHash.Length == 0)
            return false;

        var incomingToken = GetBindingCookieValue(context);
        if (string.IsNullOrWhiteSpace(incomingToken))
            return false;

        var tokenBytes = Encoding.UTF8.GetBytes(incomingToken);
        var incomingHash = SHA256.HashData(tokenBytes);

        if (incomingHash.Length != storedBindingHash.Length)
            return false;

        return CryptographicOperations.FixedTimeEquals(incomingHash, storedBindingHash);
    }

    /// <summary>
    /// Deletes both .GroupProject.Bind and __Host-GroupProject.Bind cookies.
    /// </summary>
    public static void RevokeBinding(HttpContext context)
    {
        if (context == null) return;

        context.Response.Cookies.Delete(PrimaryCookieName, new CookieOptions { Path = "/" });
        context.Response.Cookies.Delete(SecureCookieName, new CookieOptions { Path = "/", Secure = true });
    }

    /// <summary>
    /// Retrieves incoming binding secret from cookies, preferring the environment-specific canonical name
    /// with migration fallback to the alternate name.
    /// </summary>
    public static string? GetBindingCookieValue(HttpContext context)
    {
        if (context == null) return null;

        var canonicalName = GetCanonicalCookieName(context);
        if (context.Request.Cookies.TryGetValue(canonicalName, out var canonicalVal) && !string.IsNullOrWhiteSpace(canonicalVal))
        {
            return canonicalVal;
        }

        var fallbackName = canonicalName == SecureCookieName ? PrimaryCookieName : SecureCookieName;
        if (context.Request.Cookies.TryGetValue(fallbackName, out var fallbackVal) && !string.IsNullOrWhiteSpace(fallbackVal))
        {
            return fallbackVal;
        }

        return null;
    }
}
